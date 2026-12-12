using System.Text.RegularExpressions;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>A project of the register as Field Planner lists it.</summary>
/// <param name="ShortCode">What the bars of the schedule show: the customer's initials and the last two digits of the project number.</param>
/// <param name="InUse">The rest of the app uses the project; its data is edited there.</param>
/// <param name="NumberFits">The project number has the form the WBS elements need (<see cref="ProjectCodes"/>).</param>
public sealed record PlannerProject(Guid Id, string Code, string Name, string? Customer, string? Site, string? CustomerInitials,
    string ShortCode, ProjectStatus Status, bool InUse, IReadOnlyList<ProjectMilestone> Milestones, bool NumberFits);

/// <summary>The project register with what the form for a new project offers.</summary>
/// <param name="StandardMilestones">The milestones the installation offers (Admin &gt; Standards).</param>
public sealed record PlannerProjectList(IReadOnlyList<PlannerProject> Items, IReadOnlyList<string> StandardMilestones, bool CanEnter);

/// <summary>A project entered or changed in Field Planner. Milestones are optional; their dates are stored at the project.</summary>
public sealed record PlannerProjectInput(string Code, string Name, string? Customer, string? Site, string? CustomerInitials,
    IReadOnlyList<ProjectMilestone?>? Milestones = null);

/// <summary>The codes of a project as the staff planning writes them (docs/field-planner.md, "Codes taken over from Persoplan").</summary>
public static partial class ProjectCodes
{
    /// <summary>
    /// A project number of the form <c>&lt;type&gt;&lt;division&gt;-&lt;SAP number&gt;</c>, e.g. <c>01-2966117</c>: a digit
    /// (customer project) or a letter (internal), the digit of the division, a hyphen and the SAP
    /// number. Other numbers are allowed; their WBS codes would not match SAP, so the list says so.
    /// </summary>
    public static bool Fits(string code) => NumberForm().IsMatch(Number(code));

    /// <summary>
    /// The letters of the company in front of the number ("BR" of <c>BR01-2966117</c>): the project
    /// number is written as two parts and shown as one (Franz, 2026-12-02). Empty when the number
    /// has no such part.
    /// </summary>
    public static string Prefix(string code)
    {
        var hyphen = code.IndexOf('-');
        return hyphen is 4 or 5 && char.IsAsciiDigit(code[hyphen - 1]) && code[..(hyphen - 2)].All(char.IsAsciiLetter) ? code[..(hyphen - 2)] : "";
    }

    /// <summary>The project number without the letters of the company.</summary>
    public static string Number(string code) => code[Prefix(code).Length..];

    /// <summary>
    /// The customer's initials and the last two digits of the project number ("VW17"). Without
    /// initials the first two letters of the customer stand for them (Franz, 2026-12-02); with
    /// neither, the project number.
    /// </summary>
    public static string Short(string code, string? customerInitials, string? customer = null)
    {
        var initials = string.IsNullOrWhiteSpace(customerInitials)
            ? new string([.. (customer ?? "").Where(char.IsLetter).Take(2)]).ToUpperInvariant()
            : customerInitials.Trim();
        if (initials.Length == 0) return code;
        var digits = new string([.. Number(code).Where(char.IsAsciiDigit)]);
        return initials + (digits.Length >= 2 ? digits[^2..] : digits);
    }

    /// <summary>How many colours the schedule tells projects apart with.</summary>
    public const int ColourCount = 8;

    /// <summary>
    /// The colour of every project of the register (Franz, 2026-12-02: different projects, different
    /// colours): its place in the order the projects were entered, so that a project keeps its
    /// colour whatever else is shown.
    /// </summary>
    public static Dictionary<Guid, int> Colours(IEnumerable<Project> register) =>
        register.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).Select((p, i) => (p.Id, Colour: i % ColourCount)).ToDictionary(x => x.Id, x => x.Colour);

    [GeneratedRegex(@"^[0-9A-Z][0-9]-[0-9]{5,10}$")]
    private static partial Regex NumberForm();
}

/// <summary>
/// The project register in Field Planner: every project of the installation, and entering a
/// project that the rest of the app does not use yet. The project table belongs to the Projects
/// module; everything goes through its service.
/// </summary>
public sealed class PlannerProjectService(PlannerDbContext db, ProjectService projects, ProjectStandardsService standards)
{
    public static PlannerProject View(Project p) => new(p.Id, p.Code, p.Name, p.Customer, p.Site, p.CustomerInitials,
        ProjectCodes.Short(p.Code, p.CustomerInitials, p.Customer), p.Status, p.InUse, p.Milestones ?? [], ProjectCodes.Fits(p.Code));

    public async Task<PlannerProjectList> ListAsync(Actor actor, bool canEnter, CancellationToken ct) =>
        new([.. (await projects.RegisterAsync(actor.TenantId, notInUseOnly: false, ct)).Select(View)], await standards.MilestonesAsync(actor.TenantId, ct), canEnter);

    /// <summary>Enters a project into the register only: the rest of the app does not show it until it is taken over there.</summary>
    public async Task<Outcome<PlannerProject>> EnterAsync(Actor actor, PlannerProjectInput input, CancellationToken ct)
    {
        var added = await projects.AddAsync(actor, Fields(input), ct, inUse: false);
        if (!added.Succeeded) return Outcome<PlannerProject>.Fail(added.Error!);
        if (input.Milestones is { Count: > 0 })
        {
            var milestones = projects.PutMilestones(actor, added.Value!, input.Milestones, await standards.MilestonesAsync(actor.TenantId, ct));
            if (!milestones.Succeeded) return Outcome<PlannerProject>.Fail(milestones.Error!);
        }
        await db.SaveChangesAsync(ct);
        return Outcome<PlannerProject>.Ok(View(added.Value!));
    }

    /// <summary>Changes a project that only stands in the register. Once the rest of the app uses it, its data is edited there.</summary>
    public async Task<Outcome<PlannerProject>> ChangeAsync(Actor actor, Guid projectId, PlannerProjectInput input, CancellationToken ct)
    {
        var project = await projects.FindInRegisterAsync(actor.TenantId, projectId, ct);
        if (project is null) return Outcome<PlannerProject>.Fail(FieldPlannerErrors.ProjectNotFound);
        if (project.InUse) return Outcome<PlannerProject>.Fail(FieldPlannerErrors.ProjectInUse);
        if (input.Milestones is not null)
        {
            var milestones = projects.PutMilestones(actor, project, input.Milestones, await standards.MilestonesAsync(actor.TenantId, ct));
            if (!milestones.Succeeded) return Outcome<PlannerProject>.Fail(milestones.Error!);
        }
        var changed = await projects.UpdateAsync(actor, project, Fields(input), ct);
        return changed.Succeeded ? Outcome<PlannerProject>.Ok(View(project)) : Outcome<PlannerProject>.Fail(changed.Error!);
    }

    // Empty instead of null: a field left empty in the form is removed, not kept.
    private static ProjectInput Fields(PlannerProjectInput input) =>
        new(input.Code, input.Name, input.Customer, input.Site, null, input.CustomerInitials ?? "");
}
