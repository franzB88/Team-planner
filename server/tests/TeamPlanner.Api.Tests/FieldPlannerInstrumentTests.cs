using TeamPlanner.Api.Data;
using TeamPlanner.Api.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using TeamPlanner.Api.Hosting;
using TeamPlanner.Api.Planner;
using TeamPlanner.Api.Tests.Infrastructure;

namespace TeamPlanner.Api.Tests;

/// <summary>How the SharePoint export of the instrument list is read (Franz, 2026-12-07). Pure rules, no database.</summary>
public sealed class InstrumentSheetTests
{
    [Theory]
    [InlineData("1 ano", 12)]
    [InlineData("1 ANO", 12)]
    [InlineData("1ANO", 12)]
    [InlineData("Anual", 12)]
    [InlineData("365", 12)]
    [InlineData("365 Dias", 12)]
    [InlineData("Anualmente", 12)]
    [InlineData("1", 12)]
    [InlineData("2 Anos", 24)]
    [InlineData("2anos", 24)]
    [InlineData("BIENAL", 24)]
    [InlineData("A CADA 3 ANOS", 36)]
    [InlineData("5 anos", 60)]
    [InlineData("6 meses", 6)]
    [InlineData("0", null)]
    [InlineData("Sem necessidade", null)]
    [InlineData("NUNCA CALIBRADO", null)]
    [InlineData(".", null)]
    [InlineData("", null)]
    [InlineData("sometimes", null)]
    public void Intervals_are_read_as_months(string text, int? months) => Assert.Equal(months, InstrumentSheet.Months(text));

    [Fact]
    public void Person_columns_become_first_and_last_name()
    {
        Assert.Equal(["Rafael Melo"], InstrumentSheet.People("Melo, Rafael;#16"));
        Assert.Equal(["Mauricio Moura"], InstrumentSheet.People("Mauricio Moura;#316"));
        Assert.Equal(["Kamila Silva", "Juliana Muniz-External"], InstrumentSheet.People("Silva, Kamila;#13;#Muniz-External, Juliana;#276"));
        Assert.Empty(InstrumentSheet.People(""));
    }

    [Fact]
    public void Names_and_numbers_compare_exactly_after_folding()
    {
        Assert.Equal("CTS0004", Instruments.Key(" cts - 0004 "));
        Assert.Equal(Instruments.Key("CTS - 0004"), Instruments.Key("cts 0004"));
        Assert.Equal(Instruments.Key("SGI 001"), Instruments.Key("SGI001"));
        Assert.NotEqual(Instruments.Key("SGI 001"), Instruments.Key("SGI 0010"));
        Assert.Equal("rafael melo", Instruments.NameKey("Melo, Rafael"));
        Assert.Equal("rafael melo", Instruments.NameKey("Rafael Melo"));
        Assert.Equal("bruno matos", Instruments.NameKey("Matos - External, Bruno"));
        Assert.Equal("joao conceicao", Instruments.NameKey("João Conceição"));
    }

    [Fact]
    public void Calibration_state_follows_the_training_steps()
    {
        var today = new DateOnly(2026, 12, 7);
        Assert.Equal(CalibrationState.NotRequired, Instruments.StateOn(CalibrationKind.NotRequired, null, today));
        Assert.Equal(CalibrationState.Missing, Instruments.StateOn(CalibrationKind.Traceable, null, today));
        Assert.Equal(CalibrationState.Valid, Instruments.StateOn(CalibrationKind.Traceable, today.AddMonths(3), today));
        Assert.Equal(CalibrationState.DueSoon, Instruments.StateOn(CalibrationKind.Accredited, today.AddDays(30), today));
        Assert.Equal(CalibrationState.Expired, Instruments.StateOn(CalibrationKind.Unknown, today.AddDays(-1), today));
    }

    [Fact]
    public void The_export_is_read_by_its_headings_and_doubled_numbers_are_left_out()
    {
        using var stream = new MemoryStream(InstrumentFixtures.Workbook(
            ["1", "Fábrica", "Paquímetro", "FAB-01", "Mitutoyo", "Labmess", "Medir", "0,02mm", "0-200mm", "Mitutoyo", "Rastreada RBC", "123", "1 ano", "2026-01-10", "", "Emprestado", "Silva, Kamila;#13", "Fábrica", "VW Anchieta", "Melo, Rafael;#16", "2026-11-26", "0", ""],
            ["2", "Fábrica", "Trena", "FAB-02", "", "0", "", "", "", "", "Sem necessidade de calibração", "0", "0", "", "", "Descartado", "", "Fábrica", "", "", "", "", ""],
            ["3", "Fábrica", "Torquímetro", "FAB-03", "", "", "", "", "", "", "Acreditada RBC", "", "sometimes", "", "2027-03-01", "Quebrado", "", "", "", "", "", "", ""],
            ["4", "Fábrica", "Nível", "FAB 04", "", "", "", "", "", "", "", "", "", "", "", "OK", "", "", "", "", "", "", ""],
            ["5", "Fábrica", "Nível 2", "fab-04", "", "", "", "", "", "", "", "", "", "", "", "OK", "", "", "", "", "", "", ""],
            ["6", "Fábrica", "Sem número", "", "", "", "", "", "", "", "", "", "", "", "", "OK", "", "", "", "", "", "", ""]));
        var read = InstrumentSheet.Read(stream);
        Assert.True(read.Succeeded, read.Error);
        var lines = read.Value!.Lines;
        Assert.Equal(["FAB-01", "FAB-02", "FAB-03"], lines.Select(l => l.Number));

        var first = lines[0];
        Assert.Equal(1, first.SourceId);
        Assert.Equal(CalibrationKind.Traceable, first.CalibrationKind);
        Assert.Equal(12, first.IntervalMonths);
        Assert.Equal(new DateOnly(2026, 1, 10), first.LastCalibrated);
        // No next date in the list: last calibration plus the interval.
        Assert.Equal(new DateOnly(2027, 1, 10), first.ValidUntil);
        Assert.Equal(InstrumentStatus.Ok, first.Status);
        Assert.Equal("Rafael Melo", first.Holder);
        Assert.Equal("Kamila Silva", first.Responsible);
        Assert.Equal(new DateOnly(2026, 11, 26), first.TakenOn);
        // "0" means nothing.
        Assert.Equal("", first.Invoice);
        Assert.Empty(first.Problems);

        Assert.Equal(InstrumentStatus.Retired, lines[1].Status);
        Assert.Equal(CalibrationKind.NotRequired, lines[1].CalibrationKind);
        Assert.Equal("", lines[1].CalibrationLab);

        // What does not fit is said on the line, never guessed.
        Assert.Equal(2, lines[2].Problems.Count);
        Assert.Equal(InstrumentStatus.Ok, lines[2].Status);

        var skipped = read.Value.Skipped;
        Assert.Equal([5, 6, 7], skipped.Select(s => s.Row));
        Assert.Equal("no number", skipped[2].Reason);
    }

    [Fact]
    public void The_export_has_the_columns_of_the_SharePoint_list_and_reads_back_the_same()
    {
        var view = new InstrumentView(Guid.NewGuid(), "CTS - 0004", "Calibrador de Processo", "Dürr CTS Brazil", "Fluke 787B", "Fluke", "Medição", "0,1%", "0-30 V",
            "Silva, Kamila", CalibrationKind.Accredited, "Socintec", "3485/23", 24, new DateOnly(2025, 7, 13), new DateOnly(2027, 7, 13), CalibrationState.Valid, 100,
            InstrumentStatus.Ok, Guid.NewGuid(), "Rafael Melo", new DateOnly(2026, 11, 2), "CTSE 2", "VW Anchieta", null, null, "", "52997", "", 6);
        using var stream = new MemoryStream(InstrumentSheet.Export([view]));
        using (var workbook = new XLWorkbook(stream))
        {
            var sheet = workbook.Worksheet(1);
            Assert.Equal("N° Identificação", sheet.Cell(1, 4).GetString());
            Assert.Equal("Emprestado", sheet.Cell(2, 16).GetString());
            Assert.Equal("2 anos", sheet.Cell(2, 13).GetString());
        }
        stream.Position = 0;
        var line = Assert.Single(InstrumentSheet.Read(stream).Value!.Lines);
        Assert.Equal((6, "CTS - 0004", CalibrationKind.Accredited, 24, new DateOnly(2027, 7, 13), InstrumentStatus.Ok, "Rafael Melo", "Kamila Silva"),
            (line.SourceId!.Value, line.Number, line.CalibrationKind, line.IntervalMonths!.Value, line.ValidUntil!.Value, line.Status, line.Holder, line.Responsible));
        Assert.Empty(line.Problems);
    }

    [Fact]
    public void A_workbook_without_a_number_column_is_refused()
    {
        using var workbook = new XLWorkbook();
        workbook.AddWorksheet("query").Cell(1, 1).Value = "Title";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        Assert.Equal(InstrumentErrors.NoNumberColumn, InstrumentSheet.Read(stream).Error);
        Assert.Equal(InstrumentErrors.NotAWorkbook, InstrumentSheet.Read(new MemoryStream([1, 2, 3])).Error);
    }
}

internal static class InstrumentFixtures
{
    public static readonly string[] Headings =
    [
        "ID", "Área", "Title", "N° Identificação", "Modelo", "Local de Calibração", "Função", "Precisão", "Range", "Fornecedor da Ferramenta", "Tipo de Calibração",
        "N° Certificado", "Frequência de Calibração", "Data da Ultima Calibração", "Data da Próxima Calibração", "Status", "Aprovado por :", "Local de armazenamento",
        "Localização atual", "Em uso por:", "Data de saída ", "Nota fiscal de transporte ", "Observação",
    ];

    /// <summary>A workbook shaped like the SharePoint export; dates given as yyyy-MM-dd become real dates.</summary>
    public static byte[] Workbook(params string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("query");
        for (var c = 0; c < Headings.Length; c++) sheet.Cell(1, c + 1).Value = Headings[c];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
            {
                var text = rows[r][c];
                var cell = sheet.Cell(r + 2, c + 1);
                if (text.Length == 10 && DateTime.TryParseExact(text, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var day)) cell.Value = day;
                else if (c == 0 && int.TryParse(text, out var n)) cell.Value = n;
                else cell.Value = text;
            }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}

/// <summary>Measuring instruments through the HTTP API against a real SQL Server.</summary>
[Collection(ApiCollection.Name)]
public sealed class FieldPlannerInstrumentFlowTests(TeamPlannerApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly Dictionary<string, string?> SwitchedOn = new() { ["FieldPlanner:Enabled"] = "true" };

    private sealed record IdBody(Guid Id);

    private Task<HttpClient> SignInAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string email, string password) => api.SignInAsync(email, factory);

    private static async Task<string> CodeOfAsync(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<ApiError>(Json))!.Code;

    private static ByteArrayContent File(byte[] bytes) => new(bytes) { Headers = { ContentType = new("application/octet-stream") } };

    [Fact]
    public async Task The_list_is_imported_people_take_and_return_by_number_and_several_go_to_calibration()
    {
        var (_, leadEmail, leadPassword) = await api.NewUserAsync();
        var (_, memberEmail, memberPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        using var master = await SignInAsync(factory, TeamPlannerApiFixture.AdminEmail, TeamPlannerApiFixture.AdminPassword);
        using var lead = await SignInAsync(factory, leadEmail, leadPassword);
        using var member = await SignInAsync(factory, memberEmail, memberPassword);
        var leadId = (await lead.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var memberId = (await member.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var departmentId = await api.OpTasks.DepartmentAsync("Tools " + Guid.NewGuid().ToString("N")[..6], leadId);
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{departmentId}", new { active = true })).EnsureSuccessStatusCode();
        var department = $"/api/fieldplanner/departments/{departmentId}";
        var memberPerson = (await (await lead.PostAsJsonAsync($"{department}/team", new { userId = memberId })).Content.ReadFromJsonAsync<TeamMemberView>(Json))!;
        // Somebody without access whose name the list uses, written the SharePoint way.
        var last = "Tester" + Guid.NewGuid().ToString("N")[..6];
        var noAccess = (await (await lead.PostAsJsonAsync($"{department}/team", new { name = $"Rafael {last}", @internal = true })).Content.ReadFromJsonAsync<TeamMemberView>(Json))!;

        var p = Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var file = InstrumentFixtures.Workbook(
            ["1", "Comissionamento", "Multímetro", $"T{p} 01", "Fluke 87V", "Labmess", "", "", "", "Fluke", "Rastreada RBC", "C1", "1 ano", "", "2099-01-01", "Emprestado", "", "Armário P1", "VW", $"{last}, Rafael;#16", "", "", ""],
            ["2", "Comissionamento", "Termômetro", $"T{p} 02", "", "", "", "", "", "", "Rastreada RBC", "", "1 ano", "", "2099-01-01", "OK", "", "Armário P1", "", "", "", "", ""],
            ["3", "Comissionamento", "Detector", $"T{p} 03", "", "", "", "", "", "", "Acreditada RBC", "", "1 ano", "", "2020-01-01", "OK", "", "Armário P1", "", "Somebody, Unknown;#9", "", "", ""]);

        // Only the master admin imports; the first call shows what would happen and changes nothing.
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PostAsync("/api/fieldplanner/instruments/import", File(file))).StatusCode);
        var preview = (await (await master.PostAsync("/api/fieldplanner/instruments/import", File(file))).Content.ReadFromJsonAsync<InstrumentImportResult>(Json))!;
        Assert.False(preview.Applied);
        Assert.All(preview.Lines, l => Assert.Equal(InstrumentImportAction.New, l.Action));
        Assert.Equal($"Rafael {last}", preview.Lines[0].Holder);
        Assert.False(preview.Lines[0].HolderUnknown);
        Assert.True(preview.Lines[2].HolderUnknown);
        Assert.DoesNotContain((await member.GetFromJsonAsync<InstrumentList>("/api/fieldplanner/instruments", Json))!.Instruments, i => i.Number.StartsWith($"T{p}", StringComparison.Ordinal));
        (await master.PostAsync("/api/fieldplanner/instruments/import?apply=true", File(file))).EnsureSuccessStatusCode();

        var list = (await member.GetFromJsonAsync<InstrumentList>("/api/fieldplanner/instruments", Json))!;
        Assert.False(list.CanManage);
        Assert.Equal(memberPerson.PersonId, list.MyPersonId);
        var mine = list.Instruments.Where(i => i.Number.StartsWith($"T{p}", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, mine.Count);
        Assert.Equal(noAccess.PersonId, mine[0].HolderPersonId);
        Assert.Equal(CalibrationState.Expired, mine[2].Calibration);
        Assert.Equal("Unknown Somebody", mine[2].Holder);

        // Take by typing the number, however it is spaced; an expired one cannot be taken.
        (await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"t{p}02" })).EnsureSuccessStatusCode();
        Assert.Equal(InstrumentErrors.CalibrationExpired, await CodeOfAsync(await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"T{p} 03" })));
        Assert.Equal(InstrumentErrors.NotFound, await CodeOfAsync(await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"T{p} 99" })));
        // Taking it from a colleague is allowed and written down; booking for somebody else is for managers.
        Assert.Equal(InstrumentErrors.PersonNotFound, await CodeOfAsync(await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"T{p} 02", personId = noAccess.PersonId })));
        (await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"T{p} 01", location = "Site" })).EnsureSuccessStatusCode();
        var detail = (await member.GetFromJsonAsync<InstrumentDetail>($"/api/fieldplanner/instruments/{mine[0].Id}", Json))!;
        Assert.Equal(memberPerson.PersonId, detail.Instrument.HolderPersonId);
        Assert.Equal("Site", detail.Instrument.Location);
        Assert.Contains($"Rafael {last}", detail.History[0].Detail, StringComparison.Ordinal);

        // Return puts it in its storage place.
        (await member.PostAsJsonAsync("/api/fieldplanner/instruments/return", new { number = $"T{p} 02" })).EnsureSuccessStatusCode();
        // Returning one that nobody has puts it elsewhere ("other", with where), or back to its storage.
        (await member.PostAsJsonAsync("/api/fieldplanner/instruments/return", new { number = $"T{p} 02", location = "Container site" })).EnsureSuccessStatusCode();
        (await member.PostAsJsonAsync("/api/fieldplanner/instruments/return", new { number = $"T{p} 02" })).EnsureSuccessStatusCode();
        var two = (await member.GetFromJsonAsync<InstrumentDetail>($"/api/fieldplanner/instruments/{mine[1].Id}", Json))!.Instrument;
        Assert.Null(two.HolderPersonId);
        Assert.Equal("Armário P1", two.Location);

        // Several go to calibration at once: managers only; they leave whoever had them.
        var send = new { ids = new[] { mine[0].Id, mine[2].Id }, lab = "Labmess", expectedBack = new DateOnly(2099, 1, 1), order = "PO 1" };
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync("/api/fieldplanner/instruments/calibration", send)).StatusCode);
        (await lead.PostAsJsonAsync("/api/fieldplanner/instruments/calibration", send)).EnsureSuccessStatusCode();
        var away = (await lead.GetFromJsonAsync<InstrumentList>("/api/fieldplanner/instruments", Json))!.Instruments.Single(i => i.Id == mine[0].Id);
        Assert.Equal(InstrumentStatus.AtCalibration, away.Status);
        Assert.Null(away.HolderPersonId);
        Assert.Equal("PO 1", away.Order);
        Assert.Equal(InstrumentErrors.NotAvailable, await CodeOfAsync(await member.PostAsJsonAsync("/api/fieldplanner/instruments/take", new { number = $"T{p} 01" })));
        Assert.Equal(InstrumentErrors.NotLent, await CodeOfAsync(await member.PostAsJsonAsync("/api/fieldplanner/instruments/return", new { number = $"T{p} 01" })));

        // Back from calibration: valid again for the interval.
        (await lead.PostAsJsonAsync($"/api/fieldplanner/instruments/{mine[2].Id}/calibrated", new { certificateNumber = "C9" })).EnsureSuccessStatusCode();
        var back = (await lead.GetFromJsonAsync<InstrumentDetail>($"/api/fieldplanner/instruments/{mine[2].Id}", Json))!.Instrument;
        Assert.Equal(InstrumentStatus.Ok, back.Status);
        Assert.Equal(CalibrationState.Valid, back.Calibration);
        Assert.Equal("C9", back.CertificateNumber);

        // A later import changes the data, never who has it; the one away for calibration stays away.
        var again = InstrumentFixtures.Workbook(
            ["1", "Comissionamento", "Multímetro digital", $"T{p} 01", "Fluke 87V", "Labmess", "", "", "", "Fluke", "Rastreada RBC", "C1", "1 ano", "", "2099-01-01", "OK", "", "Armário P1", "", "", "", "", ""],
            ["2", "Comissionamento", "Termômetro", $"T{p} 02", "", "", "", "", "", "", "Rastreada RBC", "", "1 ano", "", "2099-01-01", "Furtado / Perdido", "", "Armário P1", "", "", "", "", ""]);
        var second = (await (await master.PostAsync("/api/fieldplanner/instruments/import?apply=true", File(again))).Content.ReadFromJsonAsync<InstrumentImportResult>(Json))!;
        Assert.Equal(["name"], second.Lines[0].Changed);
        Assert.Contains("status", second.Lines[1].Changed);
        Assert.Contains($"T{p} 03", second.Missing);
        var after = (await lead.GetFromJsonAsync<InstrumentList>("/api/fieldplanner/instruments", Json))!.Instruments;
        Assert.Equal("Multímetro digital", after.Single(i => i.Id == mine[0].Id).Name);
        Assert.Equal(InstrumentStatus.AtCalibration, after.Single(i => i.Id == mine[0].Id).Status);
        Assert.Equal(InstrumentStatus.Lost, after.Single(i => i.Id == mine[1].Id).Status);
        Assert.Equal(InstrumentStatus.Ok, after.Single(i => i.Id == mine[2].Id).Status);

        // Managers add and change instruments; numbers stay unique.
        var input = new { number = $"T{p}-04", name = "Trena", calibrationKind = "NotRequired", status = "Ok", storage = "Armário P1" };
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync("/api/fieldplanner/instruments", input)).StatusCode);
        (await lead.PostAsJsonAsync("/api/fieldplanner/instruments", input)).EnsureSuccessStatusCode();
        Assert.Equal(InstrumentErrors.NumberExists, await CodeOfAsync(await lead.PostAsJsonAsync("/api/fieldplanner/instruments", input with { number = $"t{p} 04" })));

        // Master admins delete several at once, with their history; leads may not.
        var gone = new { ids = new[] { mine[0].Id, mine[1].Id } };
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PostAsJsonAsync("/api/fieldplanner/instruments/delete", gone)).StatusCode);
        Assert.Equal(InstrumentErrors.NothingChosen, await CodeOfAsync(await master.PostAsJsonAsync("/api/fieldplanner/instruments/delete", new { ids = Array.Empty<Guid>() })));
        (await master.PostAsJsonAsync("/api/fieldplanner/instruments/delete", gone)).EnsureSuccessStatusCode();
        var left = (await lead.GetFromJsonAsync<InstrumentList>("/api/fieldplanner/instruments", Json))!.Instruments;
        Assert.DoesNotContain(left, i => i.Id == mine[0].Id || i.Id == mine[1].Id);
        Assert.Contains(left, i => i.Id == mine[2].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await lead.GetAsync($"/api/fieldplanner/instruments/{mine[0].Id}")).StatusCode);
        Assert.Equal(InstrumentErrors.NotFound, await CodeOfAsync(await master.PostAsJsonAsync("/api/fieldplanner/instruments/delete", gone)));
    }
}
