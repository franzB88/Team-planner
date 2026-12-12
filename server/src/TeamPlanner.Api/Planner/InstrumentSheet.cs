using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// Reads the list of measuring instruments as SharePoint exports it to Excel ("Controle de
/// Instrumentos de Medição", Franz, 2026-12-07). Columns are found by their heading in the first
/// rows, Portuguese as in the list, English as a second name. What a cell says is mapped to the
/// app's values by the fixed tables below; whatever does not fit is reported on the line, never guessed.
/// </summary>
public static partial class InstrumentSheet
{
    public const int MaxBytes = 20 * 1024 * 1024;
    public const int MaxRows = 5000;

    public enum Column { SourceId, Area, Name, Number, Model, CalibrationLab, Purpose, Accuracy, Range, Manufacturer, CalibrationKind, Certificate, Interval, LastCalibrated, ValidUntil, Status, Responsible, Storage, Location, Holder, TakenOn, Invoice, Note }

    // Headings, folded (lower case, no accents, single spaces, without a trailing colon).
    private static readonly Dictionary<string, Column> Headings = new()
    {
        ["id"] = Column.SourceId,
        ["area"] = Column.Area,
        ["title"] = Column.Name,
        ["titulo"] = Column.Name,
        ["name"] = Column.Name,
        ["n° identificacao"] = Column.Number,
        ["nº identificacao"] = Column.Number,
        ["no identificacao"] = Column.Number,
        ["n identificacao"] = Column.Number,
        ["numero de identificacao"] = Column.Number,
        ["identificacao"] = Column.Number,
        ["number"] = Column.Number,
        ["inventory number"] = Column.Number,
        ["modelo"] = Column.Model,
        ["model"] = Column.Model,
        ["local de calibracao"] = Column.CalibrationLab,
        ["calibration lab"] = Column.CalibrationLab,
        ["funcao"] = Column.Purpose,
        ["purpose"] = Column.Purpose,
        ["precisao"] = Column.Accuracy,
        ["accuracy"] = Column.Accuracy,
        ["range"] = Column.Range,
        ["faixa"] = Column.Range,
        ["fornecedor da ferramenta"] = Column.Manufacturer,
        ["fabricante"] = Column.Manufacturer,
        ["manufacturer"] = Column.Manufacturer,
        ["tipo de calibracao"] = Column.CalibrationKind,
        ["calibration kind"] = Column.CalibrationKind,
        ["n° certificado"] = Column.Certificate,
        ["nº certificado"] = Column.Certificate,
        ["no certificado"] = Column.Certificate,
        ["certificate"] = Column.Certificate,
        ["frequencia de calibracao"] = Column.Interval,
        ["interval"] = Column.Interval,
        ["data da ultima calibracao"] = Column.LastCalibrated,
        ["last calibrated"] = Column.LastCalibrated,
        ["data da proxima calibracao"] = Column.ValidUntil,
        ["valid until"] = Column.ValidUntil,
        ["status"] = Column.Status,
        ["aprovado por"] = Column.Responsible,
        ["responsible"] = Column.Responsible,
        ["local de armazenamento"] = Column.Storage,
        ["storage"] = Column.Storage,
        ["localizacao atual"] = Column.Location,
        ["location"] = Column.Location,
        ["em uso por"] = Column.Holder,
        ["holder"] = Column.Holder,
        ["data de saida"] = Column.TakenOn,
        ["taken on"] = Column.TakenOn,
        ["nota fiscal de transporte"] = Column.Invoice,
        ["nota fiscal"] = Column.Invoice,
        ["invoice"] = Column.Invoice,
        ["observacao"] = Column.Note,
        ["note"] = Column.Note,
    };

    // The Status column of the list.
    private static readonly Dictionary<string, InstrumentStatus> Statuses = new()
    {
        ["ok"] = InstrumentStatus.Ok,
        ["emprestado"] = InstrumentStatus.Ok,
        ["ferramenta"] = InstrumentStatus.Ok,
        ["em calibracao / manutencao"] = InstrumentStatus.AtCalibration,
        ["em calibracao"] = InstrumentStatus.AtCalibration,
        ["em validacao"] = InstrumentStatus.AtCalibration,
        ["vencido / indisponivel"] = InstrumentStatus.OutOfService,
        ["recusado"] = InstrumentStatus.OutOfService,
        ["furtado / perdido"] = InstrumentStatus.Lost,
        ["descartado"] = InstrumentStatus.Retired,
        ["atcalibration"] = InstrumentStatus.AtCalibration,
        ["outofservice"] = InstrumentStatus.OutOfService,
        ["lost"] = InstrumentStatus.Lost,
        ["retired"] = InstrumentStatus.Retired,
    };

    // What the list writes into a cell that says "nothing".
    private static readonly HashSet<string> Nothing = ["0", ".", "-", "na", "n/a", "n.a.", "nao se aplica", "sem necessidade", "sem necessidade de calibracao", "nunca calibrado"];

    public sealed record Line(
        int Row, int? SourceId, string Number, string Name, string Area, string Model, string Manufacturer, string Purpose, string Accuracy, string Range, string Responsible,
        CalibrationKind CalibrationKind, string CalibrationLab, string CertificateNumber, int? IntervalMonths, DateOnly? LastCalibrated, DateOnly? ValidUntil,
        InstrumentStatus Status, string Holder, DateOnly? TakenOn, string Storage, string Location, string Invoice, string Note, IReadOnlyList<string> Problems);

    public sealed record Skip(int Row, string Number, string Reason);

    public sealed record ReadResult(IReadOnlyList<Line> Lines, IReadOnlyList<Skip> Skipped);

    public static Outcome<ReadResult> Read(Stream stream)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Outcome<ReadResult>.Fail(InstrumentErrors.NotAWorkbook);
        }
        using (workbook)
        {
            foreach (var sheet in workbook.Worksheets)
            {
                var result = Read(sheet);
                if (result is not null) return result.Value;
            }
            return Outcome<ReadResult>.Fail(InstrumentErrors.NoNumberColumn);
        }
    }

    // Null: the sheet has no number column.
    private static Outcome<ReadResult>? Read(IXLWorksheet sheet)
    {
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 0, 80);
        var header = 0;
        var columns = new Dictionary<Column, int>();
        for (var r = 1; r <= Math.Min(lastRow, 10) && header == 0; r++)
        {
            var found = new Dictionary<Column, int>();
            for (var c = 1; c <= lastColumn; c++)
                if (Headings.TryGetValue(Instruments.Fold(Text(sheet.Cell(r, c))).TrimEnd(':', ' '), out var column)) found.TryAdd(column, c);
            if (found.ContainsKey(Column.Number))
            {
                header = r;
                columns = found;
            }
        }
        if (header == 0) return null;
        if (lastRow - header > MaxRows) return Outcome<ReadResult>.Fail(InstrumentErrors.TooManyRows);

        var lines = new List<Line>();
        var skipped = new List<Skip>();
        for (var r = header + 1; r <= lastRow; r++)
        {
            IXLCell? Cell(Column column) => columns.TryGetValue(column, out var c) ? sheet.Cell(r, c) : null;
            string Get(Column column, int max = Instruments.TextMax) => Cut(Value(Cell(column) is { } cell ? Text(cell) : ""), max);
            var problems = new List<string>();
            var number = Cut(Cell(Column.Number) is { } n ? Text(n) : "", Instruments.NumberMax);
            var name = Get(Column.Name);
            if (Instruments.Key(number).Length == 0)
            {
                if (name.Length > 0) skipped.Add(new Skip(r, "", "no number"));
                continue;
            }
            if (name.Length == 0) name = number;

            var statusText = Instruments.Fold(Cell(Column.Status) is { } s ? Text(s) : "");
            var status = InstrumentStatus.Ok;
            if (statusText.Length > 0 && !Statuses.TryGetValue(statusText, out status))
            {
                status = InstrumentStatus.Ok;
                problems.Add($"status \"{Text(Cell(Column.Status)!)}\" unknown, taken as OK");
            }
            var kindText = Instruments.Fold(Cell(Column.CalibrationKind) is { } k ? Text(k) : "");
            var kind = kindText switch
            {
                "" => CalibrationKind.Unknown,
                _ when kindText.StartsWith("acreditada", StringComparison.Ordinal) || kindText == "accredited" => CalibrationKind.Accredited,
                _ when kindText.StartsWith("rastreada", StringComparison.Ordinal) || kindText == "traceable" => CalibrationKind.Traceable,
                _ when kindText.StartsWith("sem necessidade", StringComparison.Ordinal) || kindText == "notrequired" || kindText == "not required" => CalibrationKind.NotRequired,
                _ => CalibrationKind.Unknown,
            };
            if (kind == CalibrationKind.Unknown && kindText.Length > 0) problems.Add($"calibration kind \"{Text(Cell(Column.CalibrationKind)!)}\" unknown");
            var intervalText = Cell(Column.Interval) is { } i ? Text(i) : "";
            var interval = Months(intervalText);
            if (interval is null && Value(intervalText).Length > 0 && kind != CalibrationKind.NotRequired) problems.Add($"interval \"{intervalText}\" not understood");
            var last = Day(Cell(Column.LastCalibrated));
            var until = Day(Cell(Column.ValidUntil));
            if (until is null && last is { } l && interval is { } m && kind != CalibrationKind.NotRequired) until = l.AddMonths(m);

            int? sourceId = Cell(Column.SourceId) is { } idCell && int.TryParse(Text(idCell), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sid) ? sid : null;
            var holders = People(Cell(Column.Holder) is { } h ? Text(h) : "");
            lines.Add(new Line(r, sourceId, number, name, Get(Column.Area), Get(Column.Model), Get(Column.Manufacturer), Get(Column.Purpose, Instruments.LongTextMax),
                Get(Column.Accuracy), Get(Column.Range), Cut(string.Join("; ", People(Cell(Column.Responsible) is { } p ? Text(p) : "")), Instruments.LongTextMax),
                kind, Get(Column.CalibrationLab), Get(Column.Certificate), interval, last, until, status,
                Cut(holders.FirstOrDefault() ?? "", Instruments.TextMax), Day(Cell(Column.TakenOn)), Get(Column.Storage), Get(Column.Location),
                Get(Column.Invoice), Get(Column.Note, Instruments.LongTextMax), problems));
        }

        // A number twice in the list: neither line is taken, a person puts it right in the list (exact numbers only).
        var twice = lines.GroupBy(l => Instruments.Key(l.Number)).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
        foreach (var line in twice) skipped.Add(new Skip(line.Row, line.Number, "number twice in the list"));
        var taken = lines.Except(twice).ToList();
        return Outcome<ReadResult>.Ok(new ReadResult(taken, [.. skipped.OrderBy(s => s.Row)]));
    }

    /// <summary>The value the SharePoint list uses for a status; "Emprestado" for an instrument that is with somebody.</summary>
    public static string StatusText(InstrumentStatus status, bool lent) => status switch
    {
        InstrumentStatus.Ok => lent ? "Emprestado" : "OK",
        InstrumentStatus.AtCalibration => "Em calibração / manutenção",
        InstrumentStatus.OutOfService => "Vencido / Indisponível",
        InstrumentStatus.Lost => "Furtado / Perdido",
        _ => "Descartado",
    };

    private static string KindText(CalibrationKind kind) => kind switch
    {
        CalibrationKind.Accredited => "Acreditada RBC",
        CalibrationKind.Traceable => "Rastreada RBC",
        CalibrationKind.NotRequired => "Sem necessidade de calibração",
        _ => "",
    };

    private static string IntervalText(int? months) => months switch
    {
        null => "",
        12 => "1 ano",
        { } m when m % 12 == 0 => $"{m / 12} anos",
        { } m => $"{m} meses",
    };

    /// <summary>
    /// The instruments as a workbook with the columns of the SharePoint list, so that the list can
    /// be brought up to date from Team Planner every few months (Franz, 2026-12-07: "im sharepoint
    /// nur ab und zu"). "ID" is the line of the SharePoint list an instrument came from; empty for
    /// one added in Team Planner. It is read back by <see cref="Read(Stream)"/> as it is.
    /// </summary>
    public static byte[] Export(IEnumerable<InstrumentView> instruments)
    {
        string[] headings =
        [
            "ID", "Área", "Title", "N° Identificação", "Modelo", "Local de Calibração", "Função", "Precisão", "Range", "Fornecedor da Ferramenta", "Tipo de Calibração",
            "N° Certificado", "Frequência de Calibração", "Data da Ultima Calibração", "Data da Próxima Calibração", "Status", "Aprovado por :", "Local de armazenamento",
            "Localização atual", "Em uso por:", "Data de saída", "Nota fiscal de transporte", "Observação",
        ];
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("query");
        for (var c = 0; c < headings.Length; c++) sheet.Cell(1, c + 1).Value = headings[c];
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        var r = 2;
        foreach (var i in instruments)
        {
            void Set(int column, string text) { if (text.Length > 0) sheet.Cell(r, column).SetValue(text); }
            void Date(int column, DateOnly? day)
            {
                if (day is not { } d) return;
                sheet.Cell(r, column).Value = d.ToDateTime(TimeOnly.MinValue);
                sheet.Cell(r, column).Style.DateFormat.Format = "dd/MM/yyyy";
            }
            if (i.SourceId is { } id) sheet.Cell(r, 1).Value = id;
            Set(2, i.Area);
            Set(3, i.Name);
            Set(4, i.Number);
            Set(5, i.Model);
            Set(6, i.CalibrationLab);
            Set(7, i.Purpose);
            Set(8, i.Accuracy);
            Set(9, i.Range);
            Set(10, i.Manufacturer);
            Set(11, KindText(i.CalibrationKind));
            Set(12, i.CertificateNumber);
            Set(13, IntervalText(i.IntervalMonths));
            Date(14, i.LastCalibrated);
            Date(15, i.ValidUntil);
            Set(16, StatusText(i.Status, i.Holder.Length > 0));
            Set(17, i.Responsible);
            Set(18, i.Storage);
            Set(19, i.Location);
            Set(20, i.Holder);
            Date(21, i.Holder.Length > 0 ? i.TakenOn : null);
            Set(22, i.Invoice);
            Set(23, i.Note);
            r++;
        }
        int[] widths = [6, 18, 30, 16, 22, 18, 30, 14, 14, 18, 18, 14, 12, 14, 14, 20, 30, 24, 24, 24, 12, 14, 30];
        for (var c = 0; c < widths.Length; c++) sheet.Column(c + 1).Width = widths[c];
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Cut(string text, int max) => text.Length > max ? text[..max].TrimEnd() : text;

    private static string Text(IXLCell cell)
    {
        var value = cell.Value;
        if (value.IsDateTime) return value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (value.IsNumber) return value.GetNumber().ToString(CultureInfo.InvariantCulture);
        return (value.IsText ? value.GetText() : cell.GetFormattedString()).Replace('\n', ' ').Replace('\r', ' ').Trim();
    }

    /// <summary>A cell that says "nothing" ("0", "N/A", ".") is empty.</summary>
    private static string Value(string text) => Nothing.Contains(Instruments.Fold(text)) ? "" : text.Trim();

    private static DateOnly? Day(IXLCell? cell)
    {
        if (cell is null) return null;
        var value = cell.Value;
        if (value.IsDateTime) return DateOnly.FromDateTime(value.GetDateTime());
        if (value.IsNumber && value.GetNumber() is > 20000 and < 80000) return DateOnly.FromDateTime(DateTime.FromOADate(value.GetNumber()));
        var text = Text(cell);
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd.MM.yyyy"];
        return DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>"1 ano", "ANUAL", "Anualmente", "2 Anos", "BIENAL", "A CADA 3 ANOS", "365", "365 Dias", "1" as months; null for "0", "Sem necessidade" and anything else.</summary>
    public static int? Months(string text)
    {
        var t = Instruments.Fold(text);
        if (t.Length == 0 || Nothing.Contains(t)) return null;
        if (t is "anual" or "anualmente" or "annual" or "yearly" or "365") return 12;
        if (t is "bienal" or "biennial") return 24;
        if (YearsPattern().Match(t) is { Success: true } y) return int.Parse(y.Groups[1].Value, CultureInfo.InvariantCulture) * 12;
        if (MonthsPattern().Match(t) is { Success: true } m) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (DaysPattern().Match(t) is { Success: true } d && int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) is >= 28 and <= 3660 and var days)
            return (int)Math.Round(days / 30.4);
        if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 10) return n * 12;
        return null;
    }

    [GeneratedRegex(@"^(?:a cada )?(\d{1,2}) ?(?:anos?|years?)$")]
    private static partial Regex YearsPattern();

    [GeneratedRegex(@"^(?:a cada )?(\d{2,4}) ?(?:dias|days)$")]
    private static partial Regex DaysPattern();

    [GeneratedRegex(@"^(?:a cada )?(\d{1,3}) ?(?:mes|meses|months?)$")]
    private static partial Regex MonthsPattern();

    /// <summary>
    /// People in a SharePoint person column ("Melo, Rafael;#16;#Silva, Kamila;#13" or "Mauricio Moura;#316"),
    /// each as "First Last" ("Rafael Melo").
    /// </summary>
    public static List<string> People(string text)
    {
        var parts = text.Split(";#", StringSplitOptions.TrimEntries);
        var names = new List<string>();
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.All(char.IsDigit)) continue;
            var comma = part.IndexOf(',');
            var name = comma > 0 ? $"{part[(comma + 1)..].Trim()} {part[..comma].Trim()}" : part;
            names.Add(string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
        return names;
    }
}
