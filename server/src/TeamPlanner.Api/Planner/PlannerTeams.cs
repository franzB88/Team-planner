using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>Whether a planned person can sign in: an active account, an invitation not accepted yet, or no account at all.</summary>
public enum PersonAccess
{
    None,
    Invited,
    Account,
}

/// <summary>A member of the team of a department as its lead sees them.</summary>
/// <param name="Internal">Counts as a head of the department in the utilisation plan; externals are listed apart.</param>
/// <param name="Code">The whole function code as people read it, e.g. <c>COM:ME:Oven EC, Oven TC</c>.</param>
public sealed record TeamMemberView(Guid Id, Guid PersonId, Guid? UserId, string Name, string? Company, string? Email, bool Internal, PersonAccess Access,
    string Function, string Field, IReadOnlyList<string> Trades, string Code, string RoleLabel, bool Admin = false);

public sealed record CostCenterView(Guid Id, string Number, string Name, string ShortCode);

public sealed record PlannerSettings(int WorkingDaysPerWeek, decimal DefaultShare = 1m);

/// <summary>The team of a department with its cost centers and settings.</summary>
/// <param name="CanEdit">The person keeps the cost centers and settings of this department (a lead, or a team member with the "Admin" page); otherwise read only.</param>
/// <param name="CanEditTeam">The person plans this department (a lead): adds, changes and removes team members.</param>
public sealed record TeamResponse(Guid DepartmentId, string DepartmentName, IReadOnlyList<TeamMemberView> Members, IReadOnlyList<CostCenterView> CostCenters,
    PlannerSettings Settings, bool CanEdit, bool CanEditTeam = false);

/// <summary>Somebody a lead can add to the team: an entry of the list of planned people, or an account that is not planned yet.</summary>
/// <param name="PersonId">The entry of the list of planned people; null for an account that is not planned yet.</param>
/// <param name="Teams">Names of the departments whose teams the person is in already.</param>
public sealed record PersonCandidate(Guid? PersonId, Guid? UserId, string Name, string? Company, bool Internal, PersonAccess Access, IReadOnlyList<string> Teams);

/// <summary>
/// Adds somebody to the team: an entry of the list (<paramref name="PersonId"/>), an account
/// (<paramref name="UserId"/>), or a new person without access (<paramref name="Name"/>,
/// <paramref name="Company"/>, <paramref name="Internal"/>). Also changes a member (function code,
/// role label; name and company of a person without access).
/// </summary>
public sealed record TeamMemberInput(Guid? PersonId = null, Guid? UserId = null, string? Name = null, string? Company = null, bool Internal = false,
    string? Function = null, string? Field = null, IReadOnlyList<string>? Trades = null, string? RoleLabel = null, bool? Admin = null);

/// <summary>Links an entry of the team to the OpTasks account with this email (accounts are made in OpTasks).</summary>
public sealed record PlannerInvitationInput(string Email);

public sealed record CostCenterInput(string Number, string Name, string? ShortCode = null);

/// <summary>The code lists of the installation and the trades a function code can name.</summary>
public sealed record PlannerCodes(IReadOnlyList<CodeEntry> Functions, IReadOnlyList<CodeEntry> Fields, IReadOnlyList<CodeEntry> WbsAccounts,
    IReadOnlyList<PlannerTrade> Trades, bool CanEdit, IReadOnlyList<CodeEntry> PlantSuffixes);

/// <summary>A standard trade as Field Planner offers it as a plant.</summary>
public sealed record PlannerTrade(string Name, string Category);

public sealed record PlannerCodesInput(IReadOnlyList<CodeEntry?>? Functions, IReadOnlyList<CodeEntry?>? Fields, IReadOnlyList<CodeEntry?>? WbsAccounts);

/// <summary>
/// The teams of the departments, the one list of planned people, cost centers, settings and the
/// code lists (docs/field-planner.md, "Who sees Field Planner" and build step 3). Accounts,
/// companies and departments are read through the Identity services; who may do what is decided
/// by the caller through <see cref="IPermissionService"/>.
/// </summary>
public sealed class PlannerTeamService(PlannerDbContext db, PeopleDirectory directory, DepartmentService departments,
    ProjectStandardsService standards, IAuditLog audit, TimeProvider clock)
{
    private const int MaxCandidates = 30;

    // ---- code lists

    public async Task<PlannerCodes> CodesAsync(Guid tenantId, bool canEdit, CancellationToken ct)
    {
        var row = await db.PlannerCodeLists.AsNoTracking().SingleOrDefaultAsync(c => c.TenantId == tenantId, ct);
        var trades = (await standards.TradesAsync(tenantId, ct)).Select(t => new PlannerTrade(t.Name, t.Category ?? TradeCategories.Guess(t.Name))).ToList();
        return new PlannerCodes(row?.Functions ?? [.. FunctionCodes.DefaultFunctions], row?.Fields ?? [.. FunctionCodes.DefaultFields],
            row?.WbsAccounts ?? [.. FunctionCodes.DefaultWbsAccounts], trades, canEdit, FunctionCodes.PlantSuffixes);
    }

    /// <summary>Replaces the three code lists. Codes in use elsewhere stay where they are written; nothing is rewritten.</summary>
    public async Task<Outcome<bool>> SetCodesAsync(Actor actor, PlannerCodesInput input, CancellationToken ct)
    {
        var functions = FunctionCodes.Clean(input.Functions);
        var fields = FunctionCodes.Clean(input.Fields);
        var accounts = FunctionCodes.Clean(input.WbsAccounts, maxCode: 20);
        if (functions is null || fields is null || accounts is null || functions.Count == 0) return Outcome<bool>.Fail(FieldPlannerErrors.CodeListInvalid);
        var row = await db.PlannerCodeLists.SingleOrDefaultAsync(c => c.TenantId == actor.TenantId, ct);
        if (row is null) db.PlannerCodeLists.Add(row = new CodeLists { TenantId = actor.TenantId });
        (row.Functions, row.Fields, row.WbsAccounts) = (functions, fields, accounts);
        audit.Record(AuditActions.FieldPlannerCodesChanged, actor.TenantId, actor.UserId, "fieldplanner", "codes",
            new { functions = functions.Count, fields = fields.Count, wbsAccounts = accounts.Count });
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    // ---- team

    /// <param name="canEdit">Keeps the cost centers and settings.</param>
    /// <param name="plans">A lead: changes the team.</param>
    /// <param name="withMembers">False for a team member who only has the "Admin" page: the lists, not the people.</param>
    public async Task<TeamResponse?> TeamAsync(Guid tenantId, Guid departmentId, bool canEdit, bool plans, bool withMembers, CancellationToken ct)
    {
        var department = (await departments.ListAsync(tenantId, ct)).FirstOrDefault(d => d.Id == departmentId);
        var row = await db.PlannerDepartments.AsNoTracking().SingleOrDefaultAsync(d => d.DepartmentId == departmentId && d.TenantId == tenantId && d.Active, ct);
        if (department is null || row is null) return null;
        var members = withMembers ? await db.TeamMembers.AsNoTracking().Where(m => m.DepartmentId == departmentId && m.TenantId == tenantId).ToListAsync(ct) : [];
        var people = await PeopleAsync(tenantId, members.Select(m => m.PlannedPersonId).ToList(), ct);
        var views = members.Where(m => people.ContainsKey(m.PlannedPersonId)).Select(m => View(m, people[m.PlannedPersonId]))
            // The internal people first, then the externals, each by name (Franz, 2026-12-02: listed apart).
            .OrderByDescending(v => v.Internal).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var centers = await db.CostCenters.AsNoTracking().Where(c => c.DepartmentId == departmentId && c.TenantId == tenantId).OrderBy(c => c.Number)
            .Select(c => new CostCenterView(c.Id, c.Number, c.Name, c.ShortCode)).ToListAsync(ct);
        return new TeamResponse(departmentId, department.Name, views, centers, new PlannerSettings(row.WorkingDaysPerWeek, row.DefaultShare), canEdit, plans);
    }

    /// <summary>
    /// Whom a lead can add: the entries of the list of planned people and the accounts not planned
    /// yet whose name or company contains <paramref name="text"/>. Accounts of suppliers are left
    /// out: suppliers are not planned here.
    /// </summary>
    public async Task<List<PersonCandidate>> CandidatesAsync(Guid tenantId, string? text, CancellationToken ct)
    {
        var q = (text ?? "").Trim();
        var found = (await directory.SearchAsync(tenantId, q, MaxCandidates * 2, ct)).Where(p => p.CompanyKind != CompanyKind.Supplier).ToList();
        var foundIds = found.Select(p => p.Id).ToList();
        var planned = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == tenantId
            && ((p.UserId != null && foundIds.Contains(p.UserId.Value)) || (p.UserId == null && (q == "" || p.Name!.Contains(q) || p.Company!.Contains(q))))).ToListAsync(ct);
        var personIds = planned.Select(p => p.Id).ToList();
        var names = (await departments.ListAsync(tenantId, ct)).ToDictionary(d => d.Id, d => d.Name);
        var teams = (await db.TeamMembers.AsNoTracking().Where(m => personIds.Contains(m.PlannedPersonId)).Select(m => new { m.PlannedPersonId, m.DepartmentId }).ToListAsync(ct))
            .ToLookup(m => m.PlannedPersonId, m => names.GetValueOrDefault(m.DepartmentId) ?? "");
        var byUser = planned.Where(p => p.UserId is not null).ToDictionary(p => p.UserId!.Value);
        var list = found.Select(a => new PersonCandidate(byUser.GetValueOrDefault(a.Id)?.Id, a.Id, a.DisplayName, a.CompanyName, a.IsInternal, AccessOf(a),
                byUser.TryGetValue(a.Id, out var p) ? [.. teams[p.Id].Where(n => n.Length > 0).Order()] : []))
            .Concat(planned.Where(p => p.UserId is null).Select(p => new PersonCandidate(p.Id, null, p.Name ?? "", p.Company, p.Internal, PersonAccess.None,
                [.. teams[p.Id].Where(n => n.Length > 0).Order()])));
        return [.. list.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Take(MaxCandidates)];
    }

    public async Task<Outcome<TeamMemberView>> AddAsync(Actor actor, Guid departmentId, TeamMemberInput input, CancellationToken ct)
    {
        var code = await CodeAsync(actor.TenantId, input, ct);
        if (code.Error is not null) return Outcome<TeamMemberView>.Fail(code.Error);
        var role = (input.RoleLabel ?? "").Trim();
        if (role.Length > 100) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.TooLong);

        PlannedPerson? person;
        if (input.PersonId is { } personId)
        {
            person = await db.PlannedPeople.SingleOrDefaultAsync(p => p.Id == personId && p.TenantId == actor.TenantId, ct);
            if (person is null) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.PersonNotFound);
        }
        else if (input.UserId is { } userId)
        {
            var account = (await directory.ByIdsAsync(actor.TenantId, [userId], ct)).FirstOrDefault();
            if (account is null || account.Status == UserStatus.Deactivated || account.CompanyKind == CompanyKind.Supplier)
                return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.PersonNotFound);
            person = await db.PlannedPeople.SingleOrDefaultAsync(p => p.UserId == userId && p.TenantId == actor.TenantId, ct);
            if (person is null) db.PlannedPeople.Add(person = NewPerson(actor, userId, null, null, false));
        }
        else
        {
            var name = (input.Name ?? "").Trim();
            var company = (input.Company ?? "").Trim();
            if (name.Length == 0) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.NameRequired);
            if (name.Length > 200 || company.Length > 200) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.TooLong);
            if (await db.PlannedPeople.AnyAsync(p => p.TenantId == actor.TenantId && p.UserId == null && p.Name == name && (p.Company ?? "") == company, ct))
                return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.PersonExists);
            db.PlannedPeople.Add(person = NewPerson(actor, null, name, company.Length == 0 ? null : company, input.Internal));
        }
        if (await db.TeamMembers.AnyAsync(m => m.DepartmentId == departmentId && m.PlannedPersonId == person.Id, ct))
            return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.AlreadyInTeam);

        var member = new TeamMember
        {
            TenantId = actor.TenantId,
            DepartmentId = departmentId,
            PlannedPersonId = person.Id,
            FunctionCode = code.Code,
            Trades = code.Trades,
            RoleLabel = role,
            AddedAt = clock.GetUtcNow(),
            AddedByUserId = actor.UserId,
        };
        db.TeamMembers.Add(member);
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "department", departmentId.ToString(),
            new { added = person.Id, person.UserId, withoutAccess = person.UserId is null });
        await db.SaveChangesAsync(ct);
        return Outcome<TeamMemberView>.Ok(View(member, (await PeopleAsync(actor.TenantId, [person.Id], ct))[person.Id]));
    }

    public async Task<Outcome<TeamMemberView>> ChangeAsync(Actor actor, Guid departmentId, Guid memberId, TeamMemberInput input, CancellationToken ct)
    {
        var member = await db.TeamMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.DepartmentId == departmentId && m.TenantId == actor.TenantId, ct);
        if (member is null) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.MemberNotFound);
        var code = await CodeAsync(actor.TenantId, input, ct);
        if (code.Error is not null) return Outcome<TeamMemberView>.Fail(code.Error);
        var role = (input.RoleLabel ?? "").Trim();
        if (role.Length > 100) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.TooLong);
        var person = await db.PlannedPeople.SingleAsync(p => p.Id == member.PlannedPersonId, ct);
        // Name and company of an account are kept where the account is kept; only a person without access is named here.
        if (person.UserId is null && input.Name is not null)
        {
            var name = input.Name.Trim();
            var company = (input.Company ?? "").Trim();
            if (name.Length == 0) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.NameRequired);
            if (name.Length > 200 || company.Length > 200) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.TooLong);
            if (await db.PlannedPeople.AnyAsync(p => p.TenantId == actor.TenantId && p.UserId == null && p.Id != person.Id && p.Name == name && (p.Company ?? "") == company, ct))
                return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.PersonExists);
            (person.Name, person.Company, person.Internal) = (name, company.Length == 0 ? null : company, input.Internal);
        }
        (member.FunctionCode, member.Trades, member.RoleLabel) = (code.Code, code.Trades, role);
        // The "Admin" page is only for somebody who can sign in; left out, it stays as it is.
        var admin = person.UserId is not null && (input.Admin ?? member.Admin);
        var adminChanged = admin != member.Admin;
        member.Admin = admin;
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "department", departmentId.ToString(),
            adminChanged ? new { changed = person.Id, admin = (bool?)admin } : new { changed = person.Id, admin = (bool?)null });
        await db.SaveChangesAsync(ct);
        return Outcome<TeamMemberView>.Ok(View(member, (await PeopleAsync(actor.TenantId, [person.Id], ct))[person.Id]));
    }

    /// <summary>Takes a person out of the team; they no longer see this department in Field Planner. The entry in the list of planned people stays.</summary>
    public async Task<Outcome<Guid>> RemoveAsync(Actor actor, Guid departmentId, Guid memberId, CancellationToken ct)
    {
        var member = await db.TeamMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.DepartmentId == departmentId && m.TenantId == actor.TenantId, ct);
        if (member is null) return Outcome<Guid>.Fail(FieldPlannerErrors.MemberNotFound);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (await db.Assignments.AnyAsync(a => a.DepartmentId == departmentId && a.PlannedPersonId == member.PlannedPersonId && a.LastDay >= today, ct))
            return Outcome<Guid>.Fail(FieldPlannerErrors.MemberPlanned);
        db.TeamMembers.Remove(member);
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "department", departmentId.ToString(), new { removed = member.PlannedPersonId });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(memberId);
    }

    /// <summary>
    /// Gives a person without access their OpTasks account: the account with this email is linked to
    /// the entry, which keeps its teams and everything planned; when that account is a planned person
    /// of its own, the two entries become one. Without an OpTasks account the answer is
    /// <see cref="AccountErrors.NoAccount"/>: accounts are made in OpTasks, never here.
    /// </summary>
    public async Task<Outcome<TeamMemberView>> InviteAsync(Actor actor, Guid departmentId, Guid memberId, PlannerInvitationInput input,
        CancellationToken ct)
    {
        var member = await db.TeamMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.DepartmentId == departmentId && m.TenantId == actor.TenantId, ct);
        if (member is null) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.MemberNotFound);
        var person = await db.PlannedPeople.SingleAsync(p => p.Id == member.PlannedPersonId, ct);
        if (person.UserId is not null) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.HasAccount);

        var account = await directory.ByEmailAsync(actor.TenantId, input.Email, ct);
        if (account is { Status: UserStatus.Deactivated }) return Outcome<TeamMemberView>.Fail(AccountErrors.Deactivated);
        if (account is { CompanyKind: CompanyKind.Supplier }) return Outcome<TeamMemberView>.Fail(FieldPlannerErrors.PersonNotFound);
        // Accounts are kept in OpTasks: the person gets access here once OpTasks has an account with
        // this email (an OpTasks admin invites them there); then they sign in with Entra ID.
        if (account is null) return Outcome<TeamMemberView>.Fail(AccountErrors.NoAccount);
        var userId = account.Id;

        var existing = await db.PlannedPeople.SingleOrDefaultAsync(p => p.UserId == userId && p.TenantId == actor.TenantId, ct);
        Guid personId;
        if (existing is not null)
        {
            await MergeIntoAsync(person, existing, ct);
            personId = existing.Id;
        }
        else
        {
            (person.UserId, person.Name, person.Company, person.Internal) = (userId, null, null, false);
            personId = person.Id;
        }
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "department", departmentId.ToString(),
            new { linked = personId, userId });
        await db.SaveChangesAsync(ct);
        var now = await db.TeamMembers.AsNoTracking().SingleAsync(m => m.DepartmentId == departmentId && m.PlannedPersonId == personId, ct);
        return Outcome<TeamMemberView>.Ok(View(now, (await PeopleAsync(actor.TenantId, [personId], ct))[personId]));
    }

    /// <summary>
    /// Makes two entries of the list of planned people one (a master admin, when the same person was
    /// entered twice): everything of <paramref name="fromId"/> goes to <paramref name="intoId"/>.
    /// Only a person without access can be merged away.
    /// </summary>
    public async Task<Outcome<Guid>> MergeAsync(Actor actor, Guid fromId, Guid intoId, CancellationToken ct)
    {
        var from = await db.PlannedPeople.SingleOrDefaultAsync(p => p.Id == fromId && p.TenantId == actor.TenantId, ct);
        var into = await db.PlannedPeople.SingleOrDefaultAsync(p => p.Id == intoId && p.TenantId == actor.TenantId, ct);
        if (from is null || into is null || fromId == intoId) return Outcome<Guid>.Fail(FieldPlannerErrors.PersonNotFound);
        if (from.UserId is not null) return Outcome<Guid>.Fail(FieldPlannerErrors.HasAccount);
        await MergeIntoAsync(from, into, ct);
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "fieldplanner", intoId.ToString(), new { merged = fromId });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(intoId);
    }

    // Moves what hangs on a planned person to another one and removes the first; without saving.
    private async Task MergeIntoAsync(PlannedPerson from, PlannedPerson into, CancellationToken ct)
    {
        var there = await db.TeamMembers.Where(m => m.PlannedPersonId == into.Id).Select(m => m.DepartmentId).ToListAsync(ct);
        foreach (var member in await db.TeamMembers.Where(m => m.PlannedPersonId == from.Id).ToListAsync(ct))
        {
            db.TeamMembers.Remove(member);
            // In a team both were in, the membership of the entry that stays wins.
            if (!there.Contains(member.DepartmentId))
                db.TeamMembers.Add(new TeamMember
                {
                    TenantId = member.TenantId,
                    DepartmentId = member.DepartmentId,
                    PlannedPersonId = into.Id,
                    FunctionCode = member.FunctionCode,
                    Trades = member.Trades,
                    RoleLabel = member.RoleLabel,
                    AddedAt = member.AddedAt,
                    AddedByUserId = member.AddedByUserId,
                });
        }
        // What was planned for the entry that goes is planned for the one that stays.
        foreach (var assignment in await db.Assignments.Where(a => a.PlannedPersonId == from.Id).ToListAsync(ct)) assignment.PlannedPersonId = into.Id;
        foreach (var task in await db.PlannerTasks.Where(t => t.PlannedPersonId == from.Id).ToListAsync(ct)) task.PlannedPersonId = into.Id;
        // Mandatory trainings go along; one the other entry has already keeps the validity entered there, else the one entered here.
        var kept = await db.RequiredTrainings.Where(r => r.PlannedPersonId == into.Id).ToListAsync(ct);
        foreach (var training in await db.RequiredTrainings.Where(r => r.PlannedPersonId == from.Id).ToListAsync(ct))
        {
            if (kept.FirstOrDefault(k => k.TrainingTypeId == training.TrainingTypeId) is { } same)
            {
                if (same.ValidUntil is null && training.ValidUntil is not null)
                {
                    same.ValidUntil = training.ValidUntil;
                    same.ValidUntilChangedAt = training.ValidUntilChangedAt;
                    same.ValidUntilChangedByUserId = training.ValidUntilChangedByUserId;
                }
                db.RequiredTrainings.Remove(training);
            }
            else training.PlannedPersonId = into.Id;
        }
        // Instruments the entry that goes has are with the one that stays.
        foreach (var instrument in await db.Instruments.Where(i => i.HolderPersonId == from.Id).ToListAsync(ct)) instrument.HolderPersonId = into.Id;
        db.PlannedPeople.Remove(from);
    }

    // ---- cost centers and settings

    public async Task<Outcome<CostCenterView>> PutCostCenterAsync(Actor actor, Guid departmentId, Guid? id, CostCenterInput input, CancellationToken ct)
    {
        var number = (input.Number ?? "").Trim();
        var name = (input.Name ?? "").Trim();
        var shortCode = (input.ShortCode ?? "").Trim().ToUpperInvariant();
        if (number.Length == 0 || name.Length == 0) return Outcome<CostCenterView>.Fail(FieldPlannerErrors.NameRequired);
        if (number.Length > 20 || name.Length > 100 || shortCode.Length > 20) return Outcome<CostCenterView>.Fail(FieldPlannerErrors.TooLong);
        if (await db.CostCenters.AnyAsync(c => c.DepartmentId == departmentId && c.Number == number && c.Id != id, ct))
            return Outcome<CostCenterView>.Fail(FieldPlannerErrors.CostCenterExists);
        CostCenter? center;
        if (id is null) db.CostCenters.Add(center = new CostCenter { TenantId = actor.TenantId, DepartmentId = departmentId, Number = number, Name = name });
        else
        {
            center = await db.CostCenters.SingleOrDefaultAsync(c => c.Id == id && c.DepartmentId == departmentId && c.TenantId == actor.TenantId, ct);
            if (center is null) return Outcome<CostCenterView>.Fail(FieldPlannerErrors.CostCenterNotFound);
        }
        (center.Number, center.Name, center.ShortCode) = (number, name, shortCode);
        await db.SaveChangesAsync(ct);
        return Outcome<CostCenterView>.Ok(new CostCenterView(center.Id, center.Number, center.Name, center.ShortCode));
    }

    public async Task<Outcome<Guid>> RemoveCostCenterAsync(Actor actor, Guid departmentId, Guid id, CancellationToken ct)
    {
        var center = await db.CostCenters.SingleOrDefaultAsync(c => c.Id == id && c.DepartmentId == departmentId && c.TenantId == actor.TenantId, ct);
        if (center is null) return Outcome<Guid>.Fail(FieldPlannerErrors.CostCenterNotFound);
        if (await db.Assignments.AnyAsync(a => a.CostCenterId == id, ct)) return Outcome<Guid>.Fail(FieldPlannerErrors.CostCenterInUse);
        db.CostCenters.Remove(center);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    public async Task<Outcome<PlannerSettings>> SetSettingsAsync(Actor actor, Guid departmentId, PlannerSettings input, CancellationToken ct)
    {
        if (input.WorkingDaysPerWeek is < 5 or > 7) return Outcome<PlannerSettings>.Fail(FieldPlannerErrors.SettingsInvalid);
        var row = await db.PlannerDepartments.SingleOrDefaultAsync(d => d.DepartmentId == departmentId && d.TenantId == actor.TenantId && d.Active, ct);
        if (row is null) return Outcome<PlannerSettings>.Fail(FieldPlannerErrors.DepartmentNotFound);
        (row.WorkingDaysPerWeek, row.DefaultShare) = (input.WorkingDaysPerWeek, 1m);
        await db.SaveChangesAsync(ct);
        return Outcome<PlannerSettings>.Ok(new PlannerSettings(row.WorkingDaysPerWeek, row.DefaultShare));
    }

    // ---- helpers

    /// <summary>A planned person with what Identity knows of their account.</summary>
    public sealed record PersonInfo(PlannedPerson Person, DirectoryPerson? Account)
    {
        public string Name => Account?.DisplayName ?? Person.Name ?? "";
        public string? Company => Account?.CompanyName ?? Person.Company;
        public bool Internal => Account?.IsInternal ?? Person.Internal;
        public PersonAccess Access => Account is null ? PersonAccess.None : AccessOf(Account);
    }

    /// <summary>The planned people with these ids, each with its account if it has one.</summary>
    public async Task<Dictionary<Guid, PersonInfo>> PeopleAsync(Guid tenantId, IReadOnlyCollection<Guid> personIds, CancellationToken ct)
    {
        var people = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == tenantId && personIds.Contains(p.Id)).ToListAsync(ct);
        var accountsById = (await directory.ByIdsAsync(tenantId, [.. people.Where(p => p.UserId is not null).Select(p => p.UserId!.Value)], ct)).ToDictionary(a => a.Id);
        return people.ToDictionary(p => p.Id, p => new PersonInfo(p, p.UserId is { } id ? accountsById.GetValueOrDefault(id) : null));
    }

    private static PersonAccess AccessOf(DirectoryPerson account) => account.Status switch
    {
        UserStatus.Active => PersonAccess.Account,
        UserStatus.Invited => PersonAccess.Invited,
        _ => PersonAccess.None,
    };

    private PlannedPerson NewPerson(Actor actor, Guid? userId, string? name, string? company, bool isInternal) => new()
    {
        TenantId = actor.TenantId,
        UserId = userId,
        Name = name,
        Company = company,
        Internal = isInternal,
        CreatedAt = clock.GetUtcNow(),
        CreatedByUserId = actor.UserId,
    };

    private static TeamMemberView View(TeamMember m, PersonInfo p)
    {
        var (function, field) = FunctionCodes.Split(m.FunctionCode);
        return new TeamMemberView(m.Id, p.Person.Id, p.Person.UserId, p.Name, p.Company, p.Account?.Email, p.Internal, p.Access, function, field,
            m.Trades ?? [], FunctionCodes.Text(m.FunctionCode, m.Trades), m.RoleLabel, m.Admin && p.Person.UserId is not null);
    }

    /// <summary>
    /// The function code of an input as it is stored: function and field must be of the
    /// installation's lists (a function without a field is allowed, nothing at all too), the
    /// plants must be standard trades and are stored in the spelling and order of the standards.
    /// </summary>
    public async Task<(string Code, List<string>? Trades, string? Error)> CodeAsync(Guid tenantId, TeamMemberInput input, CancellationToken ct)
    {
        var function = (input.Function ?? "").Trim().ToUpperInvariant();
        var field = (input.Field ?? "").Trim().ToUpperInvariant();
        var codes = await CodesAsync(tenantId, false, ct);
        if (function.Length == 0 && field.Length > 0) return ("", null, FieldPlannerErrors.CodeUnknown);
        if (function.Length > 0 && codes.Functions.All(f => f.Code != function)) return ("", null, FieldPlannerErrors.CodeUnknown);
        if (field.Length > 0 && codes.Fields.All(f => f.Code != field)) return ("", null, FieldPlannerErrors.CodeUnknown);
        var wanted = (input.Trades ?? []).Select(t => (t ?? "").Trim()).Where(t => t.Length > 0).ToList();
        // The standard trades first, written and ordered as the standard has them; then the plants
        // somebody typed in for this one code (Franz, 2026-12-02: own entries can be added).
        var trades = codes.Trades.Select(t => t.Name).Where(n => wanted.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        trades.AddRange(wanted.Where(w => !trades.Contains(w, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase));
        if (trades.Count > FunctionCodes.MaxTrades || trades.Any(t => t.Length > 100 || t.Contains(','))) return ("", null, FieldPlannerErrors.TooLong);
        return (FunctionCodes.Join(function, field), trades.Count == 0 ? null : trades, null);
    }
}
