using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.OpTasks;

/// <summary>Error codes of the OpTasks data as Team Planner reports them.</summary>
public static class AccountErrors
{
    public const string Deactivated = "account_deactivated";
    public const string NoAccount = "no_optasks_account";
}

public static class ProjectErrors
{
    public const string ProjectNotFound = "project_not_found";
    public const string CodeRequired = "project_code_required";
    public const string CodeExists = "project_code_exists";
    public const string NameRequired = "name_required";
    public const string TooLong = "text_too_long";
    public const string Conflict = "edit_conflict";
    public const string InUse = "project_in_use";

    /// <summary>The HTTP answer of an error of the project register.</summary>
    public static IResult Result(string code) => ApiResults.Error(code switch
    {
        ProjectNotFound => StatusCodes.Status404NotFound,
        CodeExists or Conflict or InUse => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    }, code);
}

public static class EmailAddress
{
    public static string Normalize(string email) => email.Trim().ToLowerInvariant();
}

public sealed record CompanyItem(Guid Id, string Name, string Kind);

public sealed record DepartmentPerson(Guid Id, string DisplayName);

/// <summary>A department of OpTasks in tree order.</summary>
public sealed record DepartmentView(Guid Id, string Name, IReadOnlyList<DepartmentPerson> Heads, Guid? ParentId, string Path, int Depth, string Code);

/// <summary>The departments of OpTasks, read only. They are kept in OpTasks (Admin &gt; Users), never here.</summary>
public sealed class DepartmentService(PlannerDbContext db)
{
    public async Task<List<DepartmentView>> ListAsync(Guid tenantId, CancellationToken ct)
    {
        var tree = DepartmentTree.Of(await db.Departments.AsNoTracking().Where(d => d.TenantId == tenantId).ToListAsync(ct));
        var departments = tree.Ordered;
        var ids = departments.Select(d => d.Id).ToList();
        var heads = (await db.DepartmentHeads.AsNoTracking().Where(h => ids.Contains(h.DepartmentId))
                .Join(db.Users, h => h.UserId, u => u.Id, (h, u) => new { h.DepartmentId, u.Id, u.DisplayName }).ToListAsync(ct))
            .ToLookup(h => h.DepartmentId, h => new DepartmentPerson(h.Id, h.DisplayName));
        return departments.Select(d => new DepartmentView(d.Id, d.Name, heads[d.Id].OrderBy(h => h.DisplayName).ToList(),
            d.ParentId, tree.Path(d.Id) ?? d.Name, tree.Depth(d.Id), d.Code)).ToList();
    }

    /// <summary>The heads of these departments, one pair per department and head.</summary>
    public async Task<List<(Guid DepartmentId, Guid UserId)>> HeadsOfAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken ct) =>
        (await db.DepartmentHeads.AsNoTracking().Where(h => departmentIds.Contains(h.DepartmentId)).Select(h => new { h.DepartmentId, h.UserId }).ToListAsync(ct))
            .Select(h => (h.DepartmentId, h.UserId)).ToList();

    /// <summary>The departments a person is a head of.</summary>
    public async Task<List<Guid>> HeadedByAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
        await db.DepartmentHeads.AsNoTracking().Where(h => h.UserId == userId)
            .Join(db.Departments.Where(d => d.TenantId == tenantId), h => h.DepartmentId, d => d.Id, (h, d) => d.Id).ToListAsync(ct);
}

/// <summary>An OpTasks account as Team Planner names people: who they are and which company they belong to.</summary>
public sealed record DirectoryPerson(Guid Id, string DisplayName, string Email, Guid CompanyId, string CompanyName, CompanyKind CompanyKind,
    UserStatus Status, Guid? DepartmentId)
{
    /// <summary>The person belongs to the tenant's own company.</summary>
    public bool IsInternal => CompanyKind == CompanyKind.Internal;
}

/// <summary>The OpTasks accounts and companies, read only.</summary>
public sealed class PeopleDirectory(PlannerDbContext db)
{
    /// <summary>The accounts with these ids, deactivated ones too (their names stay in what was planned).</summary>
    public Task<List<DirectoryPerson>> ByIdsAsync(Guid tenantId, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? Task.FromResult(new List<DirectoryPerson>()) : People(db.Users.Where(u => u.TenantId == tenantId && ids.Contains(u.Id))).ToListAsync(ct);

    /// <summary>Accounts that are not deactivated and whose name, email or company contains <paramref name="text"/>, by name.</summary>
    public Task<List<DirectoryPerson>> SearchAsync(Guid tenantId, string? text, int take, CancellationToken ct)
    {
        var users = db.Users.Where(u => u.TenantId == tenantId && u.Status != UserStatus.Deactivated);
        var q = text?.Trim();
        if (!string.IsNullOrEmpty(q))
            users = users.Where(u => u.DisplayName.Contains(q) || u.Email.Contains(q) || db.Companies.Any(c => c.Id == u.CompanyId && c.Name.Contains(q)));
        return People(users.OrderBy(u => u.DisplayName).Take(take)).ToListAsync(ct);
    }

    /// <summary>The account with this email, whatever its status; null without one.</summary>
    public Task<DirectoryPerson?> ByEmailAsync(Guid tenantId, string? email, CancellationToken ct)
    {
        var normalized = EmailAddress.Normalize(email ?? "");
        return normalized.Length == 0
            ? Task.FromResult<DirectoryPerson?>(null)
            : People(db.Users.Where(u => u.TenantId == tenantId && u.NormalizedEmail == normalized)).FirstOrDefaultAsync(ct);
    }

    /// <summary>The companies people can belong to, by name.</summary>
    public Task<List<CompanyItem>> CompaniesAsync(Guid tenantId, CancellationToken ct) =>
        db.Companies.AsNoTracking().Where(c => c.TenantId == tenantId).OrderBy(c => c.Name).Select(c => new CompanyItem(c.Id, c.Name, c.Kind.ToString())).ToListAsync(ct);

    private IQueryable<DirectoryPerson> People(IQueryable<User> users) =>
        users.AsNoTracking().Join(db.Companies, u => u.CompanyId, c => c.Id,
            (u, c) => new DirectoryPerson(u.Id, u.DisplayName, u.Email, c.Id, c.Name, c.Kind, u.Status, u.DepartmentId));
}

public sealed record ProjectInput(string Code, string Name, string? Customer, string? Site, string? Number = null,
    string? CustomerInitials = null);

/// <summary>
/// The project register of OpTasks. Team Planner reads every project; it adds and changes only
/// projects that stand in the register alone (entered by a department head for the planning) and
/// sets their milestones. Everything else of a project is kept in OpTasks.
/// </summary>
public sealed class ProjectService(PlannerDbContext db, TimeProvider clock, IAuditLog audit)
{
    /// <summary>A project of the register, used in OpTasks or not.</summary>
    public Task<Project?> FindInRegisterAsync(Guid tenantId, Guid projectId, CancellationToken ct) =>
        db.Projects.SingleOrDefaultAsync(p => p.Id == projectId && p.TenantId == tenantId, ct);

    /// <summary>The whole register by code; with <paramref name="notInUseOnly"/> only the projects OpTasks does not use yet.</summary>
    public async Task<List<Project>> RegisterAsync(Guid tenantId, bool notInUseOnly, CancellationToken ct) =>
        await db.Projects.AsNoTracking().Where(p => p.TenantId == tenantId && (!notInUseOnly || !p.InUse)).OrderBy(p => p.Code).ToListAsync(ct);

    /// <summary>Adds a project to the register, without saving.</summary>
    public async Task<Outcome<Project>> AddAsync(Actor actor, ProjectInput input, CancellationToken ct, bool inUse = false)
    {
        var (fields, error) = Validate(input);
        if (error is not null) return Outcome<Project>.Fail(error);
        if (await db.Projects.AnyAsync(p => p.TenantId == actor.TenantId && p.Code == fields.Code, ct))
            return Outcome<Project>.Fail(ProjectErrors.CodeExists);
        var project = new Project
        {
            TenantId = actor.TenantId,
            Code = fields.Code,
            Name = fields.Name,
            Customer = fields.Customer,
            Site = fields.Site,
            Number = fields.Number,
            CustomerInitials = Blank(fields.CustomerInitials),
            InUse = inUse,
            Status = ProjectStatus.Active,
            CreatedAt = clock.GetUtcNow(),
            CreatedByUserId = actor.UserId,
        };
        db.Projects.Add(project);
        audit.Record(AuditActions.RegisterProjectChanged, actor.TenantId, actor.UserId, "project", project.Id.ToString(),
            new { project.Code, project.Name, added = true });
        return Outcome<Project>.Ok(project);
    }

    /// <summary>Changes a project that only stands in the register and saves.</summary>
    public async Task<Outcome<Project>> UpdateAsync(Actor actor, Project project, ProjectInput input, CancellationToken ct)
    {
        if (project.InUse) return Outcome<Project>.Fail(ProjectErrors.InUse);
        var (fields, error) = Validate(input);
        if (error is not null) return Outcome<Project>.Fail(error);
        if (fields.Code != project.Code &&
            await db.Projects.AnyAsync(p => p.TenantId == project.TenantId && p.Code == fields.Code && p.Id != project.Id, ct))
            return Outcome<Project>.Fail(ProjectErrors.CodeExists);
        project.Code = fields.Code;
        project.Name = fields.Name;
        project.Customer = fields.Customer;
        project.Site = fields.Site;
        project.Number = fields.Number;
        if (fields.CustomerInitials is not null) project.CustomerInitials = Blank(fields.CustomerInitials);
        audit.Record(AuditActions.RegisterProjectChanged, actor.TenantId, actor.UserId, "project", project.Id.ToString(),
            new { project.Code, project.Name, project.Customer, project.Site, project.Number, project.CustomerInitials });
        try
        {
            await db.SaveChangesAsync(ct);
            return Outcome<Project>.Ok(project);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Project>.Fail(ProjectErrors.Conflict);
        }
    }

    /// <summary>Sets the milestones of a project, without saving.</summary>
    public Outcome<Project> PutMilestones(Actor actor, Project project, IEnumerable<ProjectMilestone?> milestones, IEnumerable<string> offered)
    {
        var list = Milestones.Of(milestones, offered);
        if (list is null) return Outcome<Project>.Fail(ProjectErrors.TooLong);
        project.Milestones = list;
        audit.Record(AuditActions.RegisterProjectChanged, actor.TenantId, actor.UserId, "project", project.Id.ToString(),
            new { milestones = list.Select(m => new { m.Name, date = m.Date?.ToString("yyyy-MM-dd") }) });
        return Outcome<Project>.Ok(project);
    }

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static (ProjectInput Fields, string? Error) Validate(ProjectInput input)
    {
        var code = input.Code?.Trim().ToUpperInvariant() ?? "";
        var name = input.Name?.Trim() ?? "";
        var customer = string.IsNullOrWhiteSpace(input.Customer) ? null : input.Customer.Trim();
        var site = string.IsNullOrWhiteSpace(input.Site) ? null : input.Site.Trim();
        var number = string.IsNullOrWhiteSpace(input.Number) ? null : input.Number.Trim();
        var fields = new ProjectInput(code, name, customer, site, number, input.CustomerInitials?.Trim().ToUpperInvariant());
        if (code.Length == 0) return (fields, ProjectErrors.CodeRequired);
        if (name.Length == 0) return (fields, ProjectErrors.NameRequired);
        if (code.Length > 20 || name.Length > 200 || customer?.Length > 200 || site?.Length > 200 || number?.Length > 50
            || fields.CustomerInitials?.Length > 10) return (fields, ProjectErrors.TooLong);
        return (fields, null);
    }
}

/// <summary>The milestones OpTasks offers and how a list of them is stored.</summary>
public static class Milestones
{
    public static readonly IReadOnlyList<string> Defaults = ["SOC", "SOI", "SOPP", "SOP", "FAC"];
    public const int MaxLength = 40;
    public const int MaxCount = 30;

    private static string? Clean(string? name) => name?.Trim() is { Length: > 0 } n ? n : null;

    /// <summary>
    /// The milestones as they are stored, in the order given, a name in the spelling of
    /// <paramref name="offered"/> if it is one of them. Null when a name is too long or there are too many.
    /// </summary>
    public static List<ProjectMilestone>? Of(IEnumerable<ProjectMilestone?> milestones, IEnumerable<string> offered)
    {
        var known = offered.ToList();
        var list = milestones.OfType<ProjectMilestone>()
            .Select(m => (Name: Clean(m.Name), m.Date)).Where(m => m.Name is not null)
            .Select(m => new ProjectMilestone(known.FirstOrDefault(k => string.Equals(k, m.Name, StringComparison.OrdinalIgnoreCase)) ?? m.Name!, m.Date))
            .DistinctBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return list.Count > MaxCount || list.Any(m => m.Name.Length > MaxLength) ? null : list;
    }
}

public static class TradeCategories
{
    /// <summary>The category a trade most likely has, by its name (the same rule as in OpTasks).</summary>
    public static string Guess(string name)
    {
        var n = name.Trim();
        if (n.StartsWith("CV", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Conveyor", StringComparison.OrdinalIgnoreCase)) return "Conveyor";
        if (n.StartsWith("Application", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Robot", StringComparison.OrdinalIgnoreCase)) return "Robot";
        if (n.StartsWith("DXQ", StringComparison.OrdinalIgnoreCase)) return "DXQ";
        return "Process";
    }
}

/// <summary>A standard trade of OpTasks with its category.</summary>
public sealed record StandardTrade(string Name, string? Category);

/// <summary>The standards of OpTasks that Team Planner uses: the trades (the plants) and the milestones. Read only.</summary>
public sealed class ProjectStandardsService(PlannerDbContext db)
{
    /// <summary>The trades OpTasks starts with while nobody kept its own list (the same list as OpTasks).</summary>
    public static readonly IReadOnlyList<StandardTrade> DefaultTradeItems =
    [
        new("General", "Utilities"),
        new("Utilities distribution", "Utilities"),
        new("CA Generation", "Utilities"),
        new("Fire protection", "Utilities"),
        new("HW Generation", "Utilities"),
        new("CW Generation", "Utilities"),
        new("Emergency power", "Utilities"),
        new("ECO Q Power", "Utilities"),
        new("DXQ", "DXQ"),
        new("Power Generation", "Utilities"),
        new("Power Distribution", "Utilities"),
        new("Skid cleaning", "Process"),
        new("Shop ventilation", "Utilities"),
        new("ASU", "Utilities"),
        new("KPR", "Process"),
        new("RTO", "Utilities"),
        new("Work Zone", "Process"),
        new("Waste water", "Utilities"),
        new("RO water", "Utilities"),
        new("DI water", "Utilities"),
        new("Paint supply", "Robot"),
        new("CV CCxx External", "Conveyor"),
        new("CV CCxx RoDip M / RoDip E", "Conveyor"),
        new("PT process", "Process"),
        new("EC process", "Process"),
        new("EC Rectifier", "Process"),
        new("CV CCxx EC Oven", "Conveyor"),
        new("Oven EC", "Process"),
        new("CV CCxx UBS", "Conveyor"),
        new("Application Sealer", "Robot"),
        new("CV CCxx Sealer Oven", "Conveyor"),
        new("Oven Sealing", "Process"),
        new("CV CCxx External conveyor", "Conveyor"),
        new("CV CCxx Booth/Oven", "Conveyor"),
        new("Booth BC", "Process"),
        new("Application Paint", "Robot"),
        new("Oven Intermediate", "Process"),
        new("Booth CC", "Process"),
        new("CV CCxx TC Oven", "Conveyor"),
        new("Oven TC", "Process"),
        new("CV CCxx Wax", "Conveyor"),
        new("CV CCxx Wax Oven", "Conveyor"),
        new("Oven Wax", "Process"),
        new("CV Pilot", "Conveyor"),
        new("CV CCxx High bay Storage", "Conveyor"),
    ];

    public async Task<IReadOnlyList<string>> MilestonesAsync(Guid tenantId, CancellationToken ct) =>
        await db.ProjectStandards.AsNoTracking().Where(s => s.TenantId == tenantId).Select(s => s.Milestones).SingleOrDefaultAsync(ct)
            ?? [.. Milestones.Defaults];

    public async Task<IReadOnlyList<StandardTrade>> TradesAsync(Guid tenantId, CancellationToken ct)
    {
        var row = await db.ProjectStandards.AsNoTracking().SingleOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (row is null) return DefaultTradeItems;
        var items = (row.TradeItems is null ? [] : JsonSerializer.Deserialize<List<StandardTrade>>(row.TradeItems, Json) ?? [])
            .DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t.Name, t => t, StringComparer.OrdinalIgnoreCase);
        return [.. row.Trades.Select(n => new StandardTrade(n, items.GetValueOrDefault(n)?.Category ?? TradeCategories.Guess(n)))];
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
}
