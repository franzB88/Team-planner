using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>A line of the schedule: a member of the team.</summary>
/// <param name="Self">The line of the person who asks.</param>
public sealed record SchedulePerson(Guid PersonId, Guid MemberId, string Name, string? Company, bool Internal, string Function, string Field,
    IReadOnlyList<string> Trades, string Code, string RoleLabel, bool Self);

/// <summary>A bar of the schedule.</summary>
/// <param name="PersonId">Who is planned; null on a position nobody is on yet.</param>
/// <param name="Label">What the bar shows: the short code of the project or of the cost center; empty for vacation and training.</param>
/// <param name="Own">The row belongs to the plan of the department asked for; otherwise another department planned the person.</param>
/// <param name="Department">The name of the department that planned it, when it is not the one asked for.</param>
/// <param name="Overbooked">On at least one day the shares of the person add up to more than 1.</param>
/// <param name="Mine">The person who asks is planned here; they may move it and enter the travel data.</param>
/// <param name="Changed">The team member moved it and the lead has not opened it since (told to the leads only).</param>
/// <param name="TravelMissing">Work in a project whose travel data is not complete; null for whoever may not read travel data, and where none is needed.</param>
/// <param name="Stays">The stays on site that have both days, in their order: the bar is drawn split into them. Null as <paramref name="TravelMissing"/>.</param>
public sealed record AssignmentView(Guid Id, Guid? PersonId, AssignmentKind Kind, Guid? ProjectId, Guid? WbsElementId, Guid? CostCenterId, string Label,
    string Function, string Field, IReadOnlyList<string> Trades, string Code, DateOnly FirstDay, DateOnly LastDay, decimal Share, int DaysPerWeek, string Note,
    bool Own, string? Department, bool Overbooked, bool Mine = false, bool Changed = false, bool? TravelMissing = null, IReadOnlyList<StaySpan>? Stays = null);

/// <summary>The days of one stay on site, from the arrival to the departure.</summary>
public sealed record StaySpan(DateOnly FirstDay, DateOnly LastDay);

/// <summary>A project that has bars in the schedule, with the milestones the schedule marks.</summary>
/// <param name="Colour">Which of the eight colours of the schedule the bars of the project have (0 to 7); it stays with the project.</param>
/// <param name="InUse">The rest of the app uses the project: its drawings and project information can be opened there.</param>
public sealed record ScheduleProject(Guid Id, string Code, string ShortCode, string Name, string? Customer, IReadOnlyList<ProjectMilestone> Milestones, int Colour = 0,
    bool InUse = false, string? Site = null);

/// <param name="PlantName">The name of the trade the plant suffix stands for (820: Oven); empty without a suffix or for one the list does not know.</param>
public sealed record WbsElementView(Guid Id, Guid ProjectId, string Account, string PlantSuffix, string Code, string PlantName);

/// <summary>The plan of a department between two days.</summary>
/// <param name="CanEdit">The person plans this department (a lead).</param>
/// <param name="Whole">The whole plan of the team; false for an external, who gets only the own line.</param>
public sealed record ScheduleResponse(Guid DepartmentId, string DepartmentName, DateOnly From, DateOnly To, IReadOnlyList<SchedulePerson> People,
    IReadOnlyList<AssignmentView> Assignments, IReadOnlyList<ScheduleProject> Projects, IReadOnlyList<WbsElementView> WbsElements,
    IReadOnlyList<CostCenterView> CostCenters, PlannerSettings Settings, bool CanEdit, bool Whole);

/// <summary>
/// A position as the lead enters it. Without <paramref name="PersonId"/> nobody is on it yet. Work
/// names a project (with or without a WBS element) or a cost center; vacation and training name
/// only the person and the days. Share and days per week left out are the settings of the department.
/// </summary>
public sealed record AssignmentInput(Guid? PersonId, AssignmentKind Kind, Guid? ProjectId, Guid? WbsElementId, Guid? CostCenterId, string? Function,
    string? Field, IReadOnlyList<string>? Trades, DateOnly FirstDay, DateOnly LastDay, decimal? Share = null, int? DaysPerWeek = null, string? Note = null);

public sealed record WbsElementInput(string Account, string? PlantSuffix = null);

/// <summary>The utilisation plan of one department over the weeks asked for.</summary>
/// <param name="InternalHeads">The internal team members: the 100 % (Franz, 2026-12-02: externals are not part of the base).</param>
/// <param name="Own">The person plans this department.</param>
public sealed record DepartmentUtilisation(Guid DepartmentId, string Name, int InternalHeads, int ExternalHeads, IReadOnlyList<UtilisationWeek> Weeks, bool Own);

public sealed record UtilisationResponse(DateOnly From, int Weeks, IReadOnlyList<DepartmentUtilisation> Departments);

/// <summary>
/// The plan of the departments: positions with and without a person, vacation and training, the
/// WBS elements they are booked on, the overbooking check and the utilisation plan
/// (docs/field-planner.md, build step 4). Projects are read through the Projects service, people
/// through <see cref="PlannerTeamService"/>; who may do what is decided by the caller through
/// <see cref="IPermissionService"/>.
/// </summary>
public sealed class PlannerScheduleService(PlannerDbContext db, PlannerTeamService teams, ProjectService projects, DepartmentService departments,
    PlannerTaskService tasks, PlannerNoticeService notices, IAuditLog audit, TimeProvider clock)
{
    /// <summary>The longest stretch one call reads.</summary>
    public const int MaxRangeDays = 800;
    public const int MaxWeeks = 110;

    // ---- reading

    /// <summary>
    /// The plan of a department. <paramref name="onlyUserId"/> narrows it to the line and the rows
    /// of one account: what an external in the team gets.
    /// </summary>
    public async Task<ScheduleResponse?> ScheduleAsync(Actor actor, Guid departmentId, DateOnly from, DateOnly to, bool canEdit, Guid? onlyUserId, bool readsTravel,
        CancellationToken ct)
    {
        var tenantId = actor.TenantId;
        if (to < from || to.DayNumber - from.DayNumber > MaxRangeDays) to = from.AddDays(MaxRangeDays);
        var names = (await departments.ListAsync(tenantId, ct)).ToDictionary(d => d.Id, d => d.Name);
        var row = await db.PlannerDepartments.AsNoTracking().SingleOrDefaultAsync(d => d.DepartmentId == departmentId && d.TenantId == tenantId && d.Active, ct);
        if (row is null || !names.TryGetValue(departmentId, out var departmentName)) return null;

        var members = await db.TeamMembers.AsNoTracking().Where(m => m.DepartmentId == departmentId && m.TenantId == tenantId).ToListAsync(ct);
        var people = await teams.PeopleAsync(tenantId, [.. members.Select(m => m.PlannedPersonId)], ct);
        if (onlyUserId is { } only) members = [.. members.Where(m => people.TryGetValue(m.PlannedPersonId, out var p) && p.Person.UserId == only)];
        var personIds = members.Select(m => m.PlannedPersonId).ToList();

        // Everything planned for the people of the team, by whichever department: the overbooking
        // check runs across all of them. For the check the rows outside the window count too.
        var ofPeople = await db.Assignments.AsNoTracking().Where(a => a.TenantId == tenantId && a.PlannedPersonId != null && personIds.Contains(a.PlannedPersonId.Value)
            && a.LastDay >= from.AddDays(-Planning.MaxDays)).ToListAsync(ct);
        var overbooked = ofPeople.GroupBy(a => a.PlannedPersonId!.Value).SelectMany(g => Planning.Overbooked([.. g])).ToHashSet();
        var open = onlyUserId is not null
            ? []
            : await db.Assignments.AsNoTracking().Where(a => a.DepartmentId == departmentId && a.PlannedPersonId == null && a.LastDay >= from && a.FirstDay <= to).ToListAsync(ct);
        var rows = ofPeople.Where(a => a.LastDay >= from && a.FirstDay <= to).Concat(open).ToList();

        // Travel data and the highlight of a moved assignment belong to the plan of this department only.
        var ownIds = rows.Where(a => a.DepartmentId == departmentId).Select(a => a.Id).ToList();
        var stays = readsTravel ? (await db.Stays.AsNoTracking().Where(s => ownIds.Contains(s.AssignmentId)).ToListAsync(ct)).ToLookup(s => s.AssignmentId) : null;
        var moved = canEdit
            ? (await db.ChangeRecords.AsNoTracking().Where(c => ownIds.Contains(c.AssignmentId) && !c.SeenByLead).Select(c => c.AssignmentId).Distinct().ToListAsync(ct)).ToHashSet()
            : [];
        var self = people.Values.FirstOrDefault(p => p.Person.UserId == actor.UserId)?.Person.Id;

        var projectIds = rows.Where(a => a.ProjectId is not null).Select(a => a.ProjectId!.Value).Distinct().ToList();
        var register = projectIds.Count == 0 ? [] : await projects.RegisterAsync(tenantId, notInUseOnly: false, ct);
        var colours = ProjectCodes.Colours(register);
        var projectList = register.Where(p => projectIds.Contains(p.Id)).ToList();
        var projectsById = projectList.ToDictionary(p => p.Id);
        var wbs = await db.WbsElements.AsNoTracking().Where(w => w.TenantId == tenantId && projectIds.Contains(w.ProjectId)).ToListAsync(ct);
        var centerIds = rows.Where(a => a.CostCenterId is not null).Select(a => a.CostCenterId!.Value).Distinct().ToList();
        var centers = await db.CostCenters.AsNoTracking().Where(c => c.TenantId == tenantId && (c.DepartmentId == departmentId || centerIds.Contains(c.Id))).ToListAsync(ct);
        var centersById = centers.ToDictionary(c => c.Id);

        string Label(Assignment a) =>
            a.ProjectId is { } projectId && projectsById.TryGetValue(projectId, out var project) ? ProjectCodes.Short(project.Code, project.CustomerInitials, project.Customer)
            : a.CostCenterId is { } centerId && centersById.TryGetValue(centerId, out var center) ? (center.ShortCode.Length > 0 ? center.ShortCode : center.Number)
            : "";

        AssignmentView View(Assignment a)
        {
            var own = a.DepartmentId == departmentId;
            var (function, field) = FunctionCodes.Split(a.FunctionCode);
            // The note of another department's plan is not this team's to read.
            var travel = stays is not null && own && Travels.Needed(a) ? stays[a.Id].ToList() : null;
            return new AssignmentView(a.Id, a.PlannedPersonId, a.Kind, a.ProjectId, a.WbsElementId, a.CostCenterId, Label(a), function, field, a.Trades ?? [],
                FunctionCodes.Text(a.FunctionCode, a.Trades), a.FirstDay, a.LastDay, 1m, a.DaysPerWeek, own ? a.Note : "", own,
                own ? null : names.GetValueOrDefault(a.DepartmentId), overbooked.Contains(a.Id), self is not null && a.PlannedPersonId == self, moved.Contains(a.Id),
                travel is null ? null : !Travels.Complete(travel),
                travel is null ? null : [.. Travels.Ordered(travel).Where(s => s is { ArrivalDay: not null, DepartureDay: not null }).Select(s => new StaySpan(s.ArrivalDay!.Value, s.DepartureDay!.Value))]);
        }

        var lines = members.Where(m => people.ContainsKey(m.PlannedPersonId)).Select(m =>
        {
            var p = people[m.PlannedPersonId];
            var (function, field) = FunctionCodes.Split(m.FunctionCode);
            return new SchedulePerson(p.Person.Id, m.Id, p.Name, p.Company, p.Internal, function, field, m.Trades ?? [], FunctionCodes.Text(m.FunctionCode, m.Trades),
                m.RoleLabel, p.Person.UserId == actor.UserId);
        }).OrderByDescending(p => p.Internal).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        return new ScheduleResponse(departmentId, departmentName, from, to, lines,
            [.. rows.OrderBy(a => a.FirstDay).ThenBy(a => a.Id).Select(View)],
            [.. projectList.OrderBy(p => p.Code).Select(p => new ScheduleProject(p.Id, p.Code, ProjectCodes.Short(p.Code, p.CustomerInitials, p.Customer), p.Name, p.Customer, p.Milestones ?? [], colours[p.Id], p.InUse, p.Site))],
            [.. wbs.OrderBy(w => w.Account).ThenBy(w => w.PlantSuffix).Select(w => WbsView(w, projectsById[w.ProjectId].Code))],
            [.. centers.Where(c => c.DepartmentId == departmentId).OrderBy(c => c.Number).Select(c => new CostCenterView(c.Id, c.Number, c.Name, c.ShortCode))],
            new PlannerSettings(row.WorkingDaysPerWeek, row.DefaultShare), canEdit, onlyUserId is null);
    }

    /// <summary>
    /// The utilisation plans of all departments that use Field Planner, the ones the person plans
    /// first: numbers only, no people and no assignments (Franz, 2026-12-02).
    /// </summary>
    public async Task<UtilisationResponse> UtilisationAsync(Actor actor, IReadOnlySet<Guid> leadOf, DateOnly from, int weeks, CancellationToken ct)
    {
        weeks = Math.Clamp(weeks, 1, MaxWeeks);
        var monday = Planning.WeekStart(from);
        var last = monday.AddDays(weeks * 7 - 1);
        var names = (await departments.ListAsync(actor.TenantId, ct)).ToDictionary(d => d.Id, d => d.Name);
        var active = await db.PlannerDepartments.AsNoTracking().Where(d => d.TenantId == actor.TenantId && d.Active).Select(d => d.DepartmentId).ToListAsync(ct);
        var members = await db.TeamMembers.AsNoTracking().Where(m => m.TenantId == actor.TenantId && active.Contains(m.DepartmentId)).ToListAsync(ct);
        var people = await teams.PeopleAsync(actor.TenantId, [.. members.Select(m => m.PlannedPersonId).Distinct()], ct);
        var rows = await db.Assignments.AsNoTracking().Where(a => a.TenantId == actor.TenantId && active.Contains(a.DepartmentId) && a.LastDay >= monday && a.FirstDay <= last)
            .ToListAsync(ct);
        bool IsInternal(Guid personId) => people.TryGetValue(personId, out var p) && p.Internal;

        var list = active.Where(names.ContainsKey).Select(id =>
        {
            var team = members.Where(m => m.DepartmentId == id && people.ContainsKey(m.PlannedPersonId)).ToList();
            var heads = team.Count(m => IsInternal(m.PlannedPersonId));
            return new DepartmentUtilisation(id, names[id], heads, team.Count - heads,
                Planning.Utilisation([.. rows.Where(a => a.DepartmentId == id)], IsInternal, heads, monday, weeks), leadOf.Contains(id));
        }).OrderByDescending(d => d.Own).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new UtilisationResponse(monday, weeks, list);
    }

    // ---- positions

    public async Task<Outcome<Guid>> AddAsync(Actor actor, Guid departmentId, AssignmentInput input, CancellationToken ct)
    {
        var row = new Assignment { TenantId = actor.TenantId, DepartmentId = departmentId, CreatedAt = clock.GetUtcNow(), CreatedByUserId = actor.UserId };
        if (await ApplyAsync(actor, row, input, ct) is { } error) return Outcome<Guid>.Fail(error);
        db.Assignments.Add(row);
        await tasks.SyncAsync(actor, row, personBefore: null, ct);
        await notices.NoteAsync(actor, row, AssignmentFacts.Of(row), UpdateKind.Planned, null, ct);
        if (row.ProjectId is { } projectId) await notices.RememberAsync(actor.TenantId, departmentId, projectId, ct);
        Record(actor, row, "added");
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    public async Task<Outcome<Guid>> ChangeAsync(Actor actor, Guid departmentId, Guid id, AssignmentInput input, CancellationToken ct)
    {
        var row = await db.Assignments.SingleOrDefaultAsync(a => a.Id == id && a.DepartmentId == departmentId && a.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(FieldPlannerErrors.AssignmentNotFound);
        var before = AssignmentFacts.Of(row);
        var (firstBefore, lastBefore) = (row.FirstDay, row.LastDay);
        if (await ApplyAsync(actor, row, input, ct) is { } error) return Outcome<Guid>.Fail(error);
        await Travels.FollowAsync(db, row, before.PersonId, firstBefore, lastBefore, ct);
        await tasks.SyncAsync(actor, row, before.PersonId, ct);
        await notices.NoteChangeAsync(actor, row, before, ct);
        if (row.ProjectId is { } projectId) await notices.RememberAsync(actor.TenantId, departmentId, projectId, ct);
        Record(actor, row, "changed");
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    public async Task<Outcome<Guid>> RemoveAsync(Actor actor, Guid departmentId, Guid id, CancellationToken ct)
    {
        var row = await db.Assignments.SingleOrDefaultAsync(a => a.Id == id && a.DepartmentId == departmentId && a.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(FieldPlannerErrors.AssignmentNotFound);
        db.Assignments.Remove(row);
        await notices.NoteAsync(actor, row, AssignmentFacts.Of(row), UpdateKind.Removed, null, ct);
        Record(actor, row, "removed");
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>
    /// Moves positions of the department to the given days in one go (a milestone moved): tasks,
    /// notices and the audit entry as for a change by hand. The caller saves.
    /// </summary>
    public async Task ShiftAsync(Actor actor, Guid departmentId, IReadOnlyDictionary<Guid, (DateOnly First, DateOnly Last)> moves, string why, CancellationToken ct)
    {
        var ids = moves.Keys.ToList();
        foreach (var row in await db.Assignments.Where(a => ids.Contains(a.Id) && a.DepartmentId == departmentId && a.TenantId == actor.TenantId).ToListAsync(ct))
        {
            var before = AssignmentFacts.Of(row);
            var (firstBefore, lastBefore) = (row.FirstDay, row.LastDay);
            (row.FirstDay, row.LastDay) = moves[row.Id];
            await Travels.FollowAsync(db, row, row.PlannedPersonId, firstBefore, lastBefore, ct);
            (row.ChangedAt, row.ChangedByUserId) = (clock.GetUtcNow(), actor.UserId);
            await tasks.SyncAsync(actor, row, row.PlannedPersonId, ct);
            await notices.NoteChangeAsync(actor, row, before, ct);
            Record(actor, row, why);
        }
    }

    /// <summary>Checks an input and writes it onto the row; the error code when something does not fit.</summary>
    private async Task<string?> ApplyAsync(Actor actor, Assignment row, AssignmentInput input, CancellationToken ct)
    {
        if (!Enum.IsDefined(input.Kind)) return FieldPlannerErrors.TargetRequired;
        if (input.LastDay < input.FirstDay || input.LastDay.DayNumber - input.FirstDay.DayNumber > Planning.MaxDays || input.FirstDay.Year < 2000)
            return FieldPlannerErrors.DatesInvalid;
        var settings = await db.PlannerDepartments.AsNoTracking().SingleOrDefaultAsync(d => d.DepartmentId == row.DepartmentId && d.TenantId == actor.TenantId && d.Active, ct);
        if (settings is null) return FieldPlannerErrors.DepartmentNotFound;
        // Shares of the week are gone (Franz, 2026-12-03): every position counts as a whole one, whatever is sent.
        const decimal share = 1m;
        var days = input.DaysPerWeek ?? settings.WorkingDaysPerWeek;
        if (days is < 5 or > 7) return FieldPlannerErrors.ShareInvalid;
        var note = (input.Note ?? "").Trim();
        if (note.Length > 500) return FieldPlannerErrors.TooLong;

        TeamMember? member = null;
        if (input.PersonId is { } personId)
        {
            member = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(m => m.DepartmentId == row.DepartmentId && m.PlannedPersonId == personId, ct);
            if (member is null) return FieldPlannerErrors.MemberNotFound;
        }

        if (input.Kind != AssignmentKind.Work)
        {
            if (member is null) return FieldPlannerErrors.PersonRequired;
            (row.ProjectId, row.WbsElementId, row.CostCenterId, row.FunctionCode, row.Trades) = (null, null, null, "", null);
        }
        else
        {
            if (input.ProjectId is null == input.CostCenterId is null) return FieldPlannerErrors.TargetRequired;
            if (input.ProjectId is { } projectId)
            {
                if (await projects.FindInRegisterAsync(actor.TenantId, projectId, ct) is null) return FieldPlannerErrors.ProjectNotFound;
                if (input.WbsElementId is { } wbsId && !await db.WbsElements.AnyAsync(w => w.Id == wbsId && w.ProjectId == projectId && w.TenantId == actor.TenantId, ct))
                    return FieldPlannerErrors.WbsNotFound;
                (row.ProjectId, row.WbsElementId, row.CostCenterId) = (projectId, input.WbsElementId, null);
            }
            else
            {
                if (!await db.CostCenters.AnyAsync(c => c.Id == input.CostCenterId && c.DepartmentId == row.DepartmentId, ct)) return FieldPlannerErrors.CostCenterNotFound;
                (row.ProjectId, row.WbsElementId, row.CostCenterId) = (null, null, input.CostCenterId);
            }
            // A position without a function of its own takes the one of the person it is for. The
            // plants are chosen for each position: nothing is pre-selected (Franz, 2026-12-02).
            if (string.IsNullOrWhiteSpace(input.Function) && member is not null && input.Trades is not { Count: > 0 })
                (row.FunctionCode, row.Trades) = (member.FunctionCode, null);
            else
            {
                var code = await teams.CodeAsync(actor.TenantId, new TeamMemberInput(Function: input.Function, Field: input.Field, Trades: input.Trades), ct);
                if (code.Error is not null) return code.Error;
                (row.FunctionCode, row.Trades) = (code.Code, code.Trades);
            }
        }

        (row.PlannedPersonId, row.Kind, row.FirstDay, row.LastDay, row.Share, row.DaysPerWeek, row.Note) =
            (input.PersonId, input.Kind, input.FirstDay, input.LastDay, share, days, note);
        (row.ChangedAt, row.ChangedByUserId) = (clock.GetUtcNow(), actor.UserId);
        return null;
    }

    private void Record(Actor actor, Assignment row, string what) =>
        audit.Record(AuditActions.FieldPlannerPlanChanged, actor.TenantId, actor.UserId, "assignment", row.Id.ToString(),
            new { what, department = row.DepartmentId, person = row.PlannedPersonId, kind = row.Kind.ToString(), row.ProjectId, row.FirstDay, row.LastDay, row.Share });

    // ---- WBS elements

    public async Task<List<WbsElementView>?> WbsAsync(Guid tenantId, Guid projectId, CancellationToken ct)
    {
        if (await projects.FindInRegisterAsync(tenantId, projectId, ct) is not { } project) return null;
        return [.. (await db.WbsElements.AsNoTracking().Where(w => w.ProjectId == projectId && w.TenantId == tenantId).OrderBy(w => w.Account).ThenBy(w => w.PlantSuffix)
            .ToListAsync(ct)).Select(w => WbsView(w, project.Code))];
    }

    /// <summary>Adds a WBS element to a project; the one that is there already is returned as it is.</summary>
    public async Task<Outcome<WbsElementView>> AddWbsAsync(Actor actor, Guid projectId, WbsElementInput input, CancellationToken ct)
    {
        if (await projects.FindInRegisterAsync(actor.TenantId, projectId, ct) is not { } project) return Outcome<WbsElementView>.Fail(FieldPlannerErrors.ProjectNotFound);
        var account = (input.Account ?? "").Trim().ToUpperInvariant();
        var suffix = (input.PlantSuffix ?? "").Trim().ToUpperInvariant();
        var codes = await teams.CodesAsync(actor.TenantId, false, ct);
        if (codes.WbsAccounts.All(a => a.Code != account) || suffix.Length > 10 || suffix.Any(c => !char.IsAsciiLetterOrDigit(c)))
            return Outcome<WbsElementView>.Fail(FieldPlannerErrors.WbsInvalid);
        var row = await db.WbsElements.SingleOrDefaultAsync(w => w.ProjectId == projectId && w.Account == account && w.PlantSuffix == suffix, ct);
        if (row is null)
        {
            db.WbsElements.Add(row = new WbsElement
            {
                TenantId = actor.TenantId,
                ProjectId = projectId,
                Account = account,
                PlantSuffix = suffix,
                CreatedAt = clock.GetUtcNow(),
                CreatedByUserId = actor.UserId,
            });
            await db.SaveChangesAsync(ct);
        }
        return Outcome<WbsElementView>.Ok(WbsView(row, project.Code));
    }

    public async Task<Outcome<Guid>> RemoveWbsAsync(Actor actor, Guid projectId, Guid id, CancellationToken ct)
    {
        var row = await db.WbsElements.SingleOrDefaultAsync(w => w.Id == id && w.ProjectId == projectId && w.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(FieldPlannerErrors.WbsNotFound);
        if (await db.Assignments.AnyAsync(a => a.WbsElementId == id, ct)) return Outcome<Guid>.Fail(FieldPlannerErrors.WbsInUse);
        db.WbsElements.Remove(row);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>The WBS element is written with the whole project number, the letters of the company (the country) in front (Franz, 2026-12-07: "BR02-2966493-A1M110").</summary>
    private static WbsElementView WbsView(WbsElement w, string projectCode) => new(w.Id, w.ProjectId, w.Account, w.PlantSuffix, w.Code(projectCode),
        FunctionCodes.PlantSuffixes.FirstOrDefault(e => e.Code == w.PlantSuffix)?.Name ?? "");
}
