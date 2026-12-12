using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

public sealed record StandardTaskView(Guid Id, string Title, string Phase, TaskAnchor Anchor, int OffsetDays, bool Preselected, bool ForProject = false);

public sealed record StandardTaskInput(string? Title, string? Phase, TaskAnchor Anchor, int OffsetDays, bool Preselected = true, bool ForProject = false);

/// <summary>The standard tasks of a department.</summary>
public sealed record StandardTasksResponse(IReadOnlyList<StandardTaskView> Tasks, bool CanEdit);

/// <summary>Which standard tasks a department gives in one project.</summary>
/// <param name="Chosen">The lead chose for this project; otherwise these are the pre-selected ones.</param>
public sealed record TaskSelectionView(Guid ProjectId, IReadOnlyList<Guid> StandardTaskIds, bool Chosen);

public sealed record TaskSelectionInput(IReadOnlyList<Guid>? StandardTaskIds);

/// <summary>A planning task as lists show it.</summary>
/// <param name="Project">Short code and name of the project, when the task belongs to one.</param>
/// <param name="Standard">Created from a standard task, when the person was planned or by hand.</param>
/// <param name="Files">How many documents and pictures are attached.</param>
/// <param name="ForProject">A task of the whole project that can be handed over; otherwise the person's own.</param>
/// <param name="Role">Function, field and plants of the position the task belongs to, which tell the tasks of several positions in one project apart; empty without one.</param>
/// <param name="ProjectInUse">The rest of the app uses the project: its drawings and project information can be opened there.</param>
public sealed record PlannerTaskView(Guid Id, Guid DepartmentId, Guid PersonId, string Person, Guid? ProjectId, string? Project, string Title, string Phase,
    DateOnly? DueDay, bool Done, bool Standard, int Files = 0, bool ForProject = false, bool ProjectInUse = false, string Role = "");

/// <summary>A task the lead gives by hand: an individual one with its title, or a standard task of the department (<paramref name="StandardTaskId"/>).</summary>
public sealed record PlannerTaskInput(Guid PersonId, string? Title, DateOnly? DueDay = null, Guid? ProjectId = null, Guid? StandardTaskId = null, string? Note = null, bool ForProject = false);

/// <summary>Somebody of the team a task of the whole project can be handed to.</summary>
public sealed record TaskPersonView(Guid Id, string Name);

public sealed record TaskHandOverInput(Guid PersonId);

/// <summary>What the lead changes on a task.</summary>
public sealed record PlannerTaskChange(string? Title, DateOnly? DueDay, string? Note);

/// <summary>A document or picture of a task with a short-lived address the browser loads it from.</summary>
public sealed record TaskFileView(Guid Id, string? FileName, string ContentType, long SizeBytes, bool IsImage, string UploadedBy, DateTimeOffset UploadedAt, string Url,
    bool CanRemove);

/// <summary>One task opened: everything about it and what the person who asks may do.</summary>
/// <param name="CanEdit">A lead of the department: title, due day, note, removing.</param>
/// <param name="CanTick">The person whose task it is, or a lead: ticking and attaching.</param>
/// <param name="HandOverTo">For a task of the whole project, to whoever may hand it over (its person or a lead): the others of the team who can sign in.</param>
public sealed record PlannerTaskDetail(PlannerTaskView Task, string Note, string CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? DoneAt,
    IReadOnlyList<TaskFileView> Files, bool CanEdit, bool CanTick, IReadOnlyList<TaskPersonView>? HandOverTo = null);

/// <summary>What a planning task takes as attachment; the type is read from the content, because the file is served to other people later.</summary>
public static class TaskFileTypes
{
    private static readonly Dictionary<string, string> Zipped = new(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    };

    private static readonly Dictionary<string, string> Compound = new(StringComparer.OrdinalIgnoreCase)
    {
        [".doc"] = "application/msword",
        [".xls"] = "application/vnd.ms-excel",
        [".ppt"] = "application/vnd.ms-powerpoint",
    };

    /// <summary>
    /// The content type of a picture (JPEG, PNG, WebP), a PDF or an Office file, or null for
    /// anything else. An Office file is told by its container (ZIP, or the older compound file)
    /// together with the ending of its name; a browser downloads these and never runs them.
    /// </summary>
    public static string? Detect(ReadOnlySpan<byte> head, string? fileName)
    {
        if (AttachmentTypes.Detect(head) is { } known) return known;
        var ending = Path.GetExtension(fileName ?? "");
        if (head.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04])) return Zipped.GetValueOrDefault(ending);
        if (head.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])) return Compound.GetValueOrDefault(ending);
        return null;
    }
}

/// <summary>An open OpTasks task of the person, with the link that opens it in OpTasks.</summary>
public sealed record OpenItemView(string Id, string Label, string Subject, DateOnly? Deadline, bool Overdue, string? ProjectNumber, string Link);

/// <summary>What the person has to do: the own planning tasks, and the open items of the rest of the app (read only).</summary>
public sealed record MyTasksResponse(IReadOnlyList<PlannerTaskView> Tasks, IReadOnlyList<OpenItemView> OpenItems);

public sealed record TaskDoneInput(bool Done);

/// <summary>
/// The planning tasks (docs/field-planner.md, build step 6). They are Field Planner's own and have
/// nothing to do with the items of the rest of the app (Franz, 2026-12-02: "ganz unabhängig
/// voneinander"); the person's open OpTasks tasks are only shown next to them, read through
/// <see cref="OpenTasksClient"/>, never changed.
/// </summary>
public sealed class PlannerTaskService(PlannerDbContext db, PlannerTeamService teams, ProjectService projects, OpenTasksClient openTasks, FileService files, PeopleDirectory directory,
    TimeProvider clock)
{
    public const int MaxFiles = 30;
    public const long MaxFileBytes = 20 * 1024 * 1024;

    public const int MaxStandardTasks = 100;
    private const int MaxOffset = 366;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>
    /// A task given today is due today at the earliest (UX review 2026-12-07): whoever plans at
    /// short notice ("14 days before the first day" lies in the past) does not create tasks that
    /// are overdue the moment they appear.
    /// </summary>
    private DateOnly NotBeforeToday(DateOnly due) => due < Today ? Today : due;

    // ---- standard tasks

    public async Task<StandardTasksResponse> StandardAsync(Guid tenantId, Guid departmentId, bool canEdit, CancellationToken ct)
    {
        var tasks = await db.StandardTasks.AsNoTracking().Where(t => t.DepartmentId == departmentId && t.TenantId == tenantId).ToListAsync(ct);
        return new StandardTasksResponse([.. Ordered(tasks).Select(View)], canEdit);
    }

    private static IEnumerable<StandardTask> Ordered(IEnumerable<StandardTask> tasks) =>
        tasks.OrderBy(t => t.Anchor).ThenBy(t => t.OffsetDays).ThenBy(t => t.Position).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase);

    private static StandardTaskView View(StandardTask t) => new(t.Id, t.Title, t.Phase, t.Anchor, t.OffsetDays, t.Preselected, t.ForProject);

    /// <summary>Adds a standard task (<paramref name="id"/> null) or changes one. Tasks already given to people keep their title.</summary>
    public async Task<Outcome<StandardTaskView>> PutStandardAsync(Actor actor, Guid departmentId, Guid? id, StandardTaskInput input, CancellationToken ct)
    {
        var title = (input.Title ?? "").Trim();
        var phase = (input.Phase ?? "").Trim();
        if (title.Length is 0 or > 200 || phase.Length > 50 || !Enum.IsDefined(input.Anchor) || Math.Abs(input.OffsetDays) > MaxOffset)
            return Outcome<StandardTaskView>.Fail(FieldPlannerErrors.TaskInvalid);
        StandardTask? task;
        if (id is null)
        {
            var count = await db.StandardTasks.CountAsync(t => t.DepartmentId == departmentId && t.TenantId == actor.TenantId, ct);
            if (count >= MaxStandardTasks) return Outcome<StandardTaskView>.Fail(FieldPlannerErrors.TaskInvalid);
            db.StandardTasks.Add(task = new StandardTask { TenantId = actor.TenantId, DepartmentId = departmentId, Title = title, Position = count });
        }
        else
        {
            task = await db.StandardTasks.SingleOrDefaultAsync(t => t.Id == id && t.DepartmentId == departmentId && t.TenantId == actor.TenantId, ct);
            if (task is null) return Outcome<StandardTaskView>.Fail(FieldPlannerErrors.StandardTaskNotFound);
        }
        (task.Title, task.Phase, task.Anchor, task.OffsetDays, task.Preselected, task.ForProject) = (title, phase, input.Anchor, input.OffsetDays, input.Preselected, input.ForProject);
        await db.SaveChangesAsync(ct);
        return Outcome<StandardTaskView>.Ok(View(task));
    }

    /// <summary>Takes a standard task off the list. The tasks people already have stay with them.</summary>
    public async Task<Outcome<Guid>> RemoveStandardAsync(Actor actor, Guid departmentId, Guid id, CancellationToken ct)
    {
        var task = await db.StandardTasks.SingleOrDefaultAsync(t => t.Id == id && t.DepartmentId == departmentId && t.TenantId == actor.TenantId, ct);
        if (task is null) return Outcome<Guid>.Fail(FieldPlannerErrors.StandardTaskNotFound);
        db.StandardTasks.Remove(task);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>The ids that are standard tasks of the department, each once.</summary>
    private async Task<List<Guid>> KnownAsync(Guid tenantId, Guid departmentId, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        var wanted = (ids ?? []).Distinct().ToList();
        return wanted.Count == 0 ? [] : await db.StandardTasks.Where(t => t.DepartmentId == departmentId && t.TenantId == tenantId && wanted.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
    }

    // ---- selection per project

    public async Task<TaskSelectionView?> SelectionAsync(Guid tenantId, Guid departmentId, Guid projectId, CancellationToken ct)
    {
        if (await projects.FindInRegisterAsync(tenantId, projectId, ct) is null) return null;
        var chosen = await db.ProjectTaskSelections.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == projectId && s.DepartmentId == departmentId, ct);
        return new TaskSelectionView(projectId, [.. (await SelectedAsync(tenantId, departmentId, projectId, ct)).Select(t => t.Id)], chosen is not null);
    }

    public async Task<Outcome<TaskSelectionView>> SetSelectionAsync(Actor actor, Guid departmentId, Guid projectId, TaskSelectionInput input, CancellationToken ct)
    {
        if (await projects.FindInRegisterAsync(actor.TenantId, projectId, ct) is null) return Outcome<TaskSelectionView>.Fail(FieldPlannerErrors.ProjectNotFound);
        var ids = await KnownAsync(actor.TenantId, departmentId, input.StandardTaskIds, ct);
        var row = await db.ProjectTaskSelections.SingleOrDefaultAsync(s => s.ProjectId == projectId && s.DepartmentId == departmentId, ct);
        if (row is null) db.ProjectTaskSelections.Add(row = new ProjectTaskSelection { ProjectId = projectId, DepartmentId = departmentId, TenantId = actor.TenantId });
        row.StandardTaskIds = ids;
        await db.SaveChangesAsync(ct);
        return Outcome<TaskSelectionView>.Ok(new TaskSelectionView(projectId, ids, true));
    }

    /// <summary>The standard tasks a department gives in a project: what the lead chose, otherwise the pre-selected ones.</summary>
    private async Task<List<StandardTask>> SelectedAsync(Guid tenantId, Guid departmentId, Guid projectId, CancellationToken ct)
    {
        var all = await db.StandardTasks.AsNoTracking().Where(t => t.DepartmentId == departmentId && t.TenantId == tenantId).ToListAsync(ct);
        var chosen = await db.ProjectTaskSelections.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == projectId && s.DepartmentId == departmentId, ct);
        var ids = chosen?.StandardTaskIds;
        return [.. Ordered(all.Where(t => chosen is null ? t.Preselected : ids is not null && ids.Contains(t.Id)))];
    }

    // ---- tasks

    /// <summary>
    /// Keeps the planning tasks of a position in step with it; called by whoever changes the
    /// position, before saving. A person with an account who is newly planned into a project gets
    /// the standard tasks chosen for it; open tasks follow a new person and the moved days; a
    /// position that is no longer work in a project for somebody with an account loses its open
    /// tasks. Which standard tasks a position gets is the lead's choice for it
    /// (<see cref="Assignment.StandardTaskIds"/>), otherwise what the department gives in the project. People without access get no tasks (they cannot sign in to tick them). A standard
    /// task of the whole project is given once: to the first person of the department planned
    /// there; it does not follow the position afterwards, it is handed over instead.
    /// </summary>
    public async Task SyncAsync(Actor actor, Assignment row, Guid? personBefore, CancellationToken ct)
    {
        var existing = await db.PlannerTasks.Where(t => t.AssignmentId == row.Id).ToListAsync(ct);
        var hasAccount = row.PlannedPersonId is { } personId && await db.PlannedPeople.AnyAsync(p => p.Id == personId && p.UserId != null, ct);
        if (row.Kind != AssignmentKind.Work || row.ProjectId is not { } projectId || !hasAccount)
        {
            db.PlannerTasks.RemoveRange(existing.Where(t => !t.Done));
            return;
        }
        var standards = (await db.StandardTasks.AsNoTracking().Where(t => t.DepartmentId == row.DepartmentId).ToListAsync(ct)).ToDictionary(t => t.Id);
        foreach (var task in existing.Where(t => !t.Done))
        {
            task.PlannedPersonId = row.PlannedPersonId!.Value;
            if (task.StandardTaskId is not { } standardId || !standards.TryGetValue(standardId, out var standard)) continue;
            // A task that was not overdue does not become overdue because its position moved.
            var due = standard.Due(row);
            task.DueDay = due < Today && task.DueDay >= Today ? Today : due;
        }
        if (personBefore == row.PlannedPersonId) return;
        await GiveAsync(actor, row, projectId, existing, ct);
    }

    /// <summary>
    /// The standard tasks a position gets: what the lead chose for it, otherwise what the
    /// department gives in the project.
    /// </summary>
    private async Task<List<StandardTask>> WantedAsync(Assignment row, Guid projectId, CancellationToken ct)
    {
        if (row.StandardTaskIds is not { } chosen) return await SelectedAsync(row.TenantId, row.DepartmentId, projectId, ct);
        var all = await db.StandardTasks.AsNoTracking().Where(t => t.DepartmentId == row.DepartmentId && t.TenantId == row.TenantId).ToListAsync(ct);
        return [.. Ordered(all.Where(t => chosen.Contains(t.Id)))];
    }

    /// <summary>
    /// Gives the person of a position the standard tasks of the position they do not have yet. A
    /// task of the whole project the project has already is left out.
    /// </summary>
    private async Task GiveAsync(Actor actor, Assignment row, Guid projectId, List<PlannerTask> existing, CancellationToken ct)
    {
        var have = existing.Where(t => t.StandardTaskId is not null).Select(t => t.StandardTaskId!.Value).ToHashSet();
        // What the project has already, also from a position planned in the same request and not saved yet.
        var ofProject = (await db.PlannerTasks.AsNoTracking().Where(t => t.DepartmentId == row.DepartmentId && t.ProjectId == projectId && t.ForProject && t.StandardTaskId != null)
            .Select(t => new { Standard = t.StandardTaskId!.Value, t.PlannedPersonId }).ToListAsync(ct))
            .Concat(db.PlannerTasks.Local.Where(t => t.DepartmentId == row.DepartmentId && t.ProjectId == projectId && t.ForProject && t.StandardTaskId != null)
                .Select(t => new { Standard = t.StandardTaskId!.Value, t.PlannedPersonId }))
            .ToList();
        foreach (var standard in (await WantedAsync(row, projectId, ct)).Where(s => !have.Contains(s.Id)))
        {
            var given = standard.ForProject && ofProject.Any(t => t.Standard == standard.Id);
            // The project has the task of the whole project already.
            if (given) continue;
            var whole = standard.ForProject && !given;
            db.PlannerTasks.Add(new PlannerTask
            {
                TenantId = actor.TenantId,
                DepartmentId = row.DepartmentId,
                PlannedPersonId = row.PlannedPersonId!.Value,
                AssignmentId = whole ? null : row.Id,
                ForProject = whole,
                StandardTaskId = standard.Id,
                ProjectId = projectId,
                Title = standard.Title,
                Phase = standard.Phase,
                DueDay = NotBeforeToday(standard.Due(row)),
                CreatedAt = clock.GetUtcNow(),
                CreatedByUserId = actor.UserId,
            });
        }
    }

    /// <summary>The own planning tasks across all departments (open ones, and what was ticked in the last two weeks), and the open items of the rest of the app.</summary>
    public async Task<MyTasksResponse> MineAsync(Actor actor, CancellationToken ct)
    {
        var self = await db.PlannedPeople.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId, ct);
        var recently = clock.GetUtcNow().AddDays(-14);
        var tasks = self is null ? [] : await db.PlannerTasks.AsNoTracking().Where(t => t.PlannedPersonId == self.Id && (!t.Done || t.DoneAt >= recently)).ToListAsync(ct);
        var email = (await directory.ByIdsAsync(actor.TenantId, [actor.UserId], ct)).FirstOrDefault()?.Email ?? "";
        var open = (await openTasks.OfAsync(email, ct)).Select(i => new OpenItemView(i.Id, i.Number, i.Subject, i.Deadline, i.Overdue, i.ProjectNumber, i.Link)).ToList();
        return new MyTasksResponse(await ViewsAsync(actor.TenantId, tasks, ct), open);
    }

    /// <summary>
    /// The planning tasks of a department: every open one, and what was ticked in the last two
    /// weeks. Asked for one project or one person, all of them, the done ones as well.
    /// </summary>
    public async Task<List<PlannerTaskView>> OfDepartmentAsync(Guid tenantId, Guid departmentId, Guid? projectId, Guid? personId, CancellationToken ct)
    {
        var recently = clock.GetUtcNow().AddDays(-14);
        var query = db.PlannerTasks.AsNoTracking().Where(t => t.DepartmentId == departmentId && t.TenantId == tenantId);
        if (projectId is not null) query = query.Where(t => t.ProjectId == projectId);
        if (personId is not null) query = query.Where(t => t.PlannedPersonId == personId);
        if (projectId is null && personId is null) query = query.Where(t => !t.Done || t.DoneAt >= recently);
        return await ViewsAsync(tenantId, await query.ToListAsync(ct), ct);
    }

    private async Task<List<PlannerTaskView>> ViewsAsync(Guid tenantId, List<PlannerTask> tasks, CancellationToken ct)
    {
        if (tasks.Count == 0) return [];
        var ids = tasks.Select(t => t.Id).ToList();
        var attached = await db.PlannerTaskFiles.AsNoTracking().Where(f => ids.Contains(f.TaskId)).GroupBy(f => f.TaskId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var people = await teams.PeopleAsync(tenantId, [.. tasks.Select(t => t.PlannedPersonId).Distinct()], ct);
        var projectIds = tasks.Where(t => t.ProjectId is not null).Select(t => t.ProjectId!.Value).ToHashSet();
        var register = projectIds.Count == 0 ? [] : (await projects.RegisterAsync(tenantId, notInUseOnly: false, ct)).Where(p => projectIds.Contains(p.Id)).ToList();
        var names = register.ToDictionary(p => p.Id, p => $"{ProjectCodes.Short(p.Code, p.CustomerInitials, p.Customer)} · {p.Name}");
        var inUse = register.Where(p => p.InUse).Select(p => p.Id).ToHashSet();
        var positionIds = tasks.Where(t => t.AssignmentId is not null).Select(t => t.AssignmentId!.Value).Distinct().ToList();
        var roles = positionIds.Count == 0 ? [] : (await db.Assignments.AsNoTracking().Where(a => positionIds.Contains(a.Id)).Select(a => new { a.Id, a.FunctionCode, a.Trades }).ToListAsync(ct))
            .ToDictionary(a => a.Id, a => FunctionCodes.Text(a.FunctionCode, a.Trades));
        string Role(Guid position) => roles.GetValueOrDefault(position) ?? "";
        return [.. tasks.OrderBy(t => t.Done).ThenBy(t => t.DueDay ?? DateOnly.MaxValue).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new PlannerTaskView(t.Id, t.DepartmentId, t.PlannedPersonId, people.GetValueOrDefault(t.PlannedPersonId)?.Name ?? "", t.ProjectId,
                t.ProjectId is { } id ? names.GetValueOrDefault(id) : null, t.Title, t.Phase, t.DueDay, t.Done, t.StandardTaskId is not null, attached.GetValueOrDefault(t.Id), t.ForProject,
                t.ProjectId is { } used && inUse.Contains(used), t.AssignmentId is { } position ? Role(position) : ""))];
    }

    /// <summary>
    /// A task the lead gives by hand to somebody of the team who can sign in: an individual one
    /// with its title, or one of the standard tasks of the department. A standard task the person
    /// has open in that project already is not given twice. Without a due day a standard task is
    /// due as its rule says, counted from the person's assignment in the project. A task of the
    /// whole project needs its project; as a standard task the project has it only once, whoever
    /// has it.
    /// </summary>
    public async Task<Outcome<Guid>> AddAsync(Actor actor, Guid departmentId, PlannerTaskInput input, CancellationToken ct)
    {
        var note = (input.Note ?? "").Trim();
        if (note.Length > 2000) return Outcome<Guid>.Fail(FieldPlannerErrors.TooLong);
        if (!await db.TeamMembers.AnyAsync(m => m.DepartmentId == departmentId && m.PlannedPersonId == input.PersonId && m.TenantId == actor.TenantId, ct)
            || !await db.PlannedPeople.AnyAsync(p => p.Id == input.PersonId && p.UserId != null, ct))
            return Outcome<Guid>.Fail(FieldPlannerErrors.MemberNotFound);
        if (input.ProjectId is { } projectId && await projects.FindInRegisterAsync(actor.TenantId, projectId, ct) is null) return Outcome<Guid>.Fail(FieldPlannerErrors.ProjectNotFound);
        var (title, phase, due) = ((input.Title ?? "").Trim(), "", input.DueDay);
        var forProject = input.ForProject;
        if (input.StandardTaskId is { } standardId)
        {
            var standard = await db.StandardTasks.AsNoTracking().SingleOrDefaultAsync(t => t.Id == standardId && t.DepartmentId == departmentId && t.TenantId == actor.TenantId, ct);
            if (standard is null) return Outcome<Guid>.Fail(FieldPlannerErrors.StandardTaskNotFound);
            forProject = standard.ForProject;
            var same = await db.PlannerTasks.AsNoTracking().FirstOrDefaultAsync(t => t.DepartmentId == departmentId && (forProject || t.PlannedPersonId == input.PersonId)
                && t.StandardTaskId == standardId && t.ProjectId == input.ProjectId && !t.Done, ct);
            if (same is not null) return Outcome<Guid>.Ok(same.Id);
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var position = input.ProjectId is null ? null : await db.Assignments.AsNoTracking()
                .Where(a => a.DepartmentId == departmentId && a.PlannedPersonId == input.PersonId && a.ProjectId == input.ProjectId)
                .OrderBy(a => a.LastDay >= today ? 0 : 1).ThenBy(a => a.FirstDay).FirstOrDefaultAsync(ct);
            (title, phase, due) = (standard.Title, standard.Phase, input.DueDay ?? (position is null ? null : NotBeforeToday(standard.Due(position))));
        }
        if (title.Length is 0 or > 200 || (forProject && input.ProjectId is null)) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskInvalid);
        var task = new PlannerTask
        {
            ForProject = forProject,
            TenantId = actor.TenantId,
            DepartmentId = departmentId,
            PlannedPersonId = input.PersonId,
            ProjectId = input.ProjectId,
            StandardTaskId = input.StandardTaskId,
            Title = title,
            Phase = phase,
            DueDay = due,
            Note = note,
            CreatedAt = clock.GetUtcNow(),
            CreatedByUserId = actor.UserId,
        };
        db.PlannerTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(task.Id);
    }

    /// <summary>The lead changes title, due day and note of a task.</summary>
    public async Task<Outcome<Guid>> ChangeAsync(Actor actor, Guid id, PlannerTaskChange input, IReadOnlySet<Guid> leadOf, CancellationToken ct)
    {
        var task = await db.PlannerTasks.SingleOrDefaultAsync(t => t.Id == id && t.TenantId == actor.TenantId, ct);
        if (task is null || !leadOf.Contains(task.DepartmentId)) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        var title = (input.Title ?? "").Trim();
        var note = (input.Note ?? "").Trim();
        if (title.Length is 0 or > 200) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskInvalid);
        if (note.Length > 2000) return Outcome<Guid>.Fail(FieldPlannerErrors.TooLong);
        (task.Title, task.DueDay, task.Note) = (title, input.DueDay, note);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>The task with the right to it: the person whose task it is, a lead of its department, or somebody who reads the lists (<paramref name="reads"/>).</summary>
    private async Task<(PlannerTask? Task, bool Lead, bool Own)> FindAsync(Actor actor, Guid id, IReadOnlySet<Guid> leadOf, bool reads, bool tracked, CancellationToken ct)
    {
        var task = await (tracked ? db.PlannerTasks : db.PlannerTasks.AsNoTracking()).SingleOrDefaultAsync(t => t.Id == id && t.TenantId == actor.TenantId, ct);
        if (task is null) return (null, false, false);
        var lead = leadOf.Contains(task.DepartmentId);
        var own = await db.PlannedPeople.AnyAsync(p => p.Id == task.PlannedPersonId && p.UserId == actor.UserId, ct);
        return lead || own || reads ? (task, lead, own) : (null, false, false);
    }

    /// <summary>One task opened, with its note and what is attached.</summary>
    public async Task<PlannerTaskDetail?> DetailAsync(Actor actor, Guid id, IReadOnlySet<Guid> leadOf, bool reads, CancellationToken ct)
    {
        var (task, lead, own) = await FindAsync(actor, id, leadOf, reads, tracked: false, ct);
        if (task is null) return null;
        var rows = await db.PlannerTaskFiles.AsNoTracking().Where(f => f.TaskId == id)
            .Join(db.StoredFiles, f => f.FileId, s => s.Id, (f, s) => new { f.Id, f.UploadedByUserId, f.UploadedAt, File = s }).OrderBy(x => x.UploadedAt).ToListAsync(ct);
        var names = (await directory.ByIdsAsync(actor.TenantId, [.. rows.Select(r => r.UploadedByUserId).Append(task.CreatedByUserId).Distinct()], ct))
            .ToDictionary(p => p.Id, p => p.DisplayName);
        var attached = new List<TaskFileView>();
        foreach (var row in rows)
        {
            if (await files.CreateReadUrlAsync(row.File.Id, ct) is not { } url) continue;
            attached.Add(new TaskFileView(row.Id, row.File.OriginalFileName, row.File.ContentType, row.File.SizeBytes, AttachmentTypes.IsImage(row.File.ContentType),
                names.GetValueOrDefault(row.UploadedByUserId) ?? "", row.UploadedAt, url.ToString(), lead || row.UploadedByUserId == actor.UserId));
        }
        var view = (await ViewsAsync(actor.TenantId, [task], ct))[0];
        List<TaskPersonView>? handOverTo = null;
        if (task.ForProject && (lead || own))
        {
            var memberIds = await db.TeamMembers.AsNoTracking().Where(m => m.DepartmentId == task.DepartmentId && m.PlannedPersonId != task.PlannedPersonId)
                .Join(db.PlannedPeople.Where(p => p.UserId != null), m => m.PlannedPersonId, p => p.Id, (m, p) => p.Id).ToListAsync(ct);
            handOverTo = [.. (await teams.PeopleAsync(actor.TenantId, memberIds, ct)).Select(p => new TaskPersonView(p.Key, p.Value.Name))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        return new PlannerTaskDetail(view, task.Note, names.GetValueOrDefault(task.CreatedByUserId) ?? "", task.CreatedAt, task.DoneAt, attached, lead, lead || own, handOverTo);
    }

    /// <summary>
    /// Hands a task of the whole project to somebody else of the team who can sign in: a lead of
    /// the department, or the person who has it. A person's own task stays with the person.
    /// </summary>
    public async Task<Outcome<Guid>> HandOverAsync(Actor actor, Guid id, Guid personId, IReadOnlySet<Guid> leadOf, CancellationToken ct)
    {
        var (task, _, _) = await FindAsync(actor, id, leadOf, reads: false, tracked: true, ct);
        if (task is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        if (!task.ForProject) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskInvalid);
        if (!await db.TeamMembers.AnyAsync(m => m.DepartmentId == task.DepartmentId && m.PlannedPersonId == personId && m.TenantId == actor.TenantId, ct)
            || !await db.PlannedPeople.AnyAsync(p => p.Id == personId && p.UserId != null, ct))
            return Outcome<Guid>.Fail(FieldPlannerErrors.MemberNotFound);
        task.PlannedPersonId = personId;
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>
    /// Attaches a document or a picture to a task: the person whose task it is, or a lead. The
    /// type is taken from the content (<see cref="TaskFileTypes"/>), not from what the browser claims.
    /// </summary>
    public async Task<Outcome<Guid>> AttachAsync(Actor actor, Guid id, string? fileName, Stream body, IReadOnlySet<Guid> leadOf, CancellationToken ct)
    {
        var (task, lead, own) = await FindAsync(actor, id, leadOf, reads: false, tracked: false, ct);
        if (task is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        if (await db.PlannerTaskFiles.CountAsync(f => f.TaskId == id, ct) >= MaxFiles) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskFilesFull);
        var head = new byte[16];
        var read = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        if (TaskFileTypes.Detect(head.AsSpan(0, read), fileName) is not { } contentType) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskFileNotAllowed);
        await using var content = new PrefixedStream(head.AsMemory(0, read), body);
        var file = await files.StoreAsync(actor.TenantId, FileContainer.Media, content, contentType, fileName, actor.UserId, ct);
        var row = new PlannerTaskFile { TenantId = actor.TenantId, TaskId = id, FileId = file.Id, UploadedByUserId = actor.UserId, UploadedAt = clock.GetUtcNow() };
        db.PlannerTaskFiles.Add(row);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>Takes an attachment off a task: whoever attached it, or a lead. The stored file itself is never changed.</summary>
    public async Task<Outcome<Guid>> DetachAsync(Actor actor, Guid id, Guid fileId, IReadOnlySet<Guid> leadOf, CancellationToken ct)
    {
        var (task, lead, _) = await FindAsync(actor, id, leadOf, reads: false, tracked: false, ct);
        var row = task is null ? null : await db.PlannerTaskFiles.SingleOrDefaultAsync(f => f.Id == fileId && f.TaskId == id, ct);
        if (row is null || (!lead && row.UploadedByUserId != actor.UserId)) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        db.PlannerTaskFiles.Remove(row);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(fileId);
    }

    public async Task<Outcome<Guid>> RemoveAsync(Actor actor, Guid departmentId, Guid id, CancellationToken ct)
    {
        var task = await db.PlannerTasks.SingleOrDefaultAsync(t => t.Id == id && t.DepartmentId == departmentId && t.TenantId == actor.TenantId, ct);
        if (task is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        db.PlannerTasks.Remove(task);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    /// <summary>Ticks a task or takes the tick back: the person whose task it is, or a lead of its department (<paramref name="leadOf"/>).</summary>
    public async Task<Outcome<Guid>> SetDoneAsync(Actor actor, Guid id, bool done, IReadOnlySet<Guid> leadOf, CancellationToken ct)
    {
        var task = await db.PlannerTasks.SingleOrDefaultAsync(t => t.Id == id && t.TenantId == actor.TenantId, ct);
        if (task is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        if (!leadOf.Contains(task.DepartmentId) && !await db.PlannedPeople.AnyAsync(p => p.Id == task.PlannedPersonId && p.UserId == actor.UserId, ct))
            return Outcome<Guid>.Fail(FieldPlannerErrors.TaskNotFound);
        (task.Done, task.DoneAt) = (done, done ? clock.GetUtcNow() : null);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }
}
