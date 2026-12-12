namespace TeamPlanner.Api.Planner;

/// <summary>Settings of Field Planner (configuration section <c>FieldPlanner</c>, docs/field-planner.md).</summary>
public sealed class FieldPlannerOptions
{
    public const string Section = "FieldPlanner";

    /// <summary>
    /// On by default. Off (<c>FieldPlanner__Enabled=false</c>) refuses every call with
    /// <see cref="FieldPlannerErrors.ModuleOff"/> and sends no reminder, without deleting anything.
    /// </summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>Error codes of Field Planner; the web client translates them.</summary>
public static class FieldPlannerErrors
{
    /// <summary>The installation has no Field Planner; the same code as a function switched off in a project.</summary>
    public const string ModuleOff = "module_off";
    public const string DepartmentNotFound = "department_not_found";
    public const string ProjectNotFound = "project_not_found";
    /// <summary>The project is used in the rest of the app; its data is edited there.</summary>
    public const string ProjectInUse = "project_in_use";
    public const string MemberNotFound = "team_member_not_found";
    public const string PersonNotFound = "planned_person_not_found";
    public const string AlreadyInTeam = "already_in_team";
    /// <summary>A person without access with this name and company is in the list already; the lead takes that entry.</summary>
    public const string PersonExists = "planned_person_exists";
    public const string HasAccount = "planned_person_has_account";
    public const string CodeUnknown = "function_code_unknown";
    public const string CodeListInvalid = "code_list_invalid";
    public const string CostCenterNotFound = "cost_center_not_found";
    public const string CostCenterExists = "cost_center_exists";
    public const string SettingsInvalid = "planner_settings_invalid";
    public const string AssignmentNotFound = "assignment_not_found";
    /// <summary>The last day lies before the first, or the two are more than three years apart.</summary>
    public const string DatesInvalid = "assignment_dates_invalid";
    public const string ShareInvalid = "assignment_share_invalid";
    /// <summary>Vacation and training are planned for a person, never as an open position.</summary>
    public const string PersonRequired = "assignment_person_required";
    /// <summary>Work is booked on a project or on a cost center, exactly one of the two.</summary>
    public const string TargetRequired = "assignment_target_required";
    public const string WbsNotFound = "wbs_element_not_found";
    public const string WbsInUse = "wbs_element_in_use";
    public const string WbsInvalid = "wbs_element_invalid";
    public const string CostCenterInUse = "cost_center_in_use";
    /// <summary>The department still plans this person from today on; the assignments are removed or given to somebody else first.</summary>
    public const string MemberPlanned = "team_member_planned";
    /// <summary>The travel data does not fit: a day outside sense, hours below 0 or above 99, a text too long.</summary>
    public const string TravelInvalid = "travel_invalid";
    public const string TaskNotFound = "planner_task_not_found";
    public const string StandardTaskNotFound = "standard_task_not_found";
    /// <summary>A task needs a title, and a standard task lies at most a year before or after its day.</summary>
    public const string TaskInvalid = "planner_task_invalid";
    /// <summary>A task takes pictures (JPEG, PNG, WebP), PDF files and Word, Excel and PowerPoint files.</summary>
    public const string TaskFileNotAllowed = "planner_task_file_not_allowed";
    public const string TaskFilesFull = "planner_task_files_full";
    public const string TaskFileTooLarge = "planner_task_file_too_large";
    public const string NameRequired = "name_required";
    public const string TooLong = "text_too_long";
    public const string ViewInvalid = "personal_view_invalid";
    public const string ProposalNotFound = "milestone_proposal_not_found";
    public const string TrainingNotFound = "training_not_found";
    /// <summary>A training of this name is in the list already.</summary>
    public const string TrainingExists = "training_exists";
    /// <summary>The training is given to people; it is taken from them before it leaves the list.</summary>
    public const string TrainingInUse = "training_in_use";
    /// <summary>The valid-until day lies more than 10 years back or 30 years ahead.</summary>
    public const string TrainingDateInvalid = "training_date_invalid";
}

/// <summary>
/// A department that uses Field Planner. Only a master admin activates it (Franz, 2026-12-02);
/// the heads of an active department are its leads. The row stays when the department is
/// switched off again, so its plan is back when it is switched on. Points to the department of
/// the Identity module by id, without a foreign key across schemas.
/// </summary>
public sealed class PlannerDepartment
{
    public Guid DepartmentId { get; init; }
    public Guid TenantId { get; init; }
    public bool Active { get; set; }

    /// <summary>Days a week the department normally works on site: 5, 6 or 7. The lead keeps it.</summary>
    public int WorkingDaysPerWeek { get; set; } = 5;

    /// <summary>Not used any more (Franz, 2026-12-03: no shares of the week); the column stays, always 1.</summary>
    public decimal DefaultShare { get; set; } = 1m;

    public DateTimeOffset ChangedAt { get; set; }
    public Guid ChangedByUserId { get; set; }
}

/// <summary>
/// Somebody who is planned, once for the whole installation (docs/field-planner.md, "One list of
/// planned people"). Either an account of this app (<see cref="UserId"/>; name, company and email
/// are read from Identity, never copied) or a person without access: name and company only.
/// </summary>
public sealed class PlannedPerson
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }

    /// <summary>The account, by id; null for a person without access.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Name of a person without access; null once an account is linked.</summary>
    public string? Name { get; set; }

    /// <summary>Company of a person without access, as the lead typed it.</summary>
    public string? Company { get; set; }

    /// <summary>A person without access is internal staff or not, as the lead said; for an account the company says it.</summary>
    public bool Internal { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedByUserId { get; init; }
}

/// <summary>
/// A planned person in the team of a department. Being added to a team by a lead is the
/// invitation into Field Planner: only team members and leads see it. One person can be in the
/// teams of several departments.
/// </summary>
public sealed class TeamMember
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid PlannedPersonId { get; init; }

    /// <summary>
    /// Function and field of the person's qualification, e.g. <c>COM:ME</c> (<see cref="FunctionCodes"/>);
    /// empty until the lead sets it. The plant part stands in <see cref="Trades"/>.
    /// </summary>
    public string FunctionCode { get; set; } = "";

    /// <summary>The plants the person knows: names of standard trades, one by one (Franz, 2026-12-02: no groups such as "all ovens").</summary>
    public List<string>? Trades { get; set; }

    public string RoleLabel { get; set; } = "";

    /// <summary>
    /// The lead gave this team member the "Admin" page of the department (Franz, 2026-12-03): its
    /// standard tasks, cost centers and settings. It plans nobody and reads nothing more of the plan.
    /// </summary>
    public bool Admin { get; set; }
    public DateTimeOffset AddedAt { get; init; }
    public Guid AddedByUserId { get; init; }
}

/// <summary>A cost center of a department, for work that is not booked on a project. Empty at the start; the lead keeps the list.</summary>
public sealed class CostCenter
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid DepartmentId { get; init; }
    public required string Number { get; set; }
    public required string Name { get; set; }

    /// <summary>What the bars of the schedule show, e.g. "OFFICE".</summary>
    public string ShortCode { get; set; } = "";
}

/// <summary>An entry of a code list: the code as it is written in a function code or WBS element, and what it means.</summary>
/// <param name="Group">Heading the entry is listed under where a list is long (WBS accounts); optional.</param>
public sealed record CodeEntry(string Code, string Name, string? Group = null);

/// <summary>
/// The code lists of the installation as a master admin keeps them; a list that is null was never
/// changed and is the one of <see cref="FunctionCodes"/>. One row per tenant.
/// </summary>
public sealed class CodeLists
{
    public Guid TenantId { get; init; }
    public List<CodeEntry>? Functions { get; set; }
    public List<CodeEntry>? Fields { get; set; }
    public List<CodeEntry>? WbsAccounts { get; set; }
}

/// <summary>
/// Function codes as the staff planning writes them (docs/field-planner.md, "Codes taken over from
/// Persoplan"): <c>Function:Field:Plants</c>, e.g. <c>COM:ME:Oven EC, Oven TC</c>. Function and
/// field come from two short lists of the installation; the plants are standard trades.
/// </summary>
public static class FunctionCodes
{
    /// <summary>The functions an installation starts with.</summary>
    public static readonly IReadOnlyList<CodeEntry> DefaultFunctions =
    [
        new("COM", "Commissioning"), new("CC", "Commissioning coordination"), new("SM", "Site management"), new("SUP", "Supervision"),
        new("ENG", "Engineering"), new("PM", "Project management"), new("ADM", "Administration"),
    ];

    /// <summary>The fields an installation starts with.</summary>
    public static readonly IReadOnlyList<CodeEntry> DefaultFields =
        [new("ME", "Mechanical"), new("EL", "Electrical"), new("SW", "Software"), new("GE", "General")];

    /// <summary>
    /// The WBS accounts an installation starts with: the budget list of the planning workbook the
    /// department used before (Franz, 2026-12-02), with its groups.
    /// </summary>
    public static readonly IReadOnlyList<CodeEntry> DefaultWbsAccounts =
    [
        // Site management
        new("A1M020", "SM Mechanical", "Site management"), new("A1E020", "SM Electric", "Site management"), new("A1M080", "SM Manufacturing supervision", "Site management"),
        // Commissioning
        new("A1M110", "COM Meca Process", "Commissioning"), new("A1M111", "COM Meca Conveyor", "Commissioning"), new("A1E110", "COM SW Process", "Commissioning"), new("A1E111", "COM SW Conveyor", "Commissioning"), new("A1M150", "COM Ramp up", "Commissioning"), new("A1M220", "Training", "Commissioning"),
        // Project management
        new("A1P010", "SPM Senior project manager", "Project management"), new("A1M010", "TPM Technical project manager", "Project management"), new("A1P030", "TPM Technical project manager (new projects)", "Project management"), new("A1P040", "Project management PM CI", "Project management"),
        // Contract planning
        new("A1P020", "Contract planning personnel", "Contract planning"), new("A1M011", "Installation planning", "Contract planning"),
        // Installation
        new("A1E090", "Installation process / controls feed-in c/v", "Installation"), new("A1E091", "Installation c/v", "Installation"), new("A1M091", "Installation c/v", "Installation"), new("A1M090", "Installation mechanics c/v", "Installation"), new("A1E092", "Installation controls products c/v", "Installation"),
        // Engineering
        new("A1E100", "Installation planning PT ENG", "Engineering"), new("A1E101", "Installation planning CV ENG", "Engineering"), new("A1M050", "Pre-engineering", "Engineering"), new("A1M051", "Engineering / coordination structural design", "Engineering"), new("A1M052", "Detail design", "Engineering"), new("A1E052", "Engineering software", "Engineering"), new("A1E013", "IEE Engineering", "Engineering"), new("A7D580", "Documentation", "Engineering"), new("P1Y1C0", "Simulation / engineering conveyor", "Engineering"),
        // Application
        new("A7G060", "General site manager + travel cost", "Application"), new("A7G061", "Site manager mech. + travel cost", "Application"), new("A7G062", "Site manager elc. + travel cost", "Application"), new("A7J042", "M-Installation MSS", "Application"), new("A7G070", "Start-up until FAC", "Application"), new("A7G531", "Leveling + travel cost", "Application"), new("A7G075", "Prod. assist. after FAC", "Application"), new("A7J041", "Supervision material supply", "Application"), new("A7J178", "E-Installation manpower", "Application"), new("A7J179", "E-Installation material", "Application"), new("A7P767", "Order handling E-Inst", "Application"), new("A7C450", "Teaching on site APS", "Application"), new("A7C456", "Teaching on site ASS", "Application"),
    ];

    /// <summary>The plant suffixes a WBS element can end with; a fixed list of the same workbook.</summary>
    public static readonly IReadOnlyList<CodeEntry> PlantSuffixes =
    [
        new("800", "General"), new("810", "PT/EC"), new("820", "Oven"), new("830", "Booth"), new("840", "Workzone"), new("850", "Building utilities"), new("860", "Conveyor"), new("180", "Steelwork"), new("270", "Piping"), new("280", "Insulation"),
    ];

    public const int MaxEntries = 150;
    public const int MaxTrades = 20;

    /// <summary>"COM:ME" from its two parts; a function without a field is "COM".</summary>
    public static string Join(string function, string? field) => string.IsNullOrEmpty(field) ? function : $"{function}:{field}";

    /// <summary>Function and field of a stored code; both empty for an empty code.</summary>
    public static (string Function, string Field) Split(string? code)
    {
        var parts = (code ?? "").Split(':', 2);
        return (parts[0], parts.Length > 1 ? parts[1] : "");
    }

    /// <summary>The whole code as people read it: <c>COM:ME:Oven EC, Oven TC</c>.</summary>
    public static string Text(string? code, IEnumerable<string>? trades)
    {
        var plants = string.Join(", ", trades ?? []);
        return plants.Length == 0 ? code ?? "" : $"{code}:{plants}";
    }

    /// <summary>
    /// A code list as it is stored: codes trimmed and in capitals, each once, entries without a
    /// code left out. Null when a code or a name is too long or the list has too many entries.
    /// </summary>
    public static List<CodeEntry>? Clean(IEnumerable<CodeEntry?>? entries, int maxCode = 10)
    {
        var list = new List<CodeEntry>();
        foreach (var entry in entries ?? [])
        {
            var code = (entry?.Code ?? "").Trim().ToUpperInvariant();
            var name = (entry?.Name ?? "").Trim();
            var group = string.IsNullOrWhiteSpace(entry?.Group) ? null : entry.Group.Trim();
            if (code.Length == 0 || list.Any(e => e.Code == code)) continue;
            if (code.Length > maxCode || name.Length > 100 || group?.Length > 60 || code.Contains(':') || code.Contains(',')) return null;
            list.Add(new CodeEntry(code, name, group));
        }
        return list.Count > MaxEntries ? null : list;
    }
}

/// <summary>
/// What a bar of the schedule is: work in a project or on a cost center, one of the two absences
/// (Franz, 2026-12-02: no sick leave), or days in the office (Franz, 2026-12-03), which the lead
/// plans or the person enters for themselves.
/// </summary>
public enum AssignmentKind
{
    Work,
    Vacation,
    Training,
    Office,
}

/// <summary>
/// A WBS element of a project: project number, account and plant suffix, e.g.
/// <c>01-2966117-A1M110-820</c>. The lead adds the ones the department books on.
/// </summary>
public sealed class WbsElement
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid ProjectId { get; init; }
    public required string Account { get; init; }
    public string PlantSuffix { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedByUserId { get; init; }

    public string Code(string projectCode) => PlantSuffix.Length == 0 ? $"{projectCode}-{Account}" : $"{projectCode}-{Account}-{PlantSuffix}";
}

/// <summary>
/// A position of the plan of a department (docs/field-planner.md): a function for a time in a
/// project or on a cost center. With a person it is an assignment; without one it is an open
/// position that counts as demand at once (Franz, 2026-12-02). Vacation and training are rows of
/// their own kind, always with a person and without project. Whole days only.
/// </summary>
public sealed class Assignment
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }

    /// <summary>The department whose plan the row belongs to; only its leads change it.</summary>
    public Guid DepartmentId { get; init; }

    /// <summary>Who is planned; null on a position nobody is on yet.</summary>
    public Guid? PlannedPersonId { get; set; }
    public AssignmentKind Kind { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? WbsElementId { get; set; }
    public Guid? CostCenterId { get; set; }

    /// <summary>Function and field of the role the position is for (<see cref="FunctionCodes"/>).</summary>
    public string FunctionCode { get; set; } = "";
    public List<string>? Trades { get; set; }
    public DateOnly FirstDay { get; set; }
    public DateOnly LastDay { get; set; }

    /// <summary>
    /// Not used any more (Franz, 2026-12-03: no shares of the week): every position counts as a
    /// whole one. The column stays; rows written before may hold less than 1, nothing reads it.
    /// </summary>
    public decimal Share { get; set; } = 1m;

    /// <summary>Days a week that are worked: 5 (Monday to Friday), 6 (to Saturday) or 7.</summary>
    public int DaysPerWeek { get; set; } = 5;
    public string Note { get; set; } = "";

    /// <summary>
    /// The standard tasks a lead chose for this position from 2026-12-03 to 2026-12-07, when a
    /// position had its own list (Franz, 2026-12-07: gone). A position with such a choice still
    /// gets these; nothing sets them any more. Null: the position gets what the department gives
    /// in the project.
    /// </summary>
    public List<Guid>? StandardTaskIds { get; set; }

    /// <summary>
    /// The job type the position had from 2026-12-03 to 2026-12-07 (a <see cref="TaskSet"/>).
    /// Job types are gone (Franz, 2026-12-07); the column only keeps what was stored then.
    /// </summary>
    public Guid? JobTypeId { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedByUserId { get; init; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid ChangedByUserId { get; set; }
}

/// <summary>How somebody travels to the site and back (Franz, 2026-12-02).</summary>
public enum TravelMeans
{
    Car,
    Flight,
    PublicTransport,
}

/// <summary>
/// The travel data of an assignment as it was until 2026-12-03, one per assignment. No longer
/// read or written: the rows were copied to <see cref="Stay"/>; the table stays so that an
/// update never removes data.
/// </summary>
public sealed class Travel
{
    public Guid AssignmentId { get; init; }
    public Guid TenantId { get; init; }
    public string AccommodationName { get; set; } = "";
    public string AccommodationPlace { get; set; } = "";
    public DateOnly? ArrivalDay { get; set; }
    public TravelMeans? ArrivalMeans { get; set; }
    public DateOnly? DepartureDay { get; set; }
    public TravelMeans? DepartureMeans { get; set; }
    public decimal? HoursOut { get; set; }
    public decimal? HoursBack { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid ChangedByUserId { get; set; }

    /// <summary>Nothing the lead needs is missing: where the person stays, and when and how they arrive and leave.</summary>
    public bool Complete => AccommodationName.Length > 0 && AccommodationPlace.Length > 0 && ArrivalDay is not null && ArrivalMeans is not null
        && DepartureDay is not null && DepartureMeans is not null;
}

/// <summary>
/// One stay on site within an assignment: an arrival, a departure and where the person stays in
/// between (docs/field-planner.md, "Travel data"). An assignment has as many as the person
/// travels there and back (Franz, 2026-12-03); the schedule draws the assignment split into its
/// stays, the assignment itself stays one. Replaces <see cref="Travel"/>, which held one per assignment.
/// </summary>
public sealed class Stay
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TenantId { get; init; }
    public Guid AssignmentId { get; init; }
    public string AccommodationName { get; set; } = "";
    public string AccommodationPlace { get; set; } = "";
    public DateOnly? ArrivalDay { get; set; }
    public TravelMeans? ArrivalMeans { get; set; }
    public DateOnly? DepartureDay { get; set; }
    public TravelMeans? DepartureMeans { get; set; }
    public decimal? HoursOut { get; set; }
    public decimal? HoursBack { get; set; }
    /// <summary>The place in the list where the days do not tell it.</summary>
    public int Position { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid ChangedByUserId { get; set; }

    /// <summary>Nothing the lead needs is missing: where the person stays, and when and how they arrive and leave.</summary>
    public bool Complete => AccommodationName.Length > 0 && AccommodationPlace.Length > 0 && ArrivalDay is not null && ArrivalMeans is not null
        && DepartureDay is not null && DepartureMeans is not null;
}

/// <summary>
/// A team member moved or shortened the own assignment: who, when, the days before and after.
/// No approval and no notice; the bar is highlighted for the lead until the lead has opened it.
/// </summary>
public sealed class ChangeRecord
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid AssignmentId { get; init; }
    public Guid UserId { get; init; }
    public DateTimeOffset At { get; init; }
    public DateOnly FirstDayBefore { get; init; }
    public DateOnly LastDayBefore { get; init; }
    public DateOnly FirstDayAfter { get; init; }
    public DateOnly LastDayAfter { get; init; }
    public bool SeenByLead { get; set; }
}

/// <summary>
/// The address under which a person subscribes to the own assignments as a calendar. Only the
/// hash of the secret token is stored; a new address replaces the old one.
/// </summary>
public sealed class CalendarFeed
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid PlannedPersonId { get; init; }
    public required byte[] TokenHash { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>The day of an assignment a standard task is counted from.</summary>
public enum TaskAnchor
{
    FirstDay,
    LastDay,
}

/// <summary>
/// A task a department gives its people again and again when they are planned into a project,
/// e.g. "Book the flight" 14 days before the first day (docs/field-planner.md, "Planning tasks").
/// Planning tasks are Field Planner's own; the tasks of the rest of the app do not know them.
/// </summary>
public sealed class StandardTask
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid DepartmentId { get; init; }
    public required string Title { get; set; }
    public string Phase { get; set; } = "";
    public TaskAnchor Anchor { get; set; }

    /// <summary>Days from the anchor to the due day; negative is before.</summary>
    public int OffsetDays { get; set; }

    /// <summary>Belongs to every project unless the lead chose otherwise for the project.</summary>
    public bool Preselected { get; set; } = true;

    /// <summary>
    /// Given once for the whole project instead of to every person planned into it (Franz,
    /// 2026-12-03): the first person of the department planned there gets it, and it can be
    /// handed over.
    /// </summary>
    public bool ForProject { get; set; }
    public int Position { get; set; }

    public DateOnly Due(Assignment a) => (Anchor == TaskAnchor.FirstDay ? a.FirstDay : a.LastDay).AddDays(OffsetDays);
}

/// <summary>A named group of standard tasks, shown as "job type" from 2026-12-03 to 2026-12-07.</summary>
/// <remarks>Job types are gone (Franz, 2026-12-07): nothing reads or writes task sets any more; the table only keeps what was stored then.</remarks>
public sealed class TaskSet
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid DepartmentId { get; init; }
    public required string Name { get; set; }
    public List<Guid>? StandardTaskIds { get; set; }
}

/// <summary>The standard tasks a department chose for one project; without a row the pre-selected ones apply.</summary>
public sealed class ProjectTaskSelection
{
    public Guid ProjectId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid TenantId { get; init; }
    public List<Guid>? StandardTaskIds { get; set; }
}

/// <summary>
/// A planning task of a person: created from the standard tasks when the lead plans the person
/// into a project, or written by the lead. The person ticks it; that is all there is to it.
/// </summary>
public sealed class PlannerTask
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid PlannedPersonId { get; set; }

    /// <summary>The assignment it was created for; its due day follows the assignment while it is open.</summary>
    public Guid? AssignmentId { get; init; }
    public Guid? StandardTaskId { get; init; }
    public Guid? ProjectId { get; init; }
    public required string Title { get; set; }
    public string Phase { get; set; } = "";
    public DateOnly? DueDay { get; set; }
    public bool Done { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedByUserId { get; init; }

    /// <summary>What the lead writes to the task.</summary>
    public string Note { get; set; } = "";

    /// <summary>
    /// A task of the whole project, not of one person's stay there: it has no assignment it
    /// follows, and the lead or whoever has it hands it over to somebody else of the team.
    /// </summary>
    public bool ForProject { get; set; }
}

/// <summary>
/// A document or a picture attached to a planning task (Franz, 2026-12-03), by the person whose
/// task it is or by a lead. The file itself lies in the Files module (container <c>media</c>).
/// </summary>
public sealed class PlannerTaskFile
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid TaskId { get; init; }
    public Guid FileId { get; init; }
    public Guid UploadedByUserId { get; init; }
    public DateTimeOffset UploadedAt { get; init; }
}

/// <summary>One week of the utilisation plan of a department, in days.</summary>
/// <param name="Week">The Monday of the week.</param>
/// <param name="Internal">Planned days of the internal people, vacation and training included.</param>
/// <param name="External">Planned days of the externals.</param>
/// <param name="Open">Days of positions nobody is on yet.</param>
/// <param name="Percent">The demand (all three) against the internal head count times five days; null without internal people.</param>
public sealed record UtilisationWeek(DateOnly Week, decimal Internal, decimal External, decimal Open, decimal? Percent);

/// <summary>What happened to a person's assignment.</summary>
public enum UpdateKind
{
    Planned = 0,
    Changed = 1,
    Removed = 2,
}

/// <summary>
/// A notice for a planned person: a lead planned them, changed or removed their assignment
/// (Franz, 2026-12-02: shown at the top of Field Planner, marked until read, no email). It keeps
/// what the person needs to read it after the assignment is gone, so it does not point to the row.
/// </summary>
public sealed class PlanUpdate
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Counted up by the database: the order in which the notices were written, also within one moment.</summary>
    public long Number { get; private set; }
    public Guid TenantId { get; init; }
    public Guid PlannedPersonId { get; set; }
    public Guid DepartmentId { get; init; }
    public Guid AssignmentId { get; init; }
    public UpdateKind What { get; init; }
    public AssignmentKind Kind { get; init; }

    /// <summary>The short code of the project or of the cost center; empty for vacation and training.</summary>
    public string Label { get; init; } = "";
    public DateOnly FirstDay { get; init; }
    public DateOnly LastDay { get; init; }

    /// <summary>The days before the change, when the days changed.</summary>
    public DateOnly? FirstDayBefore { get; init; }
    public DateOnly? LastDayBefore { get; init; }
    public DateTimeOffset At { get; init; }
    public Guid ByUserId { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>
/// How a person arranged Field Planner for themselves: the tiles of the start page and how the
/// schedule opens (Franz, 2026-12-02). One row per user; it never changes what somebody may see.
/// </summary>
public sealed class PersonalView
{
    public Guid UserId { get; init; }
    public Guid TenantId { get; init; }

    /// <summary><see cref="PersonalViewData"/> as JSON.</summary>
    public string Data { get; set; } = "{}";
    public DateTimeOffset ChangedAt { get; set; }
}

/// <summary>The settings of a person. Everything left out is the standard.</summary>
/// <param name="Tiles">The tiles of the start page in the person's order.</param>
/// <param name="Hidden">The tiles the person does not want to see.</param>
/// <param name="View">How the schedule opens: <c>me</c>, <c>team</c>, <c>myProjects</c> or <c>byProject</c>.</param>
/// <param name="Zoom"><c>week</c>, <c>month</c> or <c>quarter</c>.</param>
/// <param name="Department">The department opened last.</param>
/// <param name="Filter">The project or cost center the schedule is narrowed to.</param>
/// <param name="Lines">Per department the planned people in the order the lead put their lines.</param>
/// <param name="Widths">How wide the person made a tile of the start page: 1, 2 columns or 3 for the whole width.</param>
public sealed record PersonalViewData(IReadOnlyList<string>? Tiles = null, IReadOnlyList<string>? Hidden = null, string? View = null, string? Zoom = null,
    Guid? Department = null, Guid? Filter = null, IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>? Lines = null,
    IReadOnlyDictionary<string, int>? Widths = null)
{
    public static readonly string[] TileKeys = ["plan", "schedule", "updates", "urgent", "tasks", "travel", "utilisation", "changed", "calendar", "numbers", "moves", "milestones", "free", "ending", "clear", "myNumbers", "next", "weeks", "trips", "together", "myMilestones", "year", "trainings"];
    public static readonly string[] Views = ["me", "team", "myProjects", "byProject"];
    public static readonly string[] Zooms = ["week", "month", "quarter"];

    /// <summary>Whether the settings are of a size and kind the server keeps.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid =>
        (Tiles ?? []).Concat(Hidden ?? []).All(TileKeys.Contains) && (Tiles?.Count ?? 0) <= TileKeys.Length && (Hidden?.Count ?? 0) <= TileKeys.Length
        && (View is null || Views.Contains(View)) && (Zoom is null || Zooms.Contains(Zoom))
        && (Widths is null || Widths.All(w => TileKeys.Contains(w.Key) && w.Value is >= 1 and <= 3))
        && (Lines is null || (Lines.Count <= 50 && Lines.Values.All(l => l.Count <= 500)));
}

/// <summary>
/// The milestone dates of a project as a department last planned with them. Not a list of
/// milestones (they live at the project): only the memory that lets Field Planner notice that a
/// date moved since, and offer to move the positions with it.
/// </summary>
public sealed class MilestoneBasis
{
    public Guid ProjectId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid TenantId { get; init; }
    public List<ProjectMilestone>? Milestones { get; set; }
}

/// <summary>Where a position goes when a milestone moves.</summary>
public sealed record ShiftedPosition(Guid AssignmentId, Guid? PersonId, string? Person, string Code, DateOnly FirstDay, DateOnly LastDay, DateOnly NewFirstDay, DateOnly NewLastDay);

/// <summary>A milestone of a project moved since the department planned with it: the positions that would move with it.</summary>
public sealed record MilestoneProposal(Guid ProjectId, string Project, string Milestone, DateOnly From, DateOnly To, int Days, IReadOnlyList<ShiftedPosition> Positions);

/// <summary>The arithmetic of the plan: working days, overbooking and utilisation. Pure, so the rules are tested without a database.</summary>
public static class Planning
{
    /// <summary>The longest a position may run.</summary>
    public const int MaxDays = 3 * 366;

    /// <summary>The Monday of the week <paramref name="day"/> lies in.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Whether the weekday is worked with so many days a week: 5 is Monday to Friday, 6 adds Saturday, 7 every day.</summary>
    public static bool Works(DateOnly day, int daysPerWeek) => ((int)day.DayOfWeek + 6) % 7 < Math.Clamp(daysPerWeek, 1, 7);

    /// <summary>The working days of a position between <paramref name="from"/> and <paramref name="to"/> (both included).</summary>
    public static int WorkDays(DateOnly first, DateOnly last, int daysPerWeek, DateOnly from, DateOnly to)
    {
        var (start, end) = (first > from ? first : from, last < to ? last : to);
        var days = 0;
        for (var day = start; day <= end; day = day.AddDays(1))
            if (Works(day, daysPerWeek)) days++;
        return days;
    }

    /// <summary>
    /// The rows of one person that lie on a day where the shares add up to more than 1
    /// (docs/field-planner.md, "Overbooking"); vacation and training count like work. Days in the
    /// office do not: they say where somebody is while nothing else is planned.
    /// </summary>
    public static HashSet<Guid> Overbooked(IReadOnlyCollection<Assignment> ofOnePerson)
    {
        var result = new HashSet<Guid>();
        ofOnePerson = [.. ofOnePerson.Where(a => a.Kind != AssignmentKind.Office)];
        // The sum only changes where a row starts or the day after one ends.
        foreach (var day in ofOnePerson.SelectMany(a => new[] { a.FirstDay, a.LastDay.AddDays(1) }).Distinct())
        {
            var active = ofOnePerson.Where(a => a.FirstDay <= day && day <= a.LastDay).ToList();
            if (active.Count > 1) result.UnionWith(active.Select(a => a.Id));
        }
        return result;
    }

    /// <summary>
    /// The utilisation plan of a department (Franz, 2026-12-02): per week the planned days of all
    /// its positions by their share, with or without a person, against the internal head count
    /// times five. Six days for everybody is 120 %; open positions make it go above 100 %.
    /// </summary>
    /// <param name="isInternal">Whether a planned person counts as internal.</param>
    public static List<UtilisationWeek> Utilisation(IReadOnlyCollection<Assignment> ofDepartment, Func<Guid, bool> isInternal, int internalHeads, DateOnly from, int weeks)
    {
        var list = new List<UtilisationWeek>(weeks);
        var monday = WeekStart(from);
        for (var w = 0; w < weeks; w++, monday = monday.AddDays(7))
        {
            var sunday = monday.AddDays(6);
            decimal own = 0, external = 0, open = 0;
            foreach (var a in ofDepartment)
            {
                // Days in the office are no demand.
                if (a.LastDay < monday || a.FirstDay > sunday || a.Kind == AssignmentKind.Office) continue;
                var days = WorkDays(a.FirstDay, a.LastDay, a.DaysPerWeek, monday, sunday);
                if (a.PlannedPersonId is not { } person) open += days;
                else if (isInternal(person)) own += days;
                else external += days;
            }
            list.Add(new UtilisationWeek(monday, own, external, open,
                internalHeads == 0 ? null : decimal.Round((own + external + open) / (internalHeads * 5m) * 100m, 1)));
        }
        return list;
    }

    /// <summary>
    /// Where a position goes when a milestone moves from <paramref name="from"/> by <paramref name="days"/>
    /// (docs/field-planner.md): a position that starts on or after the old date moves as a whole, one
    /// that runs across it ends later or earlier (never before its first day), one that ended before stays.
    /// </summary>
    public static (DateOnly First, DateOnly Last)? Shifted(DateOnly first, DateOnly last, DateOnly from, int days)
    {
        if (days == 0 || last < from) return null;
        if (first >= from) return (first.AddDays(days), last.AddDays(days));
        var end = last.AddDays(days);
        return (first, end < first ? first : end);
    }
}
