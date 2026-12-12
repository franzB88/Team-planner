using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>One stay on site within an assignment: arrival, departure and where the person stays in between.</summary>
public sealed record StayView(string AccommodationName, string AccommodationPlace, DateOnly? ArrivalDay, TravelMeans? ArrivalMeans, DateOnly? DepartureDay,
    TravelMeans? DepartureMeans, decimal? HoursOut, decimal? HoursBack, bool Complete);

public sealed record StayInput(string? AccommodationName, string? AccommodationPlace, DateOnly? ArrivalDay, TravelMeans? ArrivalMeans, DateOnly? DepartureDay,
    TravelMeans? DepartureMeans, decimal? HoursOut = null, decimal? HoursBack = null);

/// <summary>All stays of an assignment; what is sent replaces what was there.</summary>
public sealed record StaysInput(IReadOnlyList<StayInput>? Stays);

/// <summary>A move of an assignment by the team member.</summary>
public sealed record ChangeView(string By, DateTimeOffset At, DateOnly FirstDayBefore, DateOnly LastDayBefore, DateOnly FirstDayAfter, DateOnly LastDayAfter, bool Seen);

/// <summary>What belongs to one assignment besides the bar.</summary>
/// <param name="Stays">The travel data, one entry per stay on site in the order of the days; empty when nothing was entered or the person who asks may not read it.</param>
/// <param name="TravelNeeded">Work in a project with a person: travel data is expected.</param>
/// <param name="ReadsTravel">The person who asks may read the travel data of this assignment.</param>
/// <param name="CanEditTravel">The person who asks enters the travel data: the person planned, or the lead for somebody without access.</param>
/// <param name="CanMove">The person who asks is the one planned and moves or shortens it.</param>
/// <param name="Changes">The moves by the team member, newest first; for the leads and the person.</param>
public sealed record AssignmentDetail(Guid Id, IReadOnlyList<StayView> Stays, bool TravelNeeded, bool ReadsTravel, bool CanEditTravel, bool CanMove, IReadOnlyList<ChangeView> Changes);

public sealed record AssignmentDaysInput(DateOnly FirstDay, DateOnly LastDay);

/// <summary>Whether the person has a calendar address.</summary>
/// <param name="Path">The address without the host, only right after it was created: it is not stored and cannot be shown again.</param>
public sealed record CalendarFeedView(bool Active, DateTimeOffset? CreatedAt, string? Path = null);

/// <summary>Rules of the travel data.</summary>
public static class Travels
{
    /// <summary>Travel data is expected for work in a project that somebody is planned on; not for the office, vacation, training or an open position.</summary>
    public static bool Needed(Assignment a) => a is { Kind: AssignmentKind.Work, ProjectId: not null, PlannedPersonId: not null };

    /// <summary>As many stays as anybody travels within one assignment.</summary>
    public const int MaxStays = 20;

    /// <summary>The stays in the order of the days; the ones without a day last, as they were entered.</summary>
    public static IEnumerable<Stay> Ordered(IEnumerable<Stay> stays) =>
        stays.OrderBy(s => (s.ArrivalDay ?? s.DepartureDay)?.DayNumber ?? int.MaxValue).ThenBy(s => s.Position);

    /// <summary>The travel data is complete: at least one stay, and nothing is missing in any.</summary>
    public static bool Complete(IReadOnlyCollection<Stay> stays) => stays.Count > 0 && stays.All(s => s.Complete);

    /// <summary>
    /// The stays follow an assignment that changed. Moved as a whole (both ends by the same
    /// days), the stays move with it; made longer or shorter they stay where they are. They
    /// belong to the person and to work in a project: with another person on the position, or
    /// where no travel is needed any more, they go. The caller saves.
    /// </summary>
    public static async Task FollowAsync(PlannerDbContext db, Assignment row, Guid? personBefore, DateOnly firstBefore, DateOnly lastBefore, CancellationToken ct)
    {
        var gone = !Needed(row) || row.PlannedPersonId != personBefore;
        var by = row.FirstDay.DayNumber - firstBefore.DayNumber;
        if (!gone && (by == 0 || by != row.LastDay.DayNumber - lastBefore.DayNumber)) return;
        var stays = await db.Stays.Where(s => s.AssignmentId == row.Id).ToListAsync(ct);
        if (gone) db.Stays.RemoveRange(stays);
        else foreach (var stay in stays) (stay.ArrivalDay, stay.DepartureDay) = (stay.ArrivalDay?.AddDays(by), stay.DepartureDay?.AddDays(by));
    }
}

/// <summary>
/// What the team member does with the own assignments (docs/field-planner.md, build step 5):
/// moving and shortening them, entering the travel data, and the calendar address. The lead
/// sees what was moved until it was opened once.
/// </summary>
public sealed class PlannerRefinementService(PlannerDbContext db, ProjectService projects, PeopleDirectory directory, PlannerTaskService tasks, TimeProvider clock)
{
    private async Task<(Assignment? Row, PlannedPerson? Person)> FindAsync(Guid tenantId, Guid departmentId, Guid assignmentId, bool tracked, CancellationToken ct)
    {
        var query = tracked ? db.Assignments : db.Assignments.AsNoTracking();
        var row = await query.SingleOrDefaultAsync(a => a.Id == assignmentId && a.DepartmentId == departmentId && a.TenantId == tenantId, ct);
        var person = row?.PlannedPersonId is { } id ? await db.PlannedPeople.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct) : null;
        return (row, person);
    }

    /// <param name="whole">The person reads the whole plan of the department; otherwise only the own rows.</param>
    public async Task<AssignmentDetail?> DetailAsync(Actor actor, Guid departmentId, Guid assignmentId, bool whole, bool readsTravel, bool plans, CancellationToken ct)
    {
        var (row, person) = await FindAsync(actor.TenantId, departmentId, assignmentId, tracked: false, ct);
        if (row is null) return null;
        var mine = person?.UserId == actor.UserId;
        if (!whole && !mine) return null;
        var needed = Travels.Needed(row);
        var stays = readsTravel && needed ? await db.Stays.AsNoTracking().Where(s => s.AssignmentId == assignmentId).ToListAsync(ct) : [];
        var records = plans || mine
            ? await db.ChangeRecords.AsNoTracking().Where(c => c.AssignmentId == assignmentId).OrderByDescending(c => c.At).Take(20).ToListAsync(ct)
            : [];
        var names = records.Count == 0 ? [] : (await directory.ByIdsAsync(actor.TenantId, [.. records.Select(r => r.UserId).Distinct()], ct)).ToDictionary(p => p.Id, p => p.DisplayName);
        return new AssignmentDetail(row.Id, [.. Travels.Ordered(stays).Select(View)], needed, readsTravel && needed,
            readsTravel && needed && (mine || (plans && person is { UserId: null })), mine && row.Kind is AssignmentKind.Work or AssignmentKind.Office,
            [.. records.Select(r => new ChangeView(names.GetValueOrDefault(r.UserId) ?? "", r.At, r.FirstDayBefore, r.LastDayBefore, r.FirstDayAfter, r.LastDayAfter, r.SeenByLead))]);
    }

    private static bool DaysFit(AssignmentDaysInput input) =>
        input.LastDay >= input.FirstDay && input.LastDay.DayNumber - input.FirstDay.DayNumber <= Planning.MaxDays && input.FirstDay.Year >= 2000;

    /// <summary>
    /// The team member enters the days they come to the office (Franz, 2026-12-03): a row of the
    /// kind <see cref="AssignmentKind.Office"/> in the plan of the own department, without approval
    /// and without a notice.
    /// </summary>
    public async Task<Outcome<Guid>> AddOwnOfficeAsync(Actor actor, Guid departmentId, AssignmentDaysInput input, CancellationToken ct)
    {
        var personId = await (from m in db.TeamMembers.AsNoTracking()
                              join p in db.PlannedPeople.AsNoTracking() on m.PlannedPersonId equals p.Id
                              where m.DepartmentId == departmentId && m.TenantId == actor.TenantId && p.UserId == actor.UserId
                              select (Guid?)p.Id).FirstOrDefaultAsync(ct);
        if (personId is null) return Outcome<Guid>.Fail(FieldPlannerErrors.MemberNotFound);
        if (!DaysFit(input)) return Outcome<Guid>.Fail(FieldPlannerErrors.DatesInvalid);
        var now = clock.GetUtcNow();
        var row = new Assignment
        {
            TenantId = actor.TenantId,
            DepartmentId = departmentId,
            PlannedPersonId = personId,
            Kind = AssignmentKind.Office,
            FirstDay = input.FirstDay,
            LastDay = input.LastDay,
            CreatedAt = now,
            CreatedByUserId = actor.UserId,
            ChangedAt = now,
            ChangedByUserId = actor.UserId,
        };
        db.Assignments.Add(row);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>The team member takes the own days in the office out again; nothing else can be removed this way.</summary>
    public async Task<Outcome<Guid>> RemoveOwnOfficeAsync(Actor actor, Guid departmentId, Guid assignmentId, CancellationToken ct)
    {
        var (row, person) = await FindAsync(actor.TenantId, departmentId, assignmentId, tracked: true, ct);
        if (row is null || person?.UserId != actor.UserId || row.Kind != AssignmentKind.Office) return Outcome<Guid>.Fail(FieldPlannerErrors.AssignmentNotFound);
        db.Assignments.Remove(row);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>
    /// The team member moves or shortens the own assignment, freely (Franz, 2026-12-02: without
    /// approval and without a notice). What it was before is kept as a <see cref="ChangeRecord"/>.
    /// </summary>
    public async Task<Outcome<Guid>> MoveOwnAsync(Actor actor, Guid departmentId, Guid assignmentId, AssignmentDaysInput input, CancellationToken ct)
    {
        var (row, person) = await FindAsync(actor.TenantId, departmentId, assignmentId, tracked: true, ct);
        if (row is null || person?.UserId != actor.UserId || row.Kind is not (AssignmentKind.Work or AssignmentKind.Office)) return Outcome<Guid>.Fail(FieldPlannerErrors.AssignmentNotFound);
        if (!DaysFit(input)) return Outcome<Guid>.Fail(FieldPlannerErrors.DatesInvalid);
        if (row.FirstDay == input.FirstDay && row.LastDay == input.LastDay) return Outcome<Guid>.Ok(row.Id);
        if (row.Kind == AssignmentKind.Office)
        {
            // Days in the office are the person's own entry: nothing for the lead to look at.
            (row.FirstDay, row.LastDay, row.ChangedAt, row.ChangedByUserId) = (input.FirstDay, input.LastDay, clock.GetUtcNow(), actor.UserId);
            await db.SaveChangesAsync(ct);
            return Outcome<Guid>.Ok(row.Id);
        }
        db.ChangeRecords.Add(new ChangeRecord
        {
            TenantId = actor.TenantId,
            AssignmentId = row.Id,
            UserId = actor.UserId,
            At = clock.GetUtcNow(),
            FirstDayBefore = row.FirstDay,
            LastDayBefore = row.LastDay,
            FirstDayAfter = input.FirstDay,
            LastDayAfter = input.LastDay,
        });
        var (firstBefore, lastBefore) = (row.FirstDay, row.LastDay);
        (row.FirstDay, row.LastDay, row.ChangedAt, row.ChangedByUserId) = (input.FirstDay, input.LastDay, clock.GetUtcNow(), actor.UserId);
        await Travels.FollowAsync(db, row, row.PlannedPersonId, firstBefore, lastBefore, ct);
        // The due days of the open planning tasks follow the moved days.
        await tasks.SyncAsync(actor, row, row.PlannedPersonId, ct);
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>The lead has opened the assignment: nothing of it is highlighted any more.</summary>
    public async Task SeenAsync(Actor actor, Guid departmentId, Guid assignmentId, CancellationToken ct)
    {
        if (!await db.Assignments.AnyAsync(a => a.Id == assignmentId && a.DepartmentId == departmentId && a.TenantId == actor.TenantId, ct)) return;
        await db.ChangeRecords.Where(c => c.AssignmentId == assignmentId && !c.SeenByLead).ExecuteUpdateAsync(c => c.SetProperty(x => x.SeenByLead, true), ct);
    }

    /// <summary>
    /// Enters the travel data: every stay on site of the assignment, each with its arrival and
    /// departure; what is sent replaces what was there. The person themselves does; for a person
    /// without access the lead (<paramref name="plans"/>). Nothing is required: what is missing
    /// is marked, not refused. Two stays do not share a day unless one ends on the day the next begins.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<StayView>>> SetStaysAsync(Actor actor, Guid departmentId, Guid assignmentId, StaysInput input, bool plans, CancellationToken ct)
    {
        static Outcome<IReadOnlyList<StayView>> Fail(string code) => Outcome<IReadOnlyList<StayView>>.Fail(code);
        var (row, person) = await FindAsync(actor.TenantId, departmentId, assignmentId, tracked: false, ct);
        if (row is null || person is null || !Travels.Needed(row)) return Fail(FieldPlannerErrors.AssignmentNotFound);
        if (person.UserId != actor.UserId && !(plans && person.UserId is null)) return Fail(FieldPlannerErrors.AssignmentNotFound);
        var entries = input.Stays ?? [];
        if (entries.Count > Travels.MaxStays) return Fail(FieldPlannerErrors.TravelInvalid);
        bool BadHours(decimal? h) => h is < 0 or > 99;
        bool BadDay(DateOnly? d) => d is { } day && Math.Abs(day.DayNumber - row.FirstDay.DayNumber) > Planning.MaxDays;
        var now = clock.GetUtcNow();
        var stays = new List<Stay>();
        foreach (var entry in entries)
        {
            var name = (entry.AccommodationName ?? "").Trim();
            var place = (entry.AccommodationPlace ?? "").Trim();
            if (name.Length > 200 || place.Length > 200 || BadHours(entry.HoursOut) || BadHours(entry.HoursBack) || BadDay(entry.ArrivalDay) || BadDay(entry.DepartureDay)
                || (entry.ArrivalDay is { } arrival && entry.DepartureDay is { } departure && departure < arrival)
                || (entry.ArrivalMeans is { } am && !Enum.IsDefined(am)) || (entry.DepartureMeans is { } dm && !Enum.IsDefined(dm)))
                return Fail(FieldPlannerErrors.TravelInvalid);
            stays.Add(new Stay
            {
                TenantId = actor.TenantId,
                AssignmentId = assignmentId,
                AccommodationName = name,
                AccommodationPlace = place,
                ArrivalDay = entry.ArrivalDay,
                ArrivalMeans = entry.ArrivalMeans,
                DepartureDay = entry.DepartureDay,
                DepartureMeans = entry.DepartureMeans,
                HoursOut = Hours(entry.HoursOut),
                HoursBack = Hours(entry.HoursBack),
                Position = stays.Count,
                ChangedAt = now,
                ChangedByUserId = actor.UserId,
            });
        }
        var dated = stays.Where(s => s is { ArrivalDay: not null, DepartureDay: not null }).OrderBy(s => s.ArrivalDay).ThenBy(s => s.DepartureDay).ToList();
        for (var i = 1; i < dated.Count; i++)
            if (dated[i].ArrivalDay < dated[i - 1].DepartureDay) return Fail(FieldPlannerErrors.TravelInvalid);
        db.Stays.RemoveRange(await db.Stays.Where(s => s.AssignmentId == assignmentId).ToListAsync(ct));
        db.Stays.AddRange(stays);
        await db.SaveChangesAsync(ct);
        return Outcome<IReadOnlyList<StayView>>.Ok([.. Travels.Ordered(stays).Select(View)]);
    }

    private static decimal? Hours(decimal? hours) => hours is { } h ? decimal.Round(h, 1) : null;

    private static StayView View(Stay t) => new(t.AccommodationName, t.AccommodationPlace, t.ArrivalDay, t.ArrivalMeans, t.DepartureDay, t.DepartureMeans, t.HoursOut,
        t.HoursBack, t.Complete);

    // ---- calendar

    private Task<PlannedPerson?> SelfAsync(Actor actor, CancellationToken ct) =>
        db.PlannedPeople.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId, ct);

    public async Task<CalendarFeedView> FeedAsync(Actor actor, CancellationToken ct)
    {
        var self = await SelfAsync(actor, ct);
        var feed = self is null ? null : await db.CalendarFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.PlannedPersonId == self.Id && f.RevokedAt == null, ct);
        return new CalendarFeedView(feed is not null, feed?.CreatedAt);
    }

    /// <summary>A new address; the one before stops working. Only somebody who is planned has a calendar.</summary>
    public async Task<Outcome<CalendarFeedView>> NewFeedAsync(Actor actor, CancellationToken ct)
    {
        if (await SelfAsync(actor, ct) is not { } self) return Outcome<CalendarFeedView>.Fail(FieldPlannerErrors.PersonNotFound);
        await RevokeAsync(self.Id, ct);
        var token = SecretTokens.Create();
        var feed = new CalendarFeed { TenantId = actor.TenantId, PlannedPersonId = self.Id, TokenHash = SecretTokens.Hash(token), CreatedAt = clock.GetUtcNow() };
        db.CalendarFeeds.Add(feed);
        await db.SaveChangesAsync(ct);
        return Outcome<CalendarFeedView>.Ok(new CalendarFeedView(true, feed.CreatedAt, $"/api/fieldplanner/calendar/{token}.ics"));
    }

    public async Task RevokeFeedAsync(Actor actor, CancellationToken ct)
    {
        if (await SelfAsync(actor, ct) is { } self) await RevokeAsync(self.Id, ct);
    }

    private Task RevokeAsync(Guid personId, CancellationToken ct) =>
        db.CalendarFeeds.Where(f => f.PlannedPersonId == personId && f.RevokedAt == null).ExecuteUpdateAsync(f => f.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);

    /// <summary>
    /// The calendar behind a token: the person's assignments, vacation and training from two
    /// months back on, as whole-day entries with the project and the days. No travel data, no
    /// notes, no names (docs/field-planner.md, "Calendar feed"). Null for an unknown or revoked token.
    /// </summary>
    public async Task<string?> CalendarAsync(string token, CancellationToken ct)
    {
        if (token.Length is < 20 or > 100) return null;
        var hash = SecretTokens.Hash(token);
        var feed = await db.CalendarFeeds.AsNoTracking().SingleOrDefaultAsync(f => f.TokenHash == hash && f.RevokedAt == null, ct);
        if (feed is null) return null;
        // The address is the key only while its owner may sign in: a deactivated or removed account's feed ends
        // (security review 2026-12-10).
        var owner = await db.PlannedPeople.AsNoTracking().Where(p => p.Id == feed.PlannedPersonId).Select(p => p.UserId).SingleOrDefaultAsync(ct);
        if (owner is not { } ownerId
            || !await db.Users.AnyAsync(u => u.Id == ownerId && u.TenantId == feed.TenantId && u.Status == UserStatus.Active && u.RemovedAt == null, ct))
            return null;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var rows = await db.Assignments.AsNoTracking().Where(a => a.TenantId == feed.TenantId && a.PlannedPersonId == feed.PlannedPersonId && a.LastDay >= today.AddDays(-60))
            .OrderBy(a => a.FirstDay).ToListAsync(ct);
        var projectIds = rows.Where(a => a.ProjectId is not null).Select(a => a.ProjectId!.Value).ToHashSet();
        var projectsById = projectIds.Count == 0 ? [] : (await projects.RegisterAsync(feed.TenantId, notInUseOnly: false, ct)).Where(p => projectIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var centerIds = rows.Where(a => a.CostCenterId is not null).Select(a => a.CostCenterId!.Value).ToList();
        var centers = await db.CostCenters.AsNoTracking().Where(c => centerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return Calendar(rows.Select(a => (a.Id, a.FirstDay, a.LastDay, a.ChangedAt, Summary: a.Kind switch
        {
            AssignmentKind.Vacation => "Vacation",
            AssignmentKind.Training => "Training",
            AssignmentKind.Office => "Office",
            _ when a.ProjectId is { } id && projectsById.TryGetValue(id, out var p) => $"{ProjectCodes.Short(p.Code, p.CustomerInitials, p.Customer)} {p.Name}",
            _ when a.CostCenterId is { } id && centers.TryGetValue(id, out var name) => name,
            _ => "Work",
        })), clock.GetUtcNow());
    }

    /// <summary>iCalendar text (RFC 5545) with one whole-day entry per row; the end day of an entry is the day after its last day.</summary>
    public static string Calendar(IEnumerable<(Guid Id, DateOnly FirstDay, DateOnly LastDay, DateTimeOffset ChangedAt, string Summary)> rows, DateTimeOffset now)
    {
        static string Day(DateOnly d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        static string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        static string Text(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
        var b = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//PPM//Team Planner//EN\r\nCALSCALE:GREGORIAN\r\nX-WR-CALNAME:Team Planner\r\n");
        foreach (var row in rows)
        {
            b.Append("BEGIN:VEVENT\r\n").Append("UID:").Append(row.Id.ToString("N")).Append("@fieldplanner\r\n")
                .Append("DTSTAMP:").Append(Stamp(row.ChangedAt == default ? now : row.ChangedAt)).Append("\r\n")
                .Append("DTSTART;VALUE=DATE:").Append(Day(row.FirstDay)).Append("\r\n")
                .Append("DTEND;VALUE=DATE:").Append(Day(row.LastDay.AddDays(1))).Append("\r\n")
                .Append("SUMMARY:").Append(Text(row.Summary.Length > 150 ? row.Summary[..150] : row.Summary)).Append("\r\n")
                .Append("TRANSP:OPAQUE\r\nEND:VEVENT\r\n");
        }
        return b.Append("END:VCALENDAR\r\n").ToString();
    }
}
