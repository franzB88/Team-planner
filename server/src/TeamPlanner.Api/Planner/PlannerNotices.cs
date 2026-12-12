using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>What of a position a notice is about: taken before and after a change to see what moved.</summary>
public sealed record AssignmentFacts(Guid? PersonId, AssignmentKind Kind, Guid? ProjectId, Guid? CostCenterId, DateOnly FirstDay, DateOnly LastDay, decimal Share,
    int DaysPerWeek)
{
    public static AssignmentFacts Of(Assignment a) => new(a.PlannedPersonId, a.Kind, a.ProjectId, a.CostCenterId, a.FirstDay, a.LastDay, a.Share, a.DaysPerWeek);
}

/// <summary>A notice as its reader sees it.</summary>
/// <param name="By">The name of the lead who changed the plan.</param>
public sealed record UpdateView(Guid Id, UpdateKind What, AssignmentKind Kind, string Label, DateOnly FirstDay, DateOnly LastDay, DateOnly? FirstDayBefore,
    DateOnly? LastDayBefore, DateTimeOffset At, string By, Guid DepartmentId, string Department, bool Read);

public sealed record UpdatesResponse(int Unread, IReadOnlyList<UpdateView> Items);

/// <summary>
/// The notices a planned person gets when a lead plans them, changes or removes their assignment
/// (docs/field-planner.md, "Updates in the app, no email"), the milestone dates a department last
/// planned with, and how each person arranged Field Planner for themselves. Written by the
/// services that change the plan, before they save.
/// </summary>
public sealed class PlannerNoticeService(PlannerDbContext db, ProjectService projects, PeopleDirectory directory, DepartmentService departments, TimeProvider clock)
{
    /// <summary>How long a notice is listed.</summary>
    public const int KeepDays = 90;
    public const int MaxListed = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---- updates

    /// <summary>
    /// Compares a position before and after a change and writes the notices that follow: the person
    /// who was taken off gets "removed", the one who was put on "planned", the one who stays "changed"
    /// when days, share or target moved. Nothing is written for a change of the note alone.
    /// </summary>
    public async Task NoteChangeAsync(Actor actor, Assignment row, AssignmentFacts before, CancellationToken ct)
    {
        var after = AssignmentFacts.Of(row);
        if (before.PersonId != after.PersonId)
        {
            await NoteAsync(actor, row, before, UpdateKind.Removed, null, ct);
            await NoteAsync(actor, row, after, UpdateKind.Planned, null, ct);
        }
        else if (before != after)
        {
            await NoteAsync(actor, row, after, UpdateKind.Changed,
                before.FirstDay != after.FirstDay || before.LastDay != after.LastDay ? (before.FirstDay, before.LastDay) : null, ct);
        }
    }

    /// <summary>
    /// Adds a notice for the person of <paramref name="facts"/>; none for a position nobody is on,
    /// and none for the person who made the change themselves. The caller saves.
    /// </summary>
    public async Task NoteAsync(Actor actor, Assignment row, AssignmentFacts facts, UpdateKind what, (DateOnly First, DateOnly Last)? before, CancellationToken ct)
    {
        if (facts.PersonId is not { } personId) return;
        var person = await db.PlannedPeople.AsNoTracking().SingleOrDefaultAsync(p => p.Id == personId && p.TenantId == actor.TenantId, ct);
        if (person is null || person.UserId == actor.UserId) return;
        db.PlanUpdates.Add(new PlanUpdate
        {
            TenantId = actor.TenantId,
            PlannedPersonId = personId,
            DepartmentId = row.DepartmentId,
            AssignmentId = row.Id,
            What = what,
            Kind = facts.Kind,
            Label = await LabelAsync(actor.TenantId, facts, ct),
            FirstDay = facts.FirstDay,
            LastDay = facts.LastDay,
            FirstDayBefore = before?.First,
            LastDayBefore = before?.Last,
            At = clock.GetUtcNow(),
            ByUserId = actor.UserId,
        });
    }

    private async Task<string> LabelAsync(Guid tenantId, AssignmentFacts facts, CancellationToken ct)
    {
        if (facts.ProjectId is { } projectId && await projects.FindInRegisterAsync(tenantId, projectId, ct) is { } project)
            return ProjectCodes.Short(project.Code, project.CustomerInitials, project.Customer);
        if (facts.CostCenterId is { } centerId && await db.CostCenters.AsNoTracking().SingleOrDefaultAsync(c => c.Id == centerId, ct) is { } center)
            return center.ShortCode.Length > 0 ? center.ShortCode : center.Number;
        return "";
    }

    /// <summary>The notices of the signed-in person, the newest first.</summary>
    public async Task<UpdatesResponse> MineAsync(Actor actor, CancellationToken ct)
    {
        var personId = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId).Select(p => (Guid?)p.Id)
            .SingleOrDefaultAsync(ct);
        if (personId is null) return new UpdatesResponse(0, []);
        var since = clock.GetUtcNow().AddDays(-KeepDays);
        var rows = await db.PlanUpdates.AsNoTracking().Where(u => u.PlannedPersonId == personId && u.At >= since).OrderByDescending(u => u.Number).Take(MaxListed).ToListAsync(ct);
        var unread = await db.PlanUpdates.CountAsync(u => u.PlannedPersonId == personId && u.At >= since && u.ReadAt == null, ct);
        var names = (await directory.ByIdsAsync(actor.TenantId, [.. rows.Select(u => u.ByUserId).Distinct()], ct)).ToDictionary(p => p.Id, p => p.DisplayName);
        var teams = (await departments.ListAsync(actor.TenantId, ct)).ToDictionary(d => d.Id, d => d.Name);
        return new UpdatesResponse(unread, [.. rows.Select(u => new UpdateView(u.Id, u.What, u.Kind, u.Label, u.FirstDay, u.LastDay, u.FirstDayBefore, u.LastDayBefore,
            u.At, names.GetValueOrDefault(u.ByUserId) ?? "", u.DepartmentId, teams.GetValueOrDefault(u.DepartmentId) ?? "", u.ReadAt is not null))]);
    }

    /// <summary>The person has read their notices.</summary>
    public async Task ReadAsync(Actor actor, CancellationToken ct)
    {
        var personId = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId).Select(p => (Guid?)p.Id)
            .SingleOrDefaultAsync(ct);
        if (personId is null) return;
        var now = clock.GetUtcNow();
        foreach (var row in await db.PlanUpdates.Where(u => u.PlannedPersonId == personId && u.ReadAt == null).ToListAsync(ct)) row.ReadAt = now;
        await db.SaveChangesAsync(ct);
    }

    // ---- milestone dates a department planned with

    /// <summary>
    /// Remembers the milestone dates of a project the first time a department plans in it, so that
    /// a date moved later is noticed. The caller saves.
    /// </summary>
    public async Task RememberAsync(Guid tenantId, Guid departmentId, Guid projectId, CancellationToken ct)
    {
        if (db.MilestoneBases.Local.Any(b => b.ProjectId == projectId && b.DepartmentId == departmentId)
            || await db.MilestoneBases.AnyAsync(b => b.ProjectId == projectId && b.DepartmentId == departmentId, ct)) return;
        var project = await projects.FindInRegisterAsync(tenantId, projectId, ct);
        if (project is null) return;
        db.MilestoneBases.Add(new MilestoneBasis { TenantId = tenantId, DepartmentId = departmentId, ProjectId = projectId, Milestones = [.. project.Milestones ?? []] });
    }

    // ---- the person's own arrangement

    public async Task<PersonalViewData> ViewAsync(Actor actor, CancellationToken ct)
    {
        var row = await db.PersonalViews.AsNoTracking().SingleOrDefaultAsync(v => v.UserId == actor.UserId && v.TenantId == actor.TenantId, ct);
        if (row is null) return new PersonalViewData();
        try
        {
            return JsonSerializer.Deserialize<PersonalViewData>(row.Data, Json) ?? new PersonalViewData();
        }
        catch (JsonException)
        {
            return new PersonalViewData();
        }
    }

    /// <summary>Keeps the settings of the person; <c>null</c> brings the standard back.</summary>
    public async Task<Outcome<PersonalViewData>> SetViewAsync(Actor actor, PersonalViewData? data, CancellationToken ct)
    {
        if (data is { Valid: false }) return Outcome<PersonalViewData>.Fail(FieldPlannerErrors.ViewInvalid);
        var row = await db.PersonalViews.SingleOrDefaultAsync(v => v.UserId == actor.UserId && v.TenantId == actor.TenantId, ct);
        if (data is null)
        {
            if (row is not null) db.PersonalViews.Remove(row);
        }
        else
        {
            if (row is null) db.PersonalViews.Add(row = new PersonalView { UserId = actor.UserId, TenantId = actor.TenantId });
            (row.Data, row.ChangedAt) = (JsonSerializer.Serialize(data, Json), clock.GetUtcNow());
        }
        await db.SaveChangesAsync(ct);
        return Outcome<PersonalViewData>.Ok(data ?? new PersonalViewData());
    }
}
