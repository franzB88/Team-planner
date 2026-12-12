using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// A kind of training that has to be repeated, e.g. "NR-10" (Franz, 2026-12-07: "NR6, NR10, ...").
/// One list for the whole installation, kept by the master admin (docs/field-planner.md, "Mandatory trainings").
/// </summary>
public sealed class TrainingType
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public required string Name { get; set; }

    /// <summary>What the training is about, e.g. "Safety in electrical installations"; optional.</summary>
    public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>
/// A training a planned person must hold, given by a lead of one of the person's teams. It belongs
/// to the person, not to the department: one entry per person and training, whichever lead gave it.
/// The person enters until when the certificate is valid.
/// </summary>
public sealed class RequiredTraining
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid PlannedPersonId { get; set; }
    public Guid TrainingTypeId { get; init; }

    /// <summary>Last day the training is valid; null until somebody entered it.</summary>
    public DateOnly? ValidUntil { get; set; }
    public DateTimeOffset? ValidUntilChangedAt { get; set; }
    public Guid? ValidUntilChangedByUserId { get; set; }
    public DateTimeOffset AssignedAt { get; init; }
    public Guid AssignedByUserId { get; init; }
}

/// <summary>
/// One reminder email about a training: one row per training, validity and step, so that nothing is
/// sent twice and a new validity is reminded again. After the expiry every day is a step of its own.
/// </summary>
public sealed class TrainingReminder
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid RequiredTrainingId { get; init; }
    public DateOnly ValidUntil { get; init; }

    /// <summary>
    /// <see cref="TrainingSteps"/>: "2M", "1M", "2W", "1W", or "Expired:yyyy-MM-dd" for each day after the expiry;
    /// "Lead:{user id}" for the one email to a lead once it has expired.
    /// </summary>
    public required string Step { get; init; }

    /// <summary>The day it belongs to; a reminder that was not sent on its day is not sent late.</summary>
    public DateOnly Day { get; init; }
    public Guid UserId { get; init; }
    public DueReminderStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Where a training stands on a day.</summary>
public enum TrainingState
{
    /// <summary>Nobody entered the validity yet.</summary>
    Missing,
    Valid,
    /// <summary>Expires within two months: it is a task on the person's dashboard (Franz, 2026-12-07).</summary>
    DueSoon,
    Expired,
}

/// <summary>
/// When the person is reminded (Franz, 2026-12-07): two months, one month, two weeks and one week
/// before the expiry, and every day after it. Only the step a day lies in is sent: a validity
/// entered three weeks ahead gets the "one month" reminder once, not the "two months" one late.
/// </summary>
public static class TrainingSteps
{
    public const string ExpiredPrefix = "Expired:";

    /// <summary>The one email to a lead about an expired training of their team: "Lead:" and the lead's user id.</summary>
    public const string LeadPrefix = "Lead:";

    public static string LeadStep(Guid leadUserId) => LeadPrefix + leadUserId.ToString("N");

    /// <summary>The reminder step <paramref name="today"/> lies in, or null before the first one.</summary>
    public static string? StepOn(DateOnly validUntil, DateOnly today)
    {
        if (today > validUntil) return ExpiredPrefix + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (today >= validUntil.AddDays(-7)) return "1W";
        if (today >= validUntil.AddDays(-14)) return "2W";
        if (today >= validUntil.AddMonths(-1)) return "1M";
        if (today >= validUntil.AddMonths(-2)) return "2M";
        return null;
    }

    public static TrainingState StateOn(DateOnly? validUntil, DateOnly today) => validUntil switch
    {
        null => TrainingState.Missing,
        { } d when today > d => TrainingState.Expired,
        { } d when today >= d.AddMonths(-2) => TrainingState.DueSoon,
        _ => TrainingState.Valid,
    };
}

public sealed record TrainingTypeInput(string? Name, string? Description);

public sealed record TrainingTypeView(Guid Id, string Name, string Description, int Assigned);

/// <summary>A training of a person as the person and the leads read it.</summary>
/// <param name="Days">Days from today to the last valid day; negative once expired, null while missing.</param>
public sealed record TrainingView(Guid Id, Guid TrainingTypeId, string Name, string Description, DateOnly? ValidUntil, TrainingState State, int? Days);

/// <summary>The trainings of the signed-in person; the person always enters their validity.</summary>
public sealed record MyTrainings(IReadOnlyList<TrainingView> Trainings);

public sealed record TeamTrainingPerson(Guid PersonId, string Name, string? Company, bool HasAccount, IReadOnlyList<TrainingView> Trainings);

/// <param name="CanAssign">The signed-in person gives and takes trainings and enters validities (the department's leads).</param>
public sealed record TeamTrainings(Guid DepartmentId, IReadOnlyList<TrainingTypeView> Types, IReadOnlyList<TeamTrainingPerson> People, bool CanAssign);

/// <summary>The trainings the person must hold; what is sent replaces what was there.</summary>
public sealed record PersonTrainingsInput(IReadOnlyList<Guid>? TrainingTypeIds);

/// <summary>The last valid day; null takes it out again.</summary>
public sealed record ValidUntilInput(DateOnly? ValidUntil);

/// <summary>
/// Mandatory trainings of Team Planner (Franz, 2026-12-07): the master admin keeps the list of
/// training kinds, the leads give them to the people of their team, and the person enters until
/// when each one is valid. Reminders are sent by <see cref="TrainingReminderService"/>.
/// </summary>
public sealed class PlannerTrainingService(PlannerDbContext db, PlannerTeamService teams, IAuditLog audit, TimeProvider clock, IOptions<InstallationOptions> installation)
{
    public const int NameMax = 100;
    public const int DescriptionMax = 300;

    /// <summary>NR-6 before NR-10: numbers in names are compared as numbers.</summary>
    private static readonly StringComparer Natural = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>Today in the time zone of the installation.</summary>
    public DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), installation.Value.Zone()).DateTime);

    public async Task<List<TrainingTypeView>> TypesAsync(Guid tenantId, CancellationToken ct)
    {
        var counts = await db.RequiredTrainings.AsNoTracking().Where(r => r.TenantId == tenantId).GroupBy(r => r.TrainingTypeId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return (await db.TrainingTypes.AsNoTracking().Where(t => t.TenantId == tenantId).ToListAsync(ct))
            .OrderBy(t => t.Name, Natural)
            .Select(t => new TrainingTypeView(t.Id, t.Name, t.Description, counts.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<Outcome<TrainingTypeView>> PutTypeAsync(Actor actor, Guid? id, TrainingTypeInput input, CancellationToken ct)
    {
        var name = (input.Name ?? "").Trim();
        var description = (input.Description ?? "").Trim();
        if (name.Length == 0) return Outcome<TrainingTypeView>.Fail(FieldPlannerErrors.NameRequired);
        if (name.Length > NameMax || description.Length > DescriptionMax) return Outcome<TrainingTypeView>.Fail(FieldPlannerErrors.TooLong);
        var others = await db.TrainingTypes.Where(t => t.TenantId == actor.TenantId && t.Id != id).Select(t => t.Name).ToListAsync(ct);
        if (others.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) return Outcome<TrainingTypeView>.Fail(FieldPlannerErrors.TrainingExists);
        TrainingType? row;
        if (id is { } existing)
        {
            row = await db.TrainingTypes.SingleOrDefaultAsync(t => t.Id == existing && t.TenantId == actor.TenantId, ct);
            if (row is null) return Outcome<TrainingTypeView>.Fail(FieldPlannerErrors.TrainingNotFound);
        }
        else
        {
            row = new TrainingType { TenantId = actor.TenantId, Name = name, CreatedAt = clock.GetUtcNow() };
            db.TrainingTypes.Add(row);
        }
        row.Name = name;
        row.Description = description;
        audit.Record(AuditActions.FieldPlannerCodesChanged, actor.TenantId, actor.UserId, "training type", row.Id.ToString(), new { name, description });
        await db.SaveChangesAsync(ct);
        var assigned = await db.RequiredTrainings.CountAsync(r => r.TrainingTypeId == row.Id, ct);
        return Outcome<TrainingTypeView>.Ok(new TrainingTypeView(row.Id, row.Name, row.Description, assigned));
    }

    /// <summary>Removes a training kind nobody has to hold; one that is given to people is taken from them first.</summary>
    public async Task<Outcome<Guid>> RemoveTypeAsync(Actor actor, Guid id, CancellationToken ct)
    {
        var row = await db.TrainingTypes.SingleOrDefaultAsync(t => t.Id == id && t.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TrainingNotFound);
        if (await db.RequiredTrainings.AnyAsync(r => r.TrainingTypeId == id, ct)) return Outcome<Guid>.Fail(FieldPlannerErrors.TrainingInUse);
        db.TrainingTypes.Remove(row);
        audit.Record(AuditActions.FieldPlannerCodesChanged, actor.TenantId, actor.UserId, "training type", id.ToString(), new { removed = row.Name });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }

    private async Task<List<TrainingView>> ViewsAsync(Guid tenantId, IReadOnlyCollection<Guid> personIds, Dictionary<Guid, List<TrainingView>> into, CancellationToken ct)
    {
        var today = Today();
        var rows = await (from r in db.RequiredTrainings.AsNoTracking()
                          join t in db.TrainingTypes.AsNoTracking() on r.TrainingTypeId equals t.Id
                          where r.TenantId == tenantId && personIds.Contains(r.PlannedPersonId)
                          select new { r, t }).ToListAsync(ct);
        var all = new List<TrainingView>();
        foreach (var x in rows)
        {
            var view = new TrainingView(x.r.Id, x.t.Id, x.t.Name, x.t.Description, x.r.ValidUntil, TrainingSteps.StateOn(x.r.ValidUntil, today),
                x.r.ValidUntil is { } d ? d.DayNumber - today.DayNumber : null);
            all.Add(view);
            if (!into.TryGetValue(x.r.PlannedPersonId, out var list)) into[x.r.PlannedPersonId] = list = [];
            list.Add(view);
        }
        return all;
    }

    // What needs doing first comes first: expired, missing, due soon, then the rest by date.
    private static List<TrainingView> Sorted(IEnumerable<TrainingView> list) =>
        [.. list.OrderBy(v => v.State switch { TrainingState.Expired => 0, TrainingState.Missing => 1, TrainingState.DueSoon => 2, _ => 3 })
            .ThenBy(v => v.ValidUntil ?? DateOnly.MaxValue).ThenBy(v => v.Name, Natural)];

    /// <summary>The trainings of the signed-in person; empty for somebody who is not planned.</summary>
    public async Task<MyTrainings> MineAsync(Actor actor, CancellationToken ct)
    {
        var personId = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
        if (personId is null) return new MyTrainings([]);
        var by = new Dictionary<Guid, List<TrainingView>>();
        return new MyTrainings(Sorted(await ViewsAsync(actor.TenantId, [personId.Value], by, ct)));
    }

    /// <summary>Every person of the team with their trainings; null when the department does not use Team Planner.</summary>
    public async Task<TeamTrainings?> TeamAsync(Guid tenantId, Guid departmentId, bool canAssign, CancellationToken ct)
    {
        if (!await db.PlannerDepartments.AnyAsync(d => d.DepartmentId == departmentId && d.TenantId == tenantId && d.Active, ct)) return null;
        var ids = await db.TeamMembers.AsNoTracking().Where(m => m.DepartmentId == departmentId).Select(m => m.PlannedPersonId).ToListAsync(ct);
        var people = await teams.PeopleAsync(tenantId, ids, ct);
        var by = new Dictionary<Guid, List<TrainingView>>();
        await ViewsAsync(tenantId, ids, by, ct);
        var list = people.Values
            .OrderBy(p => p.Internal ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new TeamTrainingPerson(p.Person.Id, p.Name, p.Company, p.Person.UserId is not null, Sorted(by.GetValueOrDefault(p.Person.Id) ?? [])))
            .ToList();
        return new TeamTrainings(departmentId, await TypesAsync(tenantId, ct), list, canAssign);
    }

    /// <summary>Gives and takes trainings of a person of the team. Taking one away also drops its validity and reminders.</summary>
    public async Task<Outcome<Guid>> SetForPersonAsync(Actor actor, Guid departmentId, Guid personId, PersonTrainingsInput input, CancellationToken ct)
    {
        if (!await db.TeamMembers.AnyAsync(m => m.DepartmentId == departmentId && m.PlannedPersonId == personId && m.TenantId == actor.TenantId, ct))
            return Outcome<Guid>.Fail(FieldPlannerErrors.MemberNotFound);
        var wanted = (input.TrainingTypeIds ?? []).Distinct().ToHashSet();
        var known = await db.TrainingTypes.Where(t => t.TenantId == actor.TenantId && wanted.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
        if (known.Count != wanted.Count) return Outcome<Guid>.Fail(FieldPlannerErrors.TrainingNotFound);
        var current = await db.RequiredTrainings.Where(r => r.PlannedPersonId == personId).ToListAsync(ct);
        var now = clock.GetUtcNow();
        foreach (var gone in current.Where(r => !wanted.Contains(r.TrainingTypeId))) db.RequiredTrainings.Remove(gone);
        foreach (var added in wanted.Where(id => current.All(r => r.TrainingTypeId != id)))
            db.RequiredTrainings.Add(new RequiredTraining { TenantId = actor.TenantId, PlannedPersonId = personId, TrainingTypeId = added, AssignedAt = now, AssignedByUserId = actor.UserId });
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "planned person", personId.ToString(), new { trainings = wanted });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(personId);
    }

    /// <summary>The planned person a required training belongs to, for the permission check.</summary>
    public Task<RequiredTraining?> FindAsync(Guid tenantId, Guid id, CancellationToken ct) =>
        db.RequiredTrainings.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.TenantId == tenantId, ct);

    /// <summary>Whether the signed-in person is the one who must hold the training.</summary>
    public Task<bool> IsOwnAsync(Actor actor, RequiredTraining training, CancellationToken ct) =>
        db.PlannedPeople.AnyAsync(p => p.Id == training.PlannedPersonId && p.UserId == actor.UserId, ct);

    /// <summary>The departments whose team the person of a training is in.</summary>
    public Task<List<Guid>> DepartmentsOfAsync(RequiredTraining training, CancellationToken ct) =>
        db.TeamMembers.AsNoTracking().Where(m => m.PlannedPersonId == training.PlannedPersonId).Select(m => m.DepartmentId).ToListAsync(ct);

    /// <summary>Enters until when the training is valid. A day more than 30 years ahead or 10 years back is a typing error.</summary>
    public async Task<Outcome<Guid>> SetValidUntilAsync(Actor actor, Guid id, DateOnly? validUntil, CancellationToken ct)
    {
        var row = await db.RequiredTrainings.SingleOrDefaultAsync(r => r.Id == id && r.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(FieldPlannerErrors.TrainingNotFound);
        var today = Today();
        if (validUntil is { } d && (d > today.AddYears(30) || d < today.AddYears(-10))) return Outcome<Guid>.Fail(FieldPlannerErrors.TrainingDateInvalid);
        if (row.ValidUntil == validUntil) return Outcome<Guid>.Ok(id);
        row.ValidUntil = validUntil;
        row.ValidUntilChangedAt = clock.GetUtcNow();
        row.ValidUntilChangedByUserId = actor.UserId;
        audit.Record(AuditActions.FieldPlannerTeamChanged, actor.TenantId, actor.UserId, "required training", id.ToString(), new { validUntil });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(id);
    }
}

/// <summary>
/// Emails a person about a training that runs out (Franz, 2026-12-07): two months, one month, two
/// weeks and one week before, then every day after the expiry, at <see cref="ReminderEmailOptions.ReminderAt"/>
/// (08:00) in the time zone of the installation, like the deadline reminders of tasks. Nobody can
/// switch it off. Only people with an active account who are still in the team of a department
/// that uses Team Planner get it. A validity entered after the reminder time is reminded from the
/// next day on: the person has just looked at it. The leads of the person's teams get one email
/// once a training has expired, nothing before (Franz, 2026-12-07: "only when expired").
/// </summary>
public sealed class TrainingReminderService(PlannerDbContext db, DepartmentService departments, IEmailSender sender, EmailTemplates templates, IOptions<ReminderEmailOptions> options,
    IOptions<InstallationOptions> installation, IOptions<AppOptions> app, ILogger<TrainingReminderService> log)
{
    /// <summary>Queues and sends the reminders due at <paramref name="now"/>. Returns how many went out.</summary>
    public async Task<int> SendDueAsync(DateTimeOffset now, CancellationToken ct)
    {
        var zone = installation.Value.Zone();
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);

        await db.TrainingReminders.Where(r => r.Status == DueReminderStatus.Pending && r.Day < today)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, DueReminderStatus.Skipped), ct);
        if (local.TimeOfDay < options.Value.ReminderAt.ToTimeSpan()) return 0;

        var at = today.ToDateTime(options.Value.ReminderAt);
        await QueueAsync(today, new DateTimeOffset(at, zone.GetUtcOffset(at)), now, ct);

        var due = await db.TrainingReminders.Where(r => r.Status == DueReminderStatus.Pending && r.Day == today && r.NextAttemptAt <= now)
            .OrderBy(r => r.CreatedAt).Take(50).ToListAsync(ct);
        var sent = 0;
        foreach (var reminder in due)
        {
            try
            {
                var message = await BuildAsync(reminder, today, ct);
                if (message is null)
                {
                    reminder.Status = DueReminderStatus.Skipped;
                }
                else
                {
                    await sender.SendAsync(message, ct);
                    reminder.Status = DueReminderStatus.Sent;
                    reminder.SentAt = now;
                    sent++;
                }
            }
            catch (EmailRateLimitedException ex)
            {
                reminder.NextAttemptAt = now + ex.Wait;
                await db.SaveChangesAsync(ct);
                log.LogWarning("Mail service limit reached; sending training reminders again in {Wait}", ex.Wait);
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                reminder.Attempts++;
                reminder.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (reminder.Attempts >= options.Value.MaxAttempts) reminder.Status = DueReminderStatus.Failed;
                else reminder.NextAttemptAt = now + TimeSpan.FromMinutes(Math.Pow(2, reminder.Attempts));
                log.LogWarning(ex, "Training reminder {ReminderId} failed (attempt {Attempt})", reminder.Id, reminder.Attempts);
            }
            await db.SaveChangesAsync(ct);
        }
        return sent;
    }

    private async Task QueueAsync(DateOnly today, DateTimeOffset reminderTime, DateTimeOffset now, CancellationToken ct)
    {
        // Everything that runs out within two months or has run out, of people with an account in an active team.
        var horizon = today.AddMonths(2);
        var candidates = await (from r in db.RequiredTrainings.AsNoTracking()
                                join p in db.PlannedPeople.AsNoTracking() on r.PlannedPersonId equals p.Id
                                where r.ValidUntil != null && r.ValidUntil <= horizon && p.UserId != null
                                      && r.ValidUntilChangedAt < reminderTime
                                      && db.TeamMembers.Any(m => m.PlannedPersonId == p.Id
                                          && db.PlannerDepartments.Any(d => d.DepartmentId == m.DepartmentId && d.Active))
                                select new { r.Id, ValidUntil = r.ValidUntil!.Value, UserId = p.UserId!.Value }).ToListAsync(ct);
        if (candidates.Count == 0) return;
        var ids = candidates.Select(c => c.Id).ToList();
        var known = (await db.TrainingReminders.AsNoTracking().Where(r => ids.Contains(r.RequiredTrainingId))
            .Select(r => new { r.RequiredTrainingId, r.ValidUntil, r.Step }).ToListAsync(ct))
            .Select(r => (r.RequiredTrainingId, r.ValidUntil, r.Step)).ToHashSet();
        var fresh = candidates
            .Select(c => (c, Step: TrainingSteps.StepOn(c.ValidUntil, today)))
            .Where(x => x.Step is not null && !known.Contains((x.c.Id, x.c.ValidUntil, x.Step!)))
            .Take(200)
            .Select(x => new TrainingReminder
            {
                RequiredTrainingId = x.c.Id,
                ValidUntil = x.c.ValidUntil,
                Step = x.Step!,
                Day = today,
                UserId = x.c.UserId,
                CreatedAt = now,
                NextAttemptAt = now,
            }).ToList();

        // The leads of the person's active teams: one email each once the training has expired.
        var expired = candidates.Where(c => today > c.ValidUntil).ToList();
        if (expired.Count > 0)
        {
            var expiredIds = expired.Select(c => c.Id).ToList();
            var teamsOf = await (from r in db.RequiredTrainings.AsNoTracking()
                                 join m in db.TeamMembers.AsNoTracking() on r.PlannedPersonId equals m.PlannedPersonId
                                 join d in db.PlannerDepartments.AsNoTracking() on m.DepartmentId equals d.DepartmentId
                                 where expiredIds.Contains(r.Id) && d.Active
                                 select new { r.Id, m.DepartmentId }).ToListAsync(ct);
            var heads = await departments.HeadsOfAsync([.. teamsOf.Select(t => t.DepartmentId).Distinct()], ct);
            foreach (var c in expired)
            {
                var leads = teamsOf.Where(t => t.Id == c.Id)
                    .SelectMany(t => heads.Where(h => h.DepartmentId == t.DepartmentId).Select(h => h.UserId))
                    .Where(u => u != c.UserId).Distinct();
                foreach (var lead in leads)
                {
                    var step = TrainingSteps.LeadStep(lead);
                    if (known.Contains((c.Id, c.ValidUntil, step))) continue;
                    fresh.Add(new TrainingReminder
                    {
                        RequiredTrainingId = c.Id,
                        ValidUntil = c.ValidUntil,
                        Step = step,
                        Day = today,
                        UserId = lead,
                        CreatedAt = now,
                        NextAttemptAt = now,
                    });
                }
            }
        }
        if (fresh.Count == 0) return;
        db.TrainingReminders.AddRange(fresh);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another instance queued the same reminders at the same moment; they are picked up below.
            db.ChangeTracker.Clear();
        }
    }

    // Null: no email, on purpose (see DueReminderStatus.Skipped).
    private async Task<EmailMessage?> BuildAsync(TrainingReminder reminder, DateOnly today, CancellationToken ct)
    {
        var row = await (from r in db.RequiredTrainings.AsNoTracking()
                         join t in db.TrainingTypes.AsNoTracking() on r.TrainingTypeId equals t.Id
                         join u in db.Users.AsNoTracking() on reminder.UserId equals u.Id
                         where r.Id == reminder.RequiredTrainingId
                         select new { Training = r, Type = t, To = u }).SingleOrDefaultAsync(ct);
        if (row is null || row.To.Status != UserStatus.Active || row.Training.ValidUntil != reminder.ValidUntil) return null;
        var link = $"{app.Value.PublicBaseUrl.TrimEnd('/')}/fieldplanner/trainings";
        var validUntil = reminder.ValidUntil.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture);
        if (reminder.Step.StartsWith(TrainingSteps.LeadPrefix, StringComparison.Ordinal))
        {
            var person = await (from p in db.PlannedPeople.AsNoTracking()
                                join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                                where p.Id == row.Training.PlannedPersonId
                                select u.DisplayName).SingleOrDefaultAsync(ct);
            if (person is null) return null;
            return templates.Render("trainingExpiredLead", row.To.Email, new Dictionary<string, string>
            {
                ["name"] = row.To.DisplayName,
                ["person"] = person,
                ["training"] = row.Type.Description.Length > 0 ? $"{row.Type.Name} ({row.Type.Description})" : row.Type.Name,
                ["short"] = row.Type.Name,
                ["validUntil"] = validUntil,
                ["link"] = link,
            });
        }

        var expired = reminder.Step.StartsWith(TrainingSteps.ExpiredPrefix, StringComparison.Ordinal);
        var days = reminder.ValidUntil.DayNumber - today.DayNumber;
        var name = row.Type.Description.Length > 0 ? $"{row.Type.Name} ({row.Type.Description})" : row.Type.Name;
        return templates.Render(expired ? "trainingExpired" : "trainingExpiresSoon", row.To.Email, new Dictionary<string, string>
        {
            ["name"] = row.To.DisplayName,
            ["training"] = name,
            ["short"] = row.Type.Name,
            // Emails are English only; the date is written out so nobody mixes up day and month.
            ["validUntil"] = reminder.ValidUntil.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture),
            ["left"] = reminder.Step switch
            {
                "2M" => "in two months",
                "1M" => "in one month",
                "2W" => "in two weeks",
                _ => days == 1 ? "tomorrow" : days == 0 ? "today" : $"in {days} days",
            },
            ["link"] = $"{app.Value.PublicBaseUrl.TrimEnd('/')}/fieldplanner/trainings",
        });
    }
}

/// <summary>
/// Runs <see cref="TrainingReminderService"/> regularly inside the API process while the
/// installation has Team Planner and sends item emails; pauses during maintenance.
/// </summary>
public sealed class TrainingReminderWorker(IServiceScopeFactory scopes, IOptions<ReminderEmailOptions> options, IOptions<FieldPlannerOptions> planner,
    IOptionsMonitor<MaintenanceOptions> maintenance, TimeProvider clock, ILogger<TrainingReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        if (!options.Value.Enabled || !planner.Value.Enabled) return;
        await Task.Yield();
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                if (!maintenance.CurrentValue.Enabled)
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<TrainingReminderService>().SendDueAsync(clock.GetUtcNow(), stopping);
                }
                await Task.Delay(options.Value.ReminderInterval, stopping);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Training reminder loop failed; retrying");
                await Task.Delay(TimeSpan.FromSeconds(60), stopping).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }
}

/// <summary>Table mapping of the mandatory trainings (schema <c>fieldplanner</c>).</summary>
internal static class TrainingModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<TrainingType>(e =>
        {
            e.ToTable("TrainingTypes", FieldPlannerModel.Schema);
            e.Property(x => x.Name).HasMaxLength(PlannerTrainingService.NameMax);
            e.Property(x => x.Description).HasMaxLength(PlannerTrainingService.DescriptionMax);
            e.HasIndex(x => x.TenantId);
        });

        b.Entity<RequiredTraining>(e =>
        {
            e.ToTable("RequiredTrainings", FieldPlannerModel.Schema);
            e.HasIndex(x => new { x.PlannedPersonId, x.TrainingTypeId }).IsUnique();
            e.HasIndex(x => x.TrainingTypeId);
            e.HasIndex(x => x.ValidUntil);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<TrainingType>().WithMany().HasForeignKey(x => x.TrainingTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TrainingReminder>(e =>
        {
            e.ToTable("TrainingReminders", FieldPlannerModel.Schema);
            e.Property(x => x.Step).HasMaxLength(50);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => new { x.RequiredTrainingId, x.ValidUntil, x.Step }).IsUnique();
            e.HasIndex(x => new { x.Status, x.Day });
            e.HasOne<RequiredTraining>().WithMany().HasForeignKey(x => x.RequiredTrainingId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
