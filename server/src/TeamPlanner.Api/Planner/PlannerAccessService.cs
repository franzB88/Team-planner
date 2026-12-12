using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>A department as Field Planner lists it for the master admin.</summary>
/// <param name="Path">Names from the top down ("Site Management › Commissioning").</param>
/// <param name="Active">The department uses Field Planner.</param>
public sealed record PlannerDepartmentView(Guid Id, string Name, string? Path, int Depth, IReadOnlyList<string> Heads, bool Active);

/// <summary>What the signed-in person is in Field Planner; the web client shows the entry and the pages from it.</summary>
/// <param name="Enabled">The installation has Field Planner.</param>
/// <param name="Open">The person may open it.</param>
/// <param name="Activate">The person switches it on for departments (master admins).</param>
/// <param name="LeadOf">Departments the person plans.</param>
/// <param name="MemberOf">Departments whose team the person is in.</param>
/// <param name="Utilisation">The person reads the utilisation plans.</param>
/// <param name="Projects">The person reads the project register.</param>
/// <param name="EnterProjects">The person enters projects into the register.</param>
/// <param name="AdminOf">Departments whose "Admin" page a lead gave the person, a team member; not the ones they lead.</param>
public sealed record PlannerAccess(bool Enabled, bool Open, bool Activate, IReadOnlyList<PlannerDepartmentRef> LeadOf,
    IReadOnlyList<PlannerDepartmentRef> MemberOf, bool Utilisation, bool Projects = false, bool EnterProjects = false, IReadOnlyList<PlannerDepartmentRef>? AdminOf = null)
{
    /// <summary>Never null in the answer: the web app reads its length, and a null turned it into a white page (2026-12-04).</summary>
    public IReadOnlyList<PlannerDepartmentRef> AdminOf { get; init; } = AdminOf ?? [];
}

public sealed record PlannerDepartmentRef(Guid Id, string Name);

/// <summary>
/// Who is what in Field Planner, and which departments use it. Reads departments and their heads
/// through the Identity module's service, never its tables (docs/decisions/0010-field-planner-module.md).
/// </summary>
public sealed class PlannerAccessService(PlannerDbContext db, DepartmentService departments, IOptions<FieldPlannerOptions> options,
    IPermissionService permissions, IAuditLog audit, TimeProvider clock)
{
    public bool Enabled => options.Value.Enabled;

    /// <summary>What the person is in Field Planner; <see cref="PlannerRoles.Off"/> when the installation has none.</summary>
    public async Task<PlannerRoles> RolesAsync(Actor actor, CancellationToken ct)
    {
        if (!Enabled) return PlannerRoles.Off;
        var active = await db.PlannerDepartments.AsNoTracking().Where(d => d.TenantId == actor.TenantId && d.Active)
            .Select(d => d.DepartmentId).ToListAsync(ct);
        if (active.Count == 0) return new PlannerRoles(true, new HashSet<Guid>(), new HashSet<Guid>());
        var headed = await departments.HeadedByAsync(actor.TenantId, actor.UserId, ct);
        var member = await db.TeamMembers.AsNoTracking().Where(m => m.TenantId == actor.TenantId && active.Contains(m.DepartmentId))
            .Join(db.PlannedPeople.Where(p => p.UserId == actor.UserId), m => m.PlannedPersonId, p => p.Id, (m, p) => new { m.DepartmentId, m.Admin }).ToListAsync(ct);
        return new PlannerRoles(true, headed.Intersect(active).ToHashSet(), member.Select(m => m.DepartmentId).ToHashSet(),
            member.Where(m => m.Admin).Select(m => m.DepartmentId).ToHashSet());
    }

    public async Task<PlannerAccess> AccessAsync(Actor actor, CancellationToken ct)
    {
        var roles = await RolesAsync(actor, ct);
        if (!permissions.CanOpenFieldPlanner(actor, roles)) return new PlannerAccess(roles.Enabled, false, false, [], [], false);
        var names = roles.LeadOf.Count + roles.MemberOf.Count == 0
            ? []
            : (await departments.ListAsync(actor.TenantId, ct)).ToDictionary(d => d.Id, d => d.Name);
        List<PlannerDepartmentRef> Refs(IEnumerable<Guid> ids) =>
            [.. ids.Where(names.ContainsKey).Select(id => new PlannerDepartmentRef(id, names[id])).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)];
        return new PlannerAccess(true, true, permissions.CanActivateFieldPlanner(actor, roles), Refs(roles.LeadOf), Refs(roles.MemberOf),
            permissions.CanReadUtilisation(actor, roles), permissions.CanReadProjectRegister(actor, roles), permissions.CanEnterRegisterProjects(actor, roles),
            Refs(roles.AdminOf.Where(id => !roles.LeadOf.Contains(id) && permissions.CanKeepDepartmentLists(actor, roles, id))));
    }

    /// <summary>Every department of the tenant in tree order, with whether it uses Field Planner.</summary>
    public async Task<List<PlannerDepartmentView>> DepartmentsAsync(Guid tenantId, CancellationToken ct)
    {
        var active = (await db.PlannerDepartments.AsNoTracking().Where(d => d.TenantId == tenantId && d.Active).Select(d => d.DepartmentId).ToListAsync(ct))
            .ToHashSet();
        return (await departments.ListAsync(tenantId, ct))
            .Select(d => new PlannerDepartmentView(d.Id, d.Name, d.Path, d.Depth, [.. d.Heads.Select(h => h.DisplayName)], active.Contains(d.Id))).ToList();
    }

    /// <summary>Switches Field Planner on or off for a department. Nothing of its plan is deleted when it is switched off.</summary>
    public async Task<Outcome<Guid>> SetActiveAsync(Actor actor, Guid departmentId, bool active, CancellationToken ct)
    {
        var department = (await departments.ListAsync(actor.TenantId, ct)).FirstOrDefault(d => d.Id == departmentId);
        if (department is null) return Outcome<Guid>.Fail(FieldPlannerErrors.DepartmentNotFound);
        var row = await db.PlannerDepartments.SingleOrDefaultAsync(d => d.DepartmentId == departmentId && d.TenantId == actor.TenantId, ct);
        if (row is null)
        {
            if (!active) return Outcome<Guid>.Ok(departmentId);
            row = new PlannerDepartment { DepartmentId = departmentId, TenantId = actor.TenantId };
            db.PlannerDepartments.Add(row);
        }
        else if (row.Active == active) return Outcome<Guid>.Ok(departmentId);
        row.Active = active;
        row.ChangedAt = clock.GetUtcNow();
        row.ChangedByUserId = actor.UserId;
        audit.Record(AuditActions.FieldPlannerDepartmentSwitched, actor.TenantId, actor.UserId, "department", departmentId.ToString(),
            new { department.Name, active });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(departmentId);
    }
}
