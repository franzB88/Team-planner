using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>The positions of a proposal the lead wants moved; none leaves everything where it is and closes the proposal.</summary>
public sealed record MilestoneShiftInput(Guid ProjectId, string Milestone, IReadOnlyList<Guid>? AssignmentIds);

/// <summary>
/// "A moved milestone offers to move the assignments" (Franz, 2026-12-02; docs/field-planner.md).
/// Milestones live at the project and are changed in the rest of the app; Field Planner only
/// remembers per department the dates it last planned with (<see cref="MilestoneBasis"/>) and
/// compares. Nothing moves until the lead confirms, and the lead can leave positions out.
/// </summary>
public sealed class PlannerMilestoneService(PlannerDbContext db, ProjectService projects, PlannerTeamService teams, PlannerScheduleService schedule)
{
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The milestones that moved since the department planned with them, each with the positions
    /// that would move. A date that moved without touching any position, a new and a removed
    /// milestone are simply taken over.
    /// </summary>
    public async Task<List<MilestoneProposal>> ProposalsAsync(Actor actor, Guid departmentId, CancellationToken ct)
    {
        var tenantId = actor.TenantId;
        var rows = await db.Assignments.AsNoTracking().Where(a => a.TenantId == tenantId && a.DepartmentId == departmentId && a.ProjectId != null).ToListAsync(ct);
        var projectIds = rows.Select(a => a.ProjectId!.Value).Distinct().ToList();
        if (projectIds.Count == 0) return [];
        var register = (await projects.RegisterAsync(tenantId, notInUseOnly: false, ct)).Where(p => projectIds.Contains(p.Id)).ToList();
        var bases = await db.MilestoneBases.Where(b => b.DepartmentId == departmentId && projectIds.Contains(b.ProjectId)).ToListAsync(ct);
        var people = await teams.PeopleAsync(tenantId, [.. rows.Where(a => a.PlannedPersonId != null).Select(a => a.PlannedPersonId!.Value).Distinct()], ct);

        var proposals = new List<MilestoneProposal>();
        var dirty = false;
        foreach (var project in register.OrderBy(p => p.Code))
        {
            var current = project.Milestones ?? [];
            var basis = bases.FirstOrDefault(b => b.ProjectId == project.Id);
            if (basis is null)
            {
                db.MilestoneBases.Add(new MilestoneBasis { TenantId = tenantId, DepartmentId = departmentId, ProjectId = project.Id, Milestones = [.. current] });
                dirty = true;
                continue;
            }
            var kept = new List<ProjectMilestone>();
            foreach (var milestone in current)
            {
                var old = basis.Milestones?.FirstOrDefault(m => Same(m.Name, milestone.Name));
                if (old?.Date is { } from && milestone.Date is { } to && from != to)
                {
                    var days = to.DayNumber - from.DayNumber;
                    var positions = rows.Where(a => a.ProjectId == project.Id).OrderBy(a => a.FirstDay).ThenBy(a => a.Id)
                        .Select(a => Planning.Shifted(a.FirstDay, a.LastDay, from, days) is { } moved
                            ? new ShiftedPosition(a.Id, a.PlannedPersonId, a.PlannedPersonId is { } id && people.TryGetValue(id, out var p) ? p.Name : null,
                                FunctionCodes.Text(a.FunctionCode, a.Trades), a.FirstDay, a.LastDay, moved.First, moved.Last)
                            : null)
                        .OfType<ShiftedPosition>().ToList();
                    if (positions.Count > 0)
                    {
                        proposals.Add(new MilestoneProposal(project.Id, ProjectCodes.Short(project.Code, project.CustomerInitials, project.Customer), milestone.Name, from, to, days, positions));
                        kept.Add(old);
                        continue;
                    }
                }
                kept.Add(milestone);
            }
            if (!kept.SequenceEqual(basis.Milestones ?? []))
            {
                basis.Milestones = kept;
                dirty = true;
            }
        }
        if (dirty) await db.SaveChangesAsync(ct);
        return proposals;
    }

    /// <summary>
    /// Moves the chosen positions of a proposal and takes the new date of the milestone over, so
    /// the proposal is not made again. The people get their notice as for any change by the lead.
    /// </summary>
    public async Task<Outcome<int>> ApplyAsync(Actor actor, Guid departmentId, MilestoneShiftInput input, CancellationToken ct)
    {
        var proposal = (await ProposalsAsync(actor, departmentId, ct)).FirstOrDefault(p => p.ProjectId == input.ProjectId && Same(p.Milestone, input.Milestone ?? ""));
        if (proposal is null) return Outcome<int>.Fail(FieldPlannerErrors.ProposalNotFound);
        var chosen = (input.AssignmentIds ?? []).ToHashSet();
        var moves = proposal.Positions.Where(p => chosen.Contains(p.AssignmentId)).ToDictionary(p => p.AssignmentId, p => (p.NewFirstDay, p.NewLastDay));
        await schedule.ShiftAsync(actor, departmentId, moves, $"milestone {proposal.Milestone}", ct);

        var basis = await db.MilestoneBases.SingleAsync(b => b.DepartmentId == departmentId && b.ProjectId == input.ProjectId, ct);
        basis.Milestones = [.. (basis.Milestones ?? []).Select(m => Same(m.Name, proposal.Milestone) ? m with { Date = proposal.To } : m)];
        await db.SaveChangesAsync(ct);
        return Outcome<int>.Ok(moves.Count);
    }
}
