using ClosedXML.Excel;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// The schedule and the utilisation plan of a department as Excel workbooks for its lead
/// (Franz, 2026-12-02). Headers and values are English, like the other exports; text typed by
/// users is stored as text, never as a formula. No travel data and no cost rates.
/// </summary>
public static class PlannerWorkbook
{
    private static string KindText(AssignmentKind kind) => kind.ToString();

    /// <summary>
    /// Two sheets: "Assignments", one row per position, and "Weeks", one row per person with the
    /// planned days of every week of the window (work by its share, vacation and training included).
    /// </summary>
    public static byte[] Schedule(ScheduleResponse plan)
    {
        using var workbook = new XLWorkbook();
        var people = plan.People.ToDictionary(p => p.PersonId);
        var projects = plan.Projects.ToDictionary(p => p.Id);
        var centers = plan.CostCenters.ToDictionary(c => c.Id);
        var wbs = plan.WbsElements.ToDictionary(w => w.Id);

        var list = workbook.AddWorksheet("Assignments");
        string[] headers = ["Person", "Company", "Internal or external", "Kind", "Project or cost center", "Name", "WBS element", "Function code", "First day",
            "Last day", "Days per week", "Working days", "Note", "Planned by"];
        for (var c = 0; c < headers.Length; c++) list.Cell(1, c + 1).Value = headers[c];
        list.Row(1).Style.Font.Bold = true;
        var ordered = plan.Assignments
            .OrderBy(a => a.PersonId is { } id && people.TryGetValue(id, out var p) ? (p.Internal ? 0 : 1) : 2)
            .ThenBy(a => a.PersonId is { } id && people.TryGetValue(id, out var p) ? p.Name : "", StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(a => a.FirstDay).ToList();
        for (var r = 0; r < ordered.Count; r++)
        {
            var a = ordered[r];
            var person = a.PersonId is { } id ? people.GetValueOrDefault(id) : null;
            var row = list.Row(r + 2);
            row.Cell(1).Value = person?.Name ?? "(open position)";
            row.Cell(2).Value = person?.Company ?? "";
            row.Cell(3).Value = person is null ? "" : person.Internal ? "Internal" : "External";
            row.Cell(4).Value = KindText(a.Kind);
            row.Cell(5).Value = a.Label;
            row.Cell(6).Value = a.ProjectId is { } projectId && projects.TryGetValue(projectId, out var project) ? project.Name
                : a.CostCenterId is { } centerId && centers.TryGetValue(centerId, out var center) ? center.Name : "";
            row.Cell(7).Value = a.WbsElementId is { } wbsId && wbs.TryGetValue(wbsId, out var element) ? element.Code : "";
            row.Cell(8).Value = a.Code;
            row.Cell(9).Value = a.FirstDay.ToDateTime(TimeOnly.MinValue);
            row.Cell(10).Value = a.LastDay.ToDateTime(TimeOnly.MinValue);
            row.Cell(11).Value = a.DaysPerWeek;
            row.Cell(12).Value = Planning.WorkDays(a.FirstDay, a.LastDay, a.DaysPerWeek, a.FirstDay, a.LastDay);
            row.Cell(13).Value = a.Note;
            row.Cell(14).Value = a.Department ?? plan.DepartmentName;
        }
        list.Range(2, 9, Math.Max(ordered.Count, 1) + 1, 10).Style.DateFormat.Format = "yyyy-mm-dd";
        list.SheetView.FreezeRows(1);
        list.Range(1, 1, Math.Max(ordered.Count, 1) + 1, headers.Length).SetAutoFilter();
        // Fixed widths: measuring text needs fonts the server image does not have.
        int[] widths = [28, 24, 12, 10, 16, 32, 22, 22, 12, 12, 9, 9, 9, 36, 22];
        for (var c = 0; c < widths.Length; c++) list.Column(c + 1).Width = widths[c];

        var weeks = workbook.AddWorksheet("Weeks");
        var mondays = new List<DateOnly>();
        for (var monday = Planning.WeekStart(plan.From); monday <= plan.To; monday = monday.AddDays(7)) mondays.Add(monday);
        weeks.Cell(1, 1).Value = "Person";
        weeks.Cell(1, 2).Value = "Function code";
        weeks.Cell(1, 3).Value = "Internal or external";
        for (var w = 0; w < mondays.Count; w++) weeks.Cell(1, w + 4).Value = mondays[w].ToDateTime(TimeOnly.MinValue);
        weeks.Row(1).Style.Font.Bold = true;
        weeks.Range(1, 4, 1, Math.Max(mondays.Count, 1) + 3).Style.DateFormat.Format = "dd.mm.yy";

        void Line(int at, string name, string code, string kind, IEnumerable<AssignmentView> bars)
        {
            var mine = bars.ToList();
            weeks.Cell(at, 1).Value = name;
            weeks.Cell(at, 2).Value = code;
            weeks.Cell(at, 3).Value = kind;
            for (var w = 0; w < mondays.Count; w++)
            {
                var days = mine.Sum(a => Planning.WorkDays(a.FirstDay, a.LastDay, a.DaysPerWeek, mondays[w], mondays[w].AddDays(6)));
                if (days > 0) weeks.Cell(at, w + 4).Value = days;
            }
        }

        var line = 2;
        foreach (var p in plan.People) Line(line++, p.Name, p.Code, p.Internal ? "Internal" : "External", plan.Assignments.Where(a => a.PersonId == p.PersonId));
        if (plan.Assignments.Any(a => a.PersonId is null)) Line(line++, "(open positions)", "", "", plan.Assignments.Where(a => a.PersonId is null));
        weeks.SheetView.FreezeRows(1);
        weeks.SheetView.FreezeColumns(3);
        weeks.Column(1).Width = 28;
        weeks.Column(2).Width = 22;
        weeks.Column(3).Width = 12;
        for (var w = 0; w < mondays.Count; w++) weeks.Column(w + 4).Width = 9;

        return Bytes(workbook);
    }

    /// <summary>The utilisation plan of one department: one row per week, days and percent.</summary>
    public static byte[] Utilisation(DepartmentUtilisation department)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Utilisation");
        string[] headers = ["Week from", "Internal heads", "External heads", "Capacity internal (days)", "Planned internal (days)", "Planned external (days)",
            "Open positions (days)", "Demand (days)", "Utilisation %"];
        for (var c = 0; c < headers.Length; c++) sheet.Cell(1, c + 1).Value = headers[c];
        sheet.Row(1).Style.Font.Bold = true;
        for (var r = 0; r < department.Weeks.Count; r++)
        {
            var week = department.Weeks[r];
            var row = sheet.Row(r + 2);
            row.Cell(1).Value = week.Week.ToDateTime(TimeOnly.MinValue);
            row.Cell(2).Value = department.InternalHeads;
            row.Cell(3).Value = department.ExternalHeads;
            row.Cell(4).Value = department.InternalHeads * 5;
            row.Cell(5).Value = week.Internal;
            row.Cell(6).Value = week.External;
            row.Cell(7).Value = week.Open;
            row.Cell(8).Value = week.Internal + week.External + week.Open;
            if (week.Percent is { } percent) row.Cell(9).Value = percent;
        }
        sheet.Range(2, 1, Math.Max(department.Weeks.Count, 1) + 1, 1).Style.DateFormat.Format = "yyyy-mm-dd";
        sheet.SheetView.FreezeRows(1);
        sheet.Column(1).Width = 12;
        for (var c = 2; c <= headers.Length; c++) sheet.Column(c).Width = 22;
        return Bytes(workbook);
    }

    private static byte[] Bytes(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
