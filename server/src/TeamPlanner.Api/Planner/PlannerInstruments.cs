using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// What an instrument is, apart from who has it (docs/field-planner.md, "Measuring instruments").
/// "Lent" is not a status: an instrument that is <see cref="Ok"/> and has a holder is lent.
/// </summary>
public enum InstrumentStatus
{
    /// <summary>Usable: in its storage place or with a person.</summary>
    Ok,
    /// <summary>Away for calibration, maintenance or validation.</summary>
    AtCalibration,
    /// <summary>Not to be used: expired, refused or broken.</summary>
    OutOfService,
    Lost,
    /// <summary>Thrown away; kept for the history.</summary>
    Retired,
}

/// <summary>How an instrument is calibrated (the list in the company's SharePoint list).</summary>
public enum CalibrationKind
{
    Unknown,
    /// <summary>"Acreditada RBC".</summary>
    Accredited,
    /// <summary>"Rastreada RBC".</summary>
    Traceable,
    /// <summary>"Sem necessidade de calibração": nothing to remind.</summary>
    NotRequired,
}

/// <summary>Where the calibration of an instrument stands on a day.</summary>
public enum CalibrationState
{
    NotRequired,
    /// <summary>It has to be calibrated, but nobody entered until when.</summary>
    Missing,
    Valid,
    /// <summary>Runs out within two months, the same step as the trainings (<see cref="TrainingSteps.StateOn"/>).</summary>
    DueSoon,
    Expired,
}

/// <summary>
/// A measuring instrument of the company (Franz, 2026-12-07: the list kept in Microsoft Teams /
/// SharePoint moves into Team Planner). One list for the whole installation; the area says whose it is.
/// </summary>
public sealed class Instrument
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }

    /// <summary>The inventory number as written on the instrument ("CTS - 0004"); what people type to take or return it.</summary>
    public required string Number { get; set; }

    /// <summary><see cref="Instruments.Key"/> of <see cref="Number"/>: its letters and digits in upper case, unique.</summary>
    public required string NumberKey { get; set; }
    public required string Name { get; set; }

    /// <summary>The area the instrument belongs to ("Comissionamento&amp;Software", "Fábrica" ...).</summary>
    public string Area { get; set; } = "";
    public string Model { get; set; } = "";
    public string Manufacturer { get; set; } = "";

    /// <summary>What it is used for.</summary>
    public string Purpose { get; set; } = "";
    public string Accuracy { get; set; } = "";
    public string Range { get; set; } = "";

    /// <summary>The people who approved it / look after it, as names ("Silva, Kamila; Muniz, Juliana").</summary>
    public string Responsible { get; set; } = "";

    public CalibrationKind CalibrationKind { get; set; }
    public string CalibrationLab { get; set; } = "";
    public string CertificateNumber { get; set; } = "";
    /// <summary>Months between two calibrations; null when not known or not needed.</summary>
    public int? IntervalMonths { get; set; }
    public DateOnly? LastCalibrated { get; set; }
    /// <summary>Last day the calibration is valid ("Data da Próxima Calibração").</summary>
    public DateOnly? ValidUntil { get; set; }

    public InstrumentStatus Status { get; set; }

    /// <summary>The planned person who has it; null when it is in its storage place or with somebody who is not in Team Planner.</summary>
    public Guid? HolderPersonId { get; set; }

    /// <summary>Who has it, as the imported list named them, while that name is no planned person.</summary>
    public string HolderName { get; set; } = "";
    public DateOnly? TakenOn { get; set; }

    /// <summary>Its home ("Local de armazenamento"), where "Return" puts it.</summary>
    public string Storage { get; set; } = "";

    /// <summary>Where it is now: a site, a lab, the storage place.</summary>
    public string Location { get; set; } = "";

    /// <summary>For a calibration: when it left, when it is expected back and the order number.</summary>
    public DateOnly? SentOn { get; set; }
    public DateOnly? ExpectedBack { get; set; }
    public string Order { get; set; } = "";

    /// <summary>The transport invoice ("Nota fiscal de transporte").</summary>
    public string Invoice { get; set; } = "";
    public string Note { get; set; } = "";

    /// <summary>The id of the line in the SharePoint list it came from, if any.</summary>
    public int? SourceId { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum InstrumentEventKind
{
    Imported,
    /// <summary>Changed by a later import of the list.</summary>
    Updated,
    Edited,
    Taken,
    Returned,
    SentToCalibration,
    Calibrated,
    /// <summary>Put somewhere else while nobody has it (office or "other").</summary>
    Moved,
}

/// <summary>One line of the history of an instrument: who took it, returned it, sent it away.</summary>
public sealed class InstrumentEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid InstrumentId { get; init; }
    public DateTimeOffset At { get; init; }
    public InstrumentEventKind Kind { get; init; }
    public Guid? ByUserId { get; init; }

    /// <summary>The person it is about (who took it, from whom it went to calibration), as a name at that moment.</summary>
    public string Person { get; init; } = "";

    /// <summary>Place, lab, order or what changed, in a few words.</summary>
    public string Detail { get; init; } = "";
}

public static class InstrumentErrors
{
    public const string NotFound = "instrument_not_found";
    public const string NumberRequired = "instrument_number_required";
    public const string NumberExists = "instrument_number_exists";
    public const string NameRequired = "instrument_name_required";
    /// <summary>Only an instrument that is Ok can be taken.</summary>
    public const string NotAvailable = "instrument_not_available";
    /// <summary>Its calibration ran out: it goes to calibration first.</summary>
    public const string CalibrationExpired = "instrument_calibration_expired";
    /// <summary>The signed-in person is not in the list of planned people, so nothing can be put in their inventory.</summary>
    public const string NotPlanned = "instrument_not_planned";
    public const string PersonNotFound = "instrument_person_not_found";
    /// <summary>Return: nobody has it.</summary>
    public const string NotLent = "instrument_not_lent";
    public const string NothingChosen = "instrument_nothing_chosen";
    public const string DateInvalid = "instrument_date_invalid";
    public const string TooLong = "text_too_long";
    public const string NotAWorkbook = "instrument_not_a_workbook";
    /// <summary>No column "N° Identificação" (or "Number") in the first rows.</summary>
    public const string NoNumberColumn = "instrument_no_number_column";
    public const string TooManyRows = "instrument_too_many_rows";
}

/// <summary>Helpers that do not need the database.</summary>
public static class Instruments
{
    public const int NumberMax = 50;
    public const int TextMax = 200;
    public const int LongTextMax = 1000;

    /// <summary>
    /// The number as compared: its letters and digits in upper case, so that "CTS - 0004", "cts 0004"
    /// and "CTS0004" are the same instrument, however people type it. Checked against the real list
    /// (2026-12-07): it makes no two numbers the same that were different.
    /// </summary>
    public static string Key(string number)
    {
        var b = new StringBuilder(number.Length);
        foreach (var ch in number.ToUpperInvariant()) if (char.IsLetterOrDigit(ch)) b.Append(ch);
        return b.ToString();
    }

    public static CalibrationState StateOn(CalibrationKind kind, DateOnly? validUntil, DateOnly today) =>
        kind == CalibrationKind.NotRequired ? CalibrationState.NotRequired
        : TrainingSteps.StateOn(validUntil, today) switch
        {
            TrainingState.Missing => CalibrationState.Missing,
            TrainingState.Expired => CalibrationState.Expired,
            TrainingState.DueSoon => CalibrationState.DueSoon,
            _ => CalibrationState.Valid,
        };

    /// <summary>Lower case, without accents, single spaces: for comparing names.</summary>
    public static string Fold(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(ch))
            {
                space = b.Length > 0;
                continue;
            }
            if (space) b.Append(' ');
            space = false;
            b.Append(char.ToLowerInvariant(ch));
        }
        return b.ToString();
    }

    /// <summary>
    /// A person's name as compared with the planned people: "Melo, Rafael", "Rafael Melo" and
    /// "Melo - External, Rafael" all become "rafael melo". Exact after that, never by likeness.
    /// </summary>
    public static string NameKey(string name)
    {
        var folded = Fold(name).Replace("- external", "", StringComparison.Ordinal).Replace("-external", "", StringComparison.Ordinal)
            .Replace("(external)", "", StringComparison.Ordinal);
        var comma = folded.IndexOf(',');
        if (comma > 0) folded = folded[(comma + 1)..] + " " + folded[..comma];
        return Fold(folded);
    }
}

public sealed record InstrumentView(
    Guid Id, string Number, string Name, string Area, string Model, string Manufacturer, string Purpose, string Accuracy, string Range, string Responsible,
    CalibrationKind CalibrationKind, string CalibrationLab, string CertificateNumber, int? IntervalMonths, DateOnly? LastCalibrated, DateOnly? ValidUntil,
    CalibrationState Calibration, int? Days, InstrumentStatus Status, Guid? HolderPersonId, string Holder, DateOnly? TakenOn, string Storage, string Location,
    DateOnly? SentOn, DateOnly? ExpectedBack, string Order, string Invoice, string Note, int? SourceId);

/// <param name="MyPersonId">The planned person of the signed-in user, whose inventory is "mine"; null when not planned.</param>
/// <param name="CanManage">May edit instruments, book them for others and send them to calibration.</param>
/// <param name="CanImport">May import the list (master admins).</param>
/// <param name="People">For managers, who an instrument can be booked for: every planned person; empty for the others.</param>
public sealed record InstrumentList(IReadOnlyList<InstrumentView> Instruments, Guid? MyPersonId, bool CanManage, bool CanImport, IReadOnlyList<InstrumentPerson> People);

public sealed record InstrumentPerson(Guid Id, string Name);

public sealed record InstrumentEventView(DateTimeOffset At, InstrumentEventKind Kind, string By, string Person, string Detail);

public sealed record InstrumentDetail(InstrumentView Instrument, IReadOnlyList<InstrumentEventView> History);

/// <summary>Take an instrument by its number; <paramref name="PersonId"/> books it for somebody else (managers).</summary>
public sealed record TakeInput(string? Number, Guid? PersonId, string? Location);

public sealed record ReturnInput(string? Number, string? Location);

public sealed record DeleteInstrumentsInput(IReadOnlyList<Guid>? Ids);

public sealed record SendToCalibrationInput(IReadOnlyList<Guid>? Ids, string? Lab, DateOnly? SentOn, DateOnly? ExpectedBack, string? Order);

/// <param name="ValidUntil">Empty: the calibration day plus the interval.</param>
public sealed record CalibratedInput(DateOnly? CalibratedOn, DateOnly? ValidUntil, string? CertificateNumber, string? Lab);

public sealed record InstrumentInput(
    string? Number, string? Name, string? Area, string? Model, string? Manufacturer, string? Purpose, string? Accuracy, string? Range, string? Responsible,
    CalibrationKind CalibrationKind, string? CalibrationLab, string? CertificateNumber, int? IntervalMonths, DateOnly? LastCalibrated, DateOnly? ValidUntil,
    InstrumentStatus Status, string? Storage, string? Location, string? Invoice, string? Note);

/// <summary>
/// The measuring instruments of Team Planner (Franz, 2026-12-07): everybody who opens Team Planner
/// sees all of them and who has which; people take and return them by typing the inventory number
/// (no scanning: "scan geht nicht"); managers edit them and send several to calibration at once.
/// </summary>
public sealed class PlannerInstrumentService(PlannerDbContext db, PlannerTeamService teams, IAuditLog audit, TimeProvider clock, IOptions<InstallationOptions> installation)
{
    public DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), installation.Value.Zone()).DateTime);

    private static readonly StringComparer Natural = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>Every planned person by id with the name shown.</summary>
    public async Task<Dictionary<Guid, string>> PeopleNamesAsync(Guid tenantId, CancellationToken ct)
    {
        var ids = await db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == tenantId).Select(p => p.Id).ToListAsync(ct);
        return (await teams.PeopleAsync(tenantId, ids, ct)).ToDictionary(p => p.Key, p => p.Value.Name);
    }

    public Task<Guid?> MyPersonAsync(Actor actor, CancellationToken ct) =>
        db.PlannedPeople.AsNoTracking().Where(p => p.TenantId == actor.TenantId && p.UserId == actor.UserId).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);

    private InstrumentView View(Instrument i, IReadOnlyDictionary<Guid, string> names, DateOnly today) => new(
        i.Id, i.Number, i.Name, i.Area, i.Model, i.Manufacturer, i.Purpose, i.Accuracy, i.Range, i.Responsible,
        i.CalibrationKind, i.CalibrationLab, i.CertificateNumber, i.IntervalMonths, i.LastCalibrated, i.ValidUntil,
        Instruments.StateOn(i.CalibrationKind, i.ValidUntil, today), i.ValidUntil is { } d ? d.DayNumber - today.DayNumber : null,
        i.Status, i.HolderPersonId, i.HolderPersonId is { } p ? names.GetValueOrDefault(p, i.HolderName) : i.HolderName, i.TakenOn, i.Storage, i.Location,
        i.SentOn, i.ExpectedBack, i.Order, i.Invoice, i.Note, i.SourceId);

    public async Task<InstrumentList> ListAsync(Actor actor, bool canManage, bool canImport, CancellationToken ct)
    {
        var rows = await db.Instruments.AsNoTracking().Where(i => i.TenantId == actor.TenantId).ToListAsync(ct);
        var names = await PeopleNamesAsync(actor.TenantId, ct);
        var today = Today();
        IReadOnlyList<InstrumentPerson> people = canManage
            ? [.. names.Where(n => n.Value.Length > 0).OrderBy(n => n.Value, StringComparer.CurrentCultureIgnoreCase).Select(n => new InstrumentPerson(n.Key, n.Value))]
            : [];
        return new InstrumentList([.. rows.OrderBy(i => i.Number, Natural).Select(i => View(i, names, today))], await MyPersonAsync(actor, ct), canManage, canImport, people);
    }

    public async Task<InstrumentDetail?> DetailAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Instruments.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, ct);
        if (row is null) return null;
        var names = await PeopleNamesAsync(tenantId, ct);
        // Newest first; two at the same moment in the order they were written (version 7 ids grow with time).
        var events = (await db.InstrumentEvents.AsNoTracking().Where(e => e.InstrumentId == id).OrderByDescending(e => e.At).Take(200).ToListAsync(ct))
            .OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ToList();
        var users = await (from u in db.Users.AsNoTracking()
                           where events.Select(e => e.ByUserId).Contains(u.Id)
                           select new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        return new InstrumentDetail(View(row, names, Today()),
            [.. events.Select(e => new InstrumentEventView(e.At, e.Kind, e.ByUserId is { } u ? users.GetValueOrDefault(u, "") : "", e.Person, e.Detail))]);
    }

    private Task<Instrument?> ByNumberAsync(Guid tenantId, string? number, CancellationToken ct)
    {
        var key = Instruments.Key(number ?? "");
        return db.Instruments.SingleOrDefaultAsync(i => i.TenantId == tenantId && i.NumberKey == key, ct);
    }

    private void Event(Instrument i, InstrumentEventKind kind, Guid? by, string person = "", string detail = "") =>
        db.InstrumentEvents.Add(new InstrumentEvent
        {
            InstrumentId = i.Id,
            At = clock.GetUtcNow(),
            Kind = kind,
            ByUserId = by,
            Person = Cut(person, Instruments.TextMax),
            Detail = Cut(detail, 500),
        });

    private static string Cut(string text, int max) => text.Length > max ? text[..max] : text;

    /// <summary>
    /// Puts an instrument into the inventory of the signed-in person, or of <paramref name="input"/>.PersonId
    /// when a manager books it for somebody. Taking it from a colleague is allowed and written down.
    /// </summary>
    public async Task<Outcome<Guid>> TakeAsync(Actor actor, TakeInput input, bool canManage, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Number)) return Outcome<Guid>.Fail(InstrumentErrors.NumberRequired);
        var row = await ByNumberAsync(actor.TenantId, input.Number, ct);
        if (row is null) return Outcome<Guid>.Fail(InstrumentErrors.NotFound);
        Guid personId;
        if (input.PersonId is { } other)
        {
            if (!canManage && other != await MyPersonAsync(actor, ct)) return Outcome<Guid>.Fail(InstrumentErrors.PersonNotFound);
            if (!await db.PlannedPeople.AnyAsync(p => p.Id == other && p.TenantId == actor.TenantId, ct)) return Outcome<Guid>.Fail(InstrumentErrors.PersonNotFound);
            personId = other;
        }
        else if (await MyPersonAsync(actor, ct) is { } mine) personId = mine;
        else return Outcome<Guid>.Fail(InstrumentErrors.NotPlanned);
        if (row.Status != InstrumentStatus.Ok) return Outcome<Guid>.Fail(InstrumentErrors.NotAvailable);
        if (Instruments.StateOn(row.CalibrationKind, row.ValidUntil, Today()) == CalibrationState.Expired) return Outcome<Guid>.Fail(InstrumentErrors.CalibrationExpired);
        var location = (input.Location ?? "").Trim();
        if (location.Length > Instruments.TextMax) return Outcome<Guid>.Fail(InstrumentErrors.TooLong);
        if (row.HolderPersonId == personId) return Outcome<Guid>.Ok(row.Id);

        var names = await PeopleNamesAsync(actor.TenantId, ct);
        var before = row.HolderPersonId is { } h ? names.GetValueOrDefault(h, "") : row.HolderName;
        row.HolderPersonId = personId;
        row.HolderName = "";
        row.TakenOn = Today();
        if (location.Length > 0) row.Location = location;
        row.UpdatedAt = clock.GetUtcNow();
        Event(row, InstrumentEventKind.Taken, actor.UserId, names.GetValueOrDefault(personId, ""),
            string.Join(" · ", new[] { location, before.Length > 0 ? $"from {before}" : "" }.Where(s => s.Length > 0)));
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", row.Id.ToString(), new { taken = personId });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>Puts an instrument back: nobody has it, it is in its storage place (or where the person says).</summary>
    public async Task<Outcome<Guid>> ReturnAsync(Actor actor, ReturnInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Number)) return Outcome<Guid>.Fail(InstrumentErrors.NumberRequired);
        var row = await ByNumberAsync(actor.TenantId, input.Number, ct);
        if (row is null) return Outcome<Guid>.Fail(InstrumentErrors.NotFound);
        var lent = row.HolderPersonId is not null || row.HolderName.Length > 0;
        if (!lent && row.Status != InstrumentStatus.Ok) return Outcome<Guid>.Fail(InstrumentErrors.NotLent);
        var location = (input.Location ?? "").Trim();
        if (location.Length > Instruments.TextMax) return Outcome<Guid>.Fail(InstrumentErrors.TooLong);
        if (!lent)
        {
            // Not with anybody: put it somewhere else (Franz, 2026-12-07: office, or "other" with where).
            var from = row.Location;
            row.Location = location.Length > 0 ? location : row.Storage;
            if (row.Location == from) return Outcome<Guid>.Ok(row.Id);
            row.UpdatedAt = clock.GetUtcNow();
            Event(row, InstrumentEventKind.Moved, actor.UserId, "", row.Location);
            audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", row.Id.ToString(), new { moved = row.Location });
            await db.SaveChangesAsync(ct);
            return Outcome<Guid>.Ok(row.Id);
        }
        var names = await PeopleNamesAsync(actor.TenantId, ct);
        var before = row.HolderPersonId is { } h ? names.GetValueOrDefault(h, "") : row.HolderName;
        row.HolderPersonId = null;
        row.HolderName = "";
        row.TakenOn = null;
        row.Location = location.Length > 0 ? location : row.Storage;
        row.UpdatedAt = clock.GetUtcNow();
        Event(row, InstrumentEventKind.Returned, actor.UserId, before, row.Location);
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", row.Id.ToString(), new { returned = true });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>
    /// Sends several instruments to calibration at once (Franz, 2026-12-07): they leave whoever had
    /// them and show "At calibration" with the lab and when they are expected back.
    /// </summary>
    public async Task<Outcome<int>> SendToCalibrationAsync(Actor actor, SendToCalibrationInput input, CancellationToken ct)
    {
        var ids = (input.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) return Outcome<int>.Fail(InstrumentErrors.NothingChosen);
        var lab = (input.Lab ?? "").Trim();
        var order = (input.Order ?? "").Trim();
        if (lab.Length > Instruments.TextMax || order.Length > Instruments.TextMax) return Outcome<int>.Fail(InstrumentErrors.TooLong);
        var sent = input.SentOn ?? Today();
        if (input.ExpectedBack is { } back && back < sent) return Outcome<int>.Fail(InstrumentErrors.DateInvalid);
        var rows = await db.Instruments.Where(i => i.TenantId == actor.TenantId && ids.Contains(i.Id)).ToListAsync(ct);
        if (rows.Count != ids.Count) return Outcome<int>.Fail(InstrumentErrors.NotFound);
        var names = await PeopleNamesAsync(actor.TenantId, ct);
        foreach (var row in rows)
        {
            var before = row.HolderPersonId is { } h ? names.GetValueOrDefault(h, "") : row.HolderName;
            row.Status = InstrumentStatus.AtCalibration;
            row.HolderPersonId = null;
            row.HolderName = "";
            row.TakenOn = null;
            row.SentOn = sent;
            row.ExpectedBack = input.ExpectedBack;
            row.Order = order;
            if (lab.Length > 0)
            {
                row.CalibrationLab = lab;
                row.Location = lab;
            }
            row.UpdatedAt = clock.GetUtcNow();
            Event(row, InstrumentEventKind.SentToCalibration, actor.UserId, before, string.Join(" · ", new[] { lab, order }.Where(s => s.Length > 0)));
        }
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", null, new { toCalibration = ids, lab, order });
        await db.SaveChangesAsync(ct);
        return Outcome<int>.Ok(rows.Count);
    }

    /// <summary>
    /// Deletes several instruments with their history (master admins; Franz, 2026-12-07, after
    /// importing too many by mistake). Retiring keeps an instrument; this removes it.
    /// </summary>
    public async Task<Outcome<int>> DeleteAsync(Actor actor, DeleteInstrumentsInput input, CancellationToken ct)
    {
        var ids = (input.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) return Outcome<int>.Fail(InstrumentErrors.NothingChosen);
        var rows = await db.Instruments.Where(i => i.TenantId == actor.TenantId && ids.Contains(i.Id)).ToListAsync(ct);
        if (rows.Count != ids.Count) return Outcome<int>.Fail(InstrumentErrors.NotFound);
        var events = await db.InstrumentEvents.Where(e => ids.Contains(e.InstrumentId)).ToListAsync(ct);
        db.InstrumentEvents.RemoveRange(events);
        db.Instruments.RemoveRange(rows);
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", null,
            new { deleted = rows.Select(r => r.Number).ToList() });
        await db.SaveChangesAsync(ct);
        return Outcome<int>.Ok(rows.Count);
    }

    /// <summary>Back from calibration: valid again until the new date, in its storage place.</summary>
    public async Task<Outcome<Guid>> CalibratedAsync(Actor actor, Guid id, CalibratedInput input, CancellationToken ct)
    {
        var row = await db.Instruments.SingleOrDefaultAsync(i => i.Id == id && i.TenantId == actor.TenantId, ct);
        if (row is null) return Outcome<Guid>.Fail(InstrumentErrors.NotFound);
        var today = Today();
        var on = input.CalibratedOn ?? today;
        var until = input.ValidUntil ?? (row.IntervalMonths is { } m ? on.AddMonths(m) : null);
        if (on > today.AddDays(1) || on < today.AddYears(-5) || (until is { } u && (u < on || u > on.AddYears(10)))) return Outcome<Guid>.Fail(InstrumentErrors.DateInvalid);
        var certificate = (input.CertificateNumber ?? "").Trim();
        var lab = (input.Lab ?? "").Trim();
        if (certificate.Length > Instruments.TextMax || lab.Length > Instruments.TextMax) return Outcome<Guid>.Fail(InstrumentErrors.TooLong);
        row.Status = InstrumentStatus.Ok;
        row.LastCalibrated = on;
        row.ValidUntil = until;
        if (certificate.Length > 0) row.CertificateNumber = certificate;
        if (lab.Length > 0) row.CalibrationLab = lab;
        row.SentOn = null;
        row.ExpectedBack = null;
        row.Order = "";
        row.Location = row.Storage;
        row.UpdatedAt = clock.GetUtcNow();
        Event(row, InstrumentEventKind.Calibrated, actor.UserId, "",
            string.Join(" · ", new[] { row.CalibrationLab, certificate, until is { } v ? $"valid until {v:yyyy-MM-dd}" : "" }.Where(s => s.Length > 0)));
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", row.Id.ToString(), new { calibrated = on, until });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>Adds an instrument (<paramref name="id"/> null) or changes one.</summary>
    public async Task<Outcome<Guid>> PutAsync(Actor actor, Guid? id, InstrumentInput input, CancellationToken ct)
    {
        string T(string? s) => (s ?? "").Trim();
        var number = T(input.Number);
        var name = T(input.Name);
        if (Instruments.Key(number).Length == 0) return Outcome<Guid>.Fail(InstrumentErrors.NumberRequired);
        if (name.Length == 0) return Outcome<Guid>.Fail(InstrumentErrors.NameRequired);
        string[] shortTexts = [T(input.Area), T(input.Model), T(input.Manufacturer), T(input.Accuracy), T(input.Range), T(input.CalibrationLab), T(input.CertificateNumber), T(input.Storage), T(input.Location), T(input.Invoice), name];
        if (number.Length > Instruments.NumberMax || shortTexts.Any(s => s.Length > Instruments.TextMax)
            || T(input.Purpose).Length > Instruments.LongTextMax || T(input.Note).Length > Instruments.LongTextMax || T(input.Responsible).Length > Instruments.LongTextMax)
            return Outcome<Guid>.Fail(InstrumentErrors.TooLong);
        if (input.IntervalMonths is < 1 or > 240) return Outcome<Guid>.Fail(InstrumentErrors.DateInvalid);
        var key = Instruments.Key(number);
        if (await db.Instruments.AnyAsync(i => i.TenantId == actor.TenantId && i.NumberKey == key && i.Id != id, ct)) return Outcome<Guid>.Fail(InstrumentErrors.NumberExists);
        var now = clock.GetUtcNow();
        Instrument? row;
        if (id is { } existing)
        {
            row = await db.Instruments.SingleOrDefaultAsync(i => i.Id == existing && i.TenantId == actor.TenantId, ct);
            if (row is null) return Outcome<Guid>.Fail(InstrumentErrors.NotFound);
        }
        else
        {
            row = new Instrument { TenantId = actor.TenantId, Number = number, NumberKey = key, Name = name, CreatedAt = now, Location = T(input.Location).Length > 0 ? T(input.Location) : T(input.Storage) };
            db.Instruments.Add(row);
        }
        row.Number = number;
        row.NumberKey = key;
        row.Name = name;
        row.Area = T(input.Area);
        row.Model = T(input.Model);
        row.Manufacturer = T(input.Manufacturer);
        row.Purpose = T(input.Purpose);
        row.Accuracy = T(input.Accuracy);
        row.Range = T(input.Range);
        row.Responsible = T(input.Responsible);
        row.CalibrationKind = input.CalibrationKind;
        row.CalibrationLab = T(input.CalibrationLab);
        row.CertificateNumber = T(input.CertificateNumber);
        row.IntervalMonths = input.IntervalMonths;
        row.LastCalibrated = input.LastCalibrated;
        row.ValidUntil = input.ValidUntil;
        if (row.Status != input.Status)
        {
            row.Status = input.Status;
            // Only an instrument that is Ok is with somebody.
            if (input.Status != InstrumentStatus.Ok)
            {
                row.HolderPersonId = null;
                row.HolderName = "";
                row.TakenOn = null;
            }
            if (input.Status != InstrumentStatus.AtCalibration)
            {
                row.SentOn = null;
                row.ExpectedBack = null;
                row.Order = "";
            }
        }
        row.Storage = T(input.Storage);
        if (T(input.Location).Length > 0) row.Location = T(input.Location);
        row.Invoice = T(input.Invoice);
        row.Note = T(input.Note);
        row.UpdatedAt = now;
        Event(row, id is null ? InstrumentEventKind.Imported : InstrumentEventKind.Edited, actor.UserId, "", id is null ? "added" : input.Status.ToString());
        audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument", row.Id.ToString(), new { number, name, status = input.Status });
        await db.SaveChangesAsync(ct);
        return Outcome<Guid>.Ok(row.Id);
    }

    /// <summary>
    /// Compares a read list with the instruments (<paramref name="apply"/> false changes nothing).
    /// Matched by the inventory number only. A new instrument takes everything of its line, its
    /// holder too. One already here takes the data and calibration of the line; who has it stays
    /// as Team Planner knows it, and so does its status, unless the list says lost, thrown away or
    /// out of service, or brings a newer calibration of one that is away for calibration.
    /// </summary>
    public async Task<InstrumentImportResult> ImportAsync(Actor actor, InstrumentSheet.ReadResult sheet, bool apply, CancellationToken ct)
    {
        var existing = await db.Instruments.Where(i => i.TenantId == actor.TenantId).ToListAsync(ct);
        var byKey = existing.ToDictionary(i => i.NumberKey);
        var names = await PeopleNamesAsync(actor.TenantId, ct);
        var people = names.GroupBy(n => Instruments.NameKey(n.Value)).Where(g => g.Key.Length > 0 && g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Key);
        var now = clock.GetUtcNow();
        var lines = new List<InstrumentImportLine>();
        var seen = new HashSet<string>();
        foreach (var line in sheet.Lines)
        {
            var key = Instruments.Key(line.Number);
            seen.Add(key);
            Guid? holderId = line.Holder.Length > 0 && people.TryGetValue(Instruments.NameKey(line.Holder), out var pid) ? pid : null;
            if (!byKey.TryGetValue(key, out var row))
            {
                lines.Add(new InstrumentImportLine(line.Row, line.Number, line.Name, InstrumentImportAction.New, [], line.Problems,
                    line.Holder.Length == 0 ? null : holderId is null ? line.Holder : names[holderId.Value], line.Holder.Length > 0 && holderId is null));
                if (!apply) continue;
                row = new Instrument { TenantId = actor.TenantId, Number = line.Number, NumberKey = key, Name = line.Name, CreatedAt = now };
                Fill(row, line);
                row.Status = line.Status;
                if (line.Status == InstrumentStatus.Ok && line.Holder.Length > 0)
                {
                    row.HolderPersonId = holderId;
                    row.HolderName = holderId is null ? Cut(line.Holder, Instruments.TextMax) : "";
                    row.TakenOn = line.TakenOn;
                }
                row.Location = line.Location.Length > 0 ? line.Location : line.Storage;
                row.UpdatedAt = now;
                db.Instruments.Add(row);
                byKey[key] = row;
                Event(row, InstrumentEventKind.Imported, actor.UserId, row.HolderPersonId is { } h ? names[h] : row.HolderName, $"line {line.Row}");
                continue;
            }

            var changed = Differences(row, line);
            var status = row.Status;
            if (line.Status is InstrumentStatus.Lost or InstrumentStatus.Retired or InstrumentStatus.OutOfService) status = line.Status;
            else if (row.Status == InstrumentStatus.AtCalibration && line.ValidUntil is { } v && (row.ValidUntil is null || v > row.ValidUntil)) status = InstrumentStatus.Ok;
            if (status != row.Status) changed.Add("status");
            lines.Add(new InstrumentImportLine(line.Row, line.Number, line.Name, changed.Count == 0 ? InstrumentImportAction.Same : InstrumentImportAction.Changed, changed, line.Problems, null, false));
            if (!apply || changed.Count == 0) continue;
            Fill(row, line);
            if (status != row.Status)
            {
                row.Status = status;
                if (status != InstrumentStatus.Ok)
                {
                    row.HolderPersonId = null;
                    row.HolderName = "";
                    row.TakenOn = null;
                }
                if (status != InstrumentStatus.AtCalibration)
                {
                    row.SentOn = null;
                    row.ExpectedBack = null;
                    row.Order = "";
                }
            }
            row.UpdatedAt = now;
            Event(row, InstrumentEventKind.Updated, actor.UserId, "", Cut(string.Join(", ", changed), 500));
        }
        var missing = existing.Where(i => !seen.Contains(i.NumberKey)).OrderBy(i => i.Number, Natural).Select(i => i.Number).ToList();
        if (apply)
        {
            audit.Record(AuditActions.FieldPlannerInstrumentsChanged, actor.TenantId, actor.UserId, "instrument list", null,
                new { imported = lines.Count(l => l.Action == InstrumentImportAction.New), changed = lines.Count(l => l.Action == InstrumentImportAction.Changed) });
            await db.SaveChangesAsync(ct);
        }
        return new InstrumentImportResult(lines, sheet.Skipped, missing, apply);
    }

    private static void Fill(Instrument row, InstrumentSheet.Line line)
    {
        row.Number = line.Number;
        row.Name = line.Name;
        row.Area = line.Area;
        row.Model = line.Model;
        row.Manufacturer = line.Manufacturer;
        row.Purpose = line.Purpose;
        row.Accuracy = line.Accuracy;
        row.Range = line.Range;
        row.Responsible = line.Responsible;
        row.CalibrationKind = line.CalibrationKind;
        row.CalibrationLab = line.CalibrationLab;
        row.CertificateNumber = line.CertificateNumber;
        row.IntervalMonths = line.IntervalMonths;
        row.LastCalibrated = line.LastCalibrated;
        row.ValidUntil = line.ValidUntil;
        row.Storage = line.Storage;
        row.Invoice = line.Invoice;
        row.Note = line.Note;
        row.SourceId = line.SourceId;
    }

    private static List<string> Differences(Instrument row, InstrumentSheet.Line line)
    {
        var list = new List<string>();
        void Check(string field, object? a, object? b) { if (!Equals(a, b)) list.Add(field); }
        Check("number", row.Number, line.Number);
        Check("name", row.Name, line.Name);
        Check("area", row.Area, line.Area);
        Check("model", row.Model, line.Model);
        Check("manufacturer", row.Manufacturer, line.Manufacturer);
        Check("purpose", row.Purpose, line.Purpose);
        Check("accuracy", row.Accuracy, line.Accuracy);
        Check("range", row.Range, line.Range);
        Check("responsible", row.Responsible, line.Responsible);
        Check("calibrationKind", row.CalibrationKind, line.CalibrationKind);
        Check("calibrationLab", row.CalibrationLab, line.CalibrationLab);
        Check("certificate", row.CertificateNumber, line.CertificateNumber);
        Check("interval", row.IntervalMonths, line.IntervalMonths);
        Check("lastCalibrated", row.LastCalibrated, line.LastCalibrated);
        Check("validUntil", row.ValidUntil, line.ValidUntil);
        Check("storage", row.Storage, line.Storage);
        Check("invoice", row.Invoice, line.Invoice);
        Check("note", row.Note, line.Note);
        return list;
    }
}

public enum InstrumentImportAction
{
    New,
    Changed,
    Same,
}

/// <param name="Holder">For a new instrument: who has it according to the list (the planned person's name when found).</param>
/// <param name="HolderUnknown">That name is no planned person; it is kept as a name.</param>
public sealed record InstrumentImportLine(int Row, string Number, string Name, InstrumentImportAction Action, IReadOnlyList<string> Changed,
    IReadOnlyList<string> Problems, string? Holder, bool HolderUnknown);

/// <param name="Skipped">Lines that were not taken, with the reason (no number, number twice in the list).</param>
/// <param name="Missing">Numbers of instruments that are here but not in the list; they stay as they are.</param>
public sealed record InstrumentImportResult(IReadOnlyList<InstrumentImportLine> Lines, IReadOnlyList<InstrumentSheet.Skip> Skipped, IReadOnlyList<string> Missing, bool Applied);

internal static class InstrumentModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<Instrument>(e =>
        {
            e.ToTable("Instruments", FieldPlannerModel.Schema);
            e.Property(x => x.Number).HasMaxLength(Instruments.NumberMax);
            e.Property(x => x.NumberKey).HasMaxLength(Instruments.NumberMax);
            foreach (var p in new[] { nameof(Instrument.Name), nameof(Instrument.Area), nameof(Instrument.Model), nameof(Instrument.Manufacturer), nameof(Instrument.Accuracy),
                nameof(Instrument.Range), nameof(Instrument.CalibrationLab), nameof(Instrument.CertificateNumber), nameof(Instrument.HolderName), nameof(Instrument.Storage),
                nameof(Instrument.Location), nameof(Instrument.Order), nameof(Instrument.Invoice) })
                e.Property(p).HasMaxLength(Instruments.TextMax);
            e.Property(x => x.Purpose).HasMaxLength(Instruments.LongTextMax);
            e.Property(x => x.Responsible).HasMaxLength(Instruments.LongTextMax);
            e.Property(x => x.Note).HasMaxLength(Instruments.LongTextMax);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CalibrationKind).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.TenantId, x.NumberKey }).IsUnique();
            e.HasIndex(x => x.HolderPersonId);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.HolderPersonId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<InstrumentEvent>(e =>
        {
            e.ToTable("InstrumentEvents", FieldPlannerModel.Schema);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Person).HasMaxLength(Instruments.TextMax);
            e.Property(x => x.Detail).HasMaxLength(500);
            e.HasIndex(x => new { x.InstrumentId, x.At });
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
