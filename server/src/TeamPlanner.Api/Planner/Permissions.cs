namespace TeamPlanner.Api.Planner;

/// <summary>
/// What a person is in Team Planner (docs/team-planner.md), put together by its module from
/// the departments the person heads and the teams they were added to.
/// </summary>
/// <param name="Enabled">The installation has Team Planner (<c>FieldPlanner__Enabled</c>, on by default).</param>
/// <param name="LeadOf">Departments that use Team Planner and that the person is a head of.</param>
/// <param name="MemberOf">Departments that use Team Planner and whose team the person was added to.</param>
/// <param name="AdminOf">Departments whose lead gave the person, a team member, the "Admin" page (Franz, 2026-12-03).</param>
public sealed record PlannerRoles(bool Enabled, IReadOnlySet<Guid> LeadOf, IReadOnlySet<Guid> MemberOf, IReadOnlySet<Guid>? AdminOf = null)
{
    public IReadOnlySet<Guid> AdminOf { get; init; } = AdminOf ?? new HashSet<Guid>();

    public static readonly PlannerRoles Off = new(false, new HashSet<Guid>(), new HashSet<Guid>());
}

/// <summary>
/// Who may do what in Team Planner. Computed on the server, never by the client; the rules are the
/// ones Team Planner had as a module of OpTasks (docs/team-planner.md, "Who sees Team Planner").
/// </summary>
public interface IPermissionService
{
    /// <summary>
    /// Open Team Planner (docs/team-planner.md): the installation has it, and the person is a
    /// master admin, a lead of a department that uses it or was added to a team by such a lead
    /// (Franz, 2026-12-02: only invited people see it).
    /// </summary>
    bool CanOpenFieldPlanner(Actor actor, PlannerRoles roles);

    /// <summary>Switch Team Planner on or off for a department: master admins only (Franz, 2026-12-02).</summary>
    bool CanActivateFieldPlanner(Actor actor, PlannerRoles roles);

    /// <summary>Search the list of planned people and the accounts to add somebody to a team: the leads; master admins to tidy the list.</summary>
    bool CanSearchPlannedPeople(Actor actor, PlannerRoles roles);

    /// <summary>Keep the code lists of Team Planner and merge entries of the list of planned people: master admins.</summary>
    bool CanKeepPlannerLists(Actor actor, PlannerRoles roles);

    /// <summary>Plan the people of a department, keep its team and its lists: the heads of a department that uses Team Planner.</summary>
    bool CanPlanDepartment(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Keep what the "Admin" page of Team Planner holds for a department (standard tasks, task sets,
    /// cost centers, settings): its heads, and the team members a head gave the page to (Franz,
    /// 2026-12-03). It plans nobody and changes nobody's team.
    /// </summary>
    bool CanKeepDepartmentLists(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Read the whole plan of a department: its leads, its internal team members and master admins
    /// (Franz, 2026-12-02). An external in the team reads only what is their own.
    /// </summary>
    bool CanReadDepartmentPlan(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Read what is planned for oneself in a department: everybody in its team, externals included
    /// (they see only their own assignments, as everywhere).
    /// </summary>
    bool CanReadOwnPlan(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Read accommodation and travel data in the plan of a department: its leads and the members
    /// of its team (Franz, 2026-12-02), not people of other departments and not the master admin.
    /// An external in the team gets only the own rows, so only the own travel.
    /// </summary>
    bool CanReadTravel(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Read the project register in Team Planner, every project of the installation: leads and
    /// master admins. Team members see only the projects they are planned in.
    /// </summary>
    bool CanReadProjectRegister(Actor actor, PlannerRoles roles);

    /// <summary>
    /// Enter a project into the register from Team Planner and change it while the rest of the app
    /// does not use it yet: the leads (Franz, 2026-12-02: department heads may create projects in
    /// the register).
    /// </summary>
    bool CanEnterRegisterProjects(Actor actor, PlannerRoles roles);

    /// <summary>
    /// Read the utilisation plan of any department that uses Team Planner: every lead and master
    /// admins, never team members (Franz, 2026-12-02).
    /// </summary>
    bool CanReadUtilisation(Actor actor, PlannerRoles roles);

    /// <summary>
    /// Give and take the mandatory trainings of the people of a department's team and enter their
    /// validity for them: its leads (Franz, 2026-12-07). Master admins read them.
    /// </summary>
    bool CanAssignTrainings(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>Read the mandatory trainings of a department's team: its leads and master admins.</summary>
    bool CanReadTeamTrainings(Actor actor, PlannerRoles roles, Guid departmentId);

    /// <summary>
    /// Change measuring instruments, book them for somebody and send them to calibration
    /// (docs/team-planner.md, "Measuring instruments"): master admins, the leads of departments
    /// that use Team Planner and the team members a lead gave the department's Admin page to.
    /// Everybody who opens Team Planner sees all instruments and takes and returns them.
    /// </summary>
    bool CanManageInstruments(Actor actor, PlannerRoles roles);

    /// <summary>Import the list of instruments from the SharePoint export: master admins.</summary>
    bool CanImportInstruments(Actor actor, PlannerRoles roles);
}

/// <inheritdoc />
public sealed class PermissionService : IPermissionService
{
    /// <inheritdoc />
    public bool CanOpenFieldPlanner(Actor actor, PlannerRoles roles) =>
        roles.Enabled && (actor.IsMasterAdmin || roles.LeadOf.Count > 0 || roles.MemberOf.Count > 0);

    /// <inheritdoc />
    public bool CanActivateFieldPlanner(Actor actor, PlannerRoles roles) => roles.Enabled && actor.IsMasterAdmin;

    /// <inheritdoc />
    public bool CanSearchPlannedPeople(Actor actor, PlannerRoles roles) =>
        CanOpenFieldPlanner(actor, roles) && (actor.IsMasterAdmin || roles.LeadOf.Count > 0);

    /// <inheritdoc />
    public bool CanKeepPlannerLists(Actor actor, PlannerRoles roles) => CanActivateFieldPlanner(actor, roles);

    /// <inheritdoc />
    public bool CanPlanDepartment(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles) && roles.LeadOf.Contains(departmentId);

    /// <inheritdoc />
    public bool CanKeepDepartmentLists(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles) && (roles.LeadOf.Contains(departmentId) || (roles.AdminOf.Contains(departmentId) && roles.MemberOf.Contains(departmentId)));

    /// <inheritdoc />
    public bool CanReadDepartmentPlan(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles)
        && (actor.IsMasterAdmin || roles.LeadOf.Contains(departmentId) || (actor.IsInternal && roles.MemberOf.Contains(departmentId)));

    /// <inheritdoc />
    public bool CanReadOwnPlan(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles) && roles.MemberOf.Contains(departmentId);

    /// <inheritdoc />
    public bool CanReadTravel(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles) && (roles.LeadOf.Contains(departmentId) || roles.MemberOf.Contains(departmentId));

    /// <inheritdoc />
    public bool CanReadProjectRegister(Actor actor, PlannerRoles roles) =>
        CanOpenFieldPlanner(actor, roles) && (actor.IsMasterAdmin || roles.LeadOf.Count > 0);

    /// <inheritdoc />
    public bool CanEnterRegisterProjects(Actor actor, PlannerRoles roles) => CanOpenFieldPlanner(actor, roles) && roles.LeadOf.Count > 0;

    /// <inheritdoc />
    public bool CanReadUtilisation(Actor actor, PlannerRoles roles) =>
        CanOpenFieldPlanner(actor, roles) && (actor.IsMasterAdmin || roles.LeadOf.Count > 0);

    /// <inheritdoc />
    public bool CanAssignTrainings(Actor actor, PlannerRoles roles, Guid departmentId) => CanPlanDepartment(actor, roles, departmentId);

    /// <inheritdoc />
    public bool CanReadTeamTrainings(Actor actor, PlannerRoles roles, Guid departmentId) =>
        CanOpenFieldPlanner(actor, roles) && (actor.IsMasterAdmin || roles.LeadOf.Contains(departmentId));

    /// <inheritdoc />
    public bool CanManageInstruments(Actor actor, PlannerRoles roles) =>
        CanOpenFieldPlanner(actor, roles) && (actor.IsMasterAdmin || roles.LeadOf.Count > 0 || roles.AdminOf.Count > 0);

    /// <inheritdoc />
    public bool CanImportInstruments(Actor actor, PlannerRoles roles) => CanKeepPlannerLists(actor, roles);
}
