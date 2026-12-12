using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;
using TeamPlanner.Api.Hosting;
using TeamPlanner.Api.Planner;
using TeamPlanner.Api.Tests.Infrastructure;

namespace TeamPlanner.Api.Tests;

/// <summary>Who is what in Field Planner (docs/field-planner.md, "Who sees what"). Pure rules, tested without a database.</summary>
public sealed class FieldPlannerRulesTests
{
    private static readonly PermissionService Rules = new();
    private static readonly Guid Commissioning = Guid.NewGuid();
    private static readonly Guid Installation = Guid.NewGuid();
    private static readonly Actor Person = new(Guid.NewGuid(), Guid.NewGuid(), IsMasterAdmin: false, IsInternal: true);
    private static readonly Actor External = Person with { IsInternal = false };
    // An admin of OpTasks who is not master admin has no special rights in Team Planner.
    private static readonly Actor Admin = Person;
    private static readonly Actor Master = Person with { IsMasterAdmin = true };

    private static PlannerRoles Roles(Guid[]? leadOf = null, Guid[]? memberOf = null) =>
        new(true, (leadOf ?? []).ToHashSet(), (memberOf ?? []).ToHashSet());

    [Fact]
    public void Nobody_gets_in_while_the_installation_has_no_Field_Planner()
    {
        Assert.False(Rules.CanOpenFieldPlanner(Master, PlannerRoles.Off));
        Assert.False(Rules.CanActivateFieldPlanner(Master, PlannerRoles.Off));
        Assert.False(Rules.CanReadUtilisation(Master, PlannerRoles.Off));
    }

    [Fact]
    public void Only_leads_and_invited_people_see_it_plus_the_master_admin()
    {
        Assert.False(Rules.CanOpenFieldPlanner(Person, Roles()));
        Assert.False(Rules.CanOpenFieldPlanner(Admin, Roles()));
        Assert.True(Rules.CanOpenFieldPlanner(Master, Roles()));
        Assert.True(Rules.CanOpenFieldPlanner(Person, Roles(leadOf: [Commissioning])));
        Assert.True(Rules.CanOpenFieldPlanner(External, Roles(memberOf: [Commissioning])));
    }

    [Fact]
    public void The_project_register_is_read_by_leads_and_the_master_admin_and_filled_by_leads()
    {
        var lead = Roles(leadOf: [Commissioning]);
        var member = Roles(memberOf: [Commissioning]);
        Assert.True(Rules.CanReadProjectRegister(Person, lead));
        Assert.True(Rules.CanReadProjectRegister(Master, Roles()));
        Assert.False(Rules.CanReadProjectRegister(Person, member));
        Assert.False(Rules.CanReadProjectRegister(Admin, Roles()));
        Assert.True(Rules.CanEnterRegisterProjects(Person, lead));
        Assert.False(Rules.CanEnterRegisterProjects(Person, member));
        Assert.False(Rules.CanEnterRegisterProjects(Master, Roles()));
        Assert.False(Rules.CanEnterRegisterProjects(Person, PlannerRoles.Off));
    }

    [Fact]
    public void People_are_searched_by_leads_and_the_code_lists_kept_by_the_master_admin()
    {
        var lead = Roles(leadOf: [Commissioning]);
        Assert.True(Rules.CanSearchPlannedPeople(Person, lead));
        Assert.True(Rules.CanSearchPlannedPeople(Master, Roles()));
        Assert.False(Rules.CanSearchPlannedPeople(Person, Roles(memberOf: [Commissioning])));
        Assert.True(Rules.CanKeepPlannerLists(Master, Roles()));
        Assert.False(Rules.CanKeepPlannerLists(Person, lead));
        Assert.False(Rules.CanKeepPlannerLists(Master, PlannerRoles.Off));
    }

    [Fact]
    public void A_function_code_is_function_field_and_the_plants_one_by_one()
    {
        Assert.Equal("COM:ME", FunctionCodes.Join("COM", "ME"));
        Assert.Equal("CC", FunctionCodes.Join("CC", ""));
        Assert.Equal(("COM", "ME"), FunctionCodes.Split("COM:ME"));
        Assert.Equal(("", ""), FunctionCodes.Split(null));
        Assert.Equal("COM:ME:Oven EC, Oven TC", FunctionCodes.Text("COM:ME", ["Oven EC", "Oven TC"]));
        Assert.Equal("COM:ME", FunctionCodes.Text("COM:ME", null));
    }

    [Fact]
    public void A_code_list_is_cleaned_before_it_is_stored()
    {
        Assert.Equal([new CodeEntry("COM", "Commissioning"), new CodeEntry("SM", "")],
            FunctionCodes.Clean([new CodeEntry(" com ", " Commissioning "), null, new CodeEntry("", "nothing"), new CodeEntry("COM", "twice"), new CodeEntry("sm", "")]));
        Assert.Null(FunctionCodes.Clean([new CodeEntry("A:B", "colon")]));
        Assert.Null(FunctionCodes.Clean([new CodeEntry("WAYTOOLONGCODE", "")]));
        Assert.NotNull(FunctionCodes.Clean([new CodeEntry("A1M110-LONGER", "")], maxCode: 20));
    }

    [Theory]
    [InlineData("01-2966117", true)]
    [InlineData("X2-2966117", true)]
    [InlineData("BR01-2966056", true)]
    [InlineData("DEX01-2966056", true)]
    [InlineData("BR-2966056", false)]
    [InlineData("PACHECO", false)]
    public void A_project_number_of_the_staff_planning_has_type_division_and_SAP_number(string code, bool fits) =>
        Assert.Equal(fits, ProjectCodes.Fits(code));

    [Fact]
    public void The_short_name_of_a_project_is_the_customers_initials_and_the_last_two_digits()
    {
        Assert.Equal("VW17", ProjectCodes.Short("01-2966117", "VW"));
        Assert.Equal("01-2966117", ProjectCodes.Short("01-2966117", null));
        Assert.Equal("GM", ProjectCodes.Short("PACHECO", "GM"));
        // Without initials the first two letters of the customer stand in (Franz, 2026-12-02).
        Assert.Equal("AL92", ProjectCodes.Short("BR01-2966492", null, "Alfa Motors"));
        Assert.Equal("GM92", ProjectCodes.Short("BR01-2966492", "GM", "Alfa Motors"));
    }

    [Fact]
    public void The_company_letters_are_the_first_part_of_a_project_number()
    {
        Assert.Equal(("BR", "01-2966492"), (ProjectCodes.Prefix("BR01-2966492"), ProjectCodes.Number("BR01-2966492")));
        Assert.Equal(("", "01-2966492"), (ProjectCodes.Prefix("01-2966492"), ProjectCodes.Number("01-2966492")));
        Assert.Equal(("", "PACHECO"), (ProjectCodes.Prefix("PACHECO"), ProjectCodes.Number("PACHECO")));
        Assert.Equal(("", "DEMO-01"), (ProjectCodes.Prefix("DEMO-01"), ProjectCodes.Number("DEMO-01")));
    }

    [Fact]
    public void The_WBS_accounts_an_installation_starts_with_are_the_budget_list()
    {
        Assert.Equal(42, FunctionCodes.DefaultWbsAccounts.Count);
        Assert.Equal(42, FunctionCodes.DefaultWbsAccounts.Select(a => a.Code).Distinct().Count());
        Assert.All(FunctionCodes.DefaultWbsAccounts, a => Assert.False(string.IsNullOrEmpty(a.Group)));
        Assert.Equal(10, FunctionCodes.PlantSuffixes.Count);
    }

    [Fact]
    public void Only_the_master_admin_switches_it_on_for_a_department()
    {
        Assert.True(Rules.CanActivateFieldPlanner(Master, Roles()));
        Assert.False(Rules.CanActivateFieldPlanner(Admin, Roles()));
        Assert.False(Rules.CanActivateFieldPlanner(Person, Roles(leadOf: [Commissioning])));
    }

    [Fact]
    public void A_lead_plans_the_own_department_only()
    {
        var lead = Roles(leadOf: [Commissioning]);
        Assert.True(Rules.CanPlanDepartment(Person, lead, Commissioning));
        Assert.False(Rules.CanPlanDepartment(Person, lead, Installation));
        Assert.False(Rules.CanPlanDepartment(Person, Roles(memberOf: [Commissioning]), Commissioning));
        // The master admin reads everything and plans nothing.
        Assert.False(Rules.CanPlanDepartment(Master, Roles(), Commissioning));
    }

    [Fact]
    public void The_plan_of_a_department_is_read_by_its_lead_its_internal_team_and_the_master_admin()
    {
        Assert.True(Rules.CanReadDepartmentPlan(Person, Roles(leadOf: [Commissioning]), Commissioning));
        Assert.True(Rules.CanReadDepartmentPlan(Person, Roles(memberOf: [Commissioning]), Commissioning));
        Assert.False(Rules.CanReadDepartmentPlan(Person, Roles(memberOf: [Commissioning]), Installation));
        Assert.False(Rules.CanReadDepartmentPlan(Person, Roles(leadOf: [Installation]), Commissioning));
        Assert.False(Rules.CanReadDepartmentPlan(External, Roles(memberOf: [Commissioning]), Commissioning));
        Assert.True(Rules.CanReadDepartmentPlan(Master, Roles(), Commissioning));
    }

    [Fact]
    public void Utilisation_is_read_by_every_lead_and_the_master_admin_never_by_team_members()
    {
        Assert.True(Rules.CanReadUtilisation(Person, Roles(leadOf: [Installation])));
        Assert.True(Rules.CanReadUtilisation(Master, Roles()));
        Assert.False(Rules.CanReadUtilisation(Person, Roles(memberOf: [Commissioning])));
    }

    [Fact]
    public void Everybody_in_a_team_reads_what_is_planned_for_themselves()
    {
        Assert.True(Rules.CanReadOwnPlan(External, Roles(memberOf: [Commissioning]), Commissioning));
        Assert.False(Rules.CanReadOwnPlan(External, Roles(memberOf: [Commissioning]), Installation));
        Assert.False(Rules.CanReadOwnPlan(Person, Roles(), Commissioning));
    }

    private static Assignment Row(string first, string last, decimal share = 1m, int daysPerWeek = 5, Guid? person = null) => new()
    {
        PlannedPersonId = person,
        FirstDay = DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture),
        LastDay = DateOnly.Parse(last, System.Globalization.CultureInfo.InvariantCulture),
        Share = share,
        DaysPerWeek = daysPerWeek,
    };

    [Fact]
    public void Working_days_follow_the_days_per_week()
    {
        // 2027-03-01 is a Monday.
        var (monday, sunday) = (new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 7));
        Assert.Equal(monday, Planning.WeekStart(new DateOnly(2027, 3, 4)));
        Assert.Equal(monday, Planning.WeekStart(sunday));
        Assert.Equal(5, Planning.WorkDays(monday, sunday, 5, monday, sunday));
        Assert.Equal(6, Planning.WorkDays(monday, sunday, 6, monday, sunday));
        Assert.Equal(7, Planning.WorkDays(monday, sunday, 7, monday, sunday));
        // Only the part inside the window counts: Thursday and Friday.
        Assert.Equal(2, Planning.WorkDays(new DateOnly(2027, 3, 4), new DateOnly(2027, 3, 20), 5, monday, sunday));
        Assert.Equal(0, Planning.WorkDays(new DateOnly(2027, 3, 8), new DateOnly(2027, 3, 9), 5, monday, sunday));
    }

    [Fact]
    public void Two_positions_on_the_same_day_are_overbooking()
    {
        // No shares of the week (Franz, 2026-12-03): a share written earlier changes nothing.
        var a = Row("2027-03-01", "2027-03-05", 0.5m);
        var b = Row("2027-03-08", "2027-03-19");
        var vacation = Row("2027-03-12", "2027-03-12");
        var later = Row("2027-04-01", "2027-04-02");
        Assert.Empty(Planning.Overbooked([a, b, later]));
        Assert.Equal(new[] { b.Id, vacation.Id }.ToHashSet(), Planning.Overbooked([a, b, vacation, later]));
        var half = Row("2027-03-05", "2027-03-05", 0.5m);
        Assert.Equal(new[] { a.Id, half.Id }.ToHashSet(), Planning.Overbooked([a, half, later]));
    }

    [Fact]
    public void Utilisation_is_the_demand_against_the_internal_heads_times_five_days()
    {
        var monday = new DateOnly(2027, 3, 1);
        var (own, external) = (Guid.NewGuid(), Guid.NewGuid());
        // Franz, 2026-12-02: with 12 internal people a demand of 21 full weeks is 175 %.
        var rows = Enumerable.Range(0, 10).Select(_ => Row("2027-03-01", "2027-03-05", person: own))
            .Concat(Enumerable.Range(0, 5).Select(_ => Row("2027-03-01", "2027-03-05", person: external)))
            .Concat(Enumerable.Range(0, 6).Select(_ => Row("2027-03-01", "2027-03-05"))).ToList();
        var week = Planning.Utilisation(rows, id => id == own, 12, new DateOnly(2027, 3, 3), 2);
        Assert.Equal(2, week.Count);
        Assert.Equal(new UtilisationWeek(monday, 50m, 25m, 30m, 175m), week[0]);
        Assert.Equal(new UtilisationWeek(monday.AddDays(7), 0m, 0m, 0m, 0m), week[1]);
        // Six days for everybody is 120 %; a share written earlier counts as a whole position; no internal people, no percent.
        Assert.Equal(120m, Planning.Utilisation([Row("2027-03-01", "2027-03-07", daysPerWeek: 6, person: own)], _ => true, 1, monday, 1)[0].Percent);
        Assert.Equal(5m, Planning.Utilisation([Row("2027-03-01", "2027-03-07", 0.5m, person: own)], _ => true, 1, monday, 1)[0].Internal);
        Assert.Null(Planning.Utilisation([Row("2027-03-01", "2027-03-07")], _ => true, 0, monday, 1)[0].Percent);
    }

    [Fact]
    public void Travel_data_is_read_by_the_team_and_its_leads_only()
    {
        Assert.True(Rules.CanReadTravel(Person, Roles(leadOf: [Commissioning]), Commissioning));
        Assert.True(Rules.CanReadTravel(Person, Roles(memberOf: [Commissioning]), Commissioning));
        Assert.True(Rules.CanReadTravel(External, Roles(memberOf: [Commissioning]), Commissioning));
        // Not the people of other departments, not even the master admin.
        Assert.False(Rules.CanReadTravel(Person, Roles(leadOf: [Installation], memberOf: [Installation]), Commissioning));
        Assert.False(Rules.CanReadTravel(Master, Roles(), Commissioning));
    }

    [Fact]
    public void Travel_data_is_expected_for_project_work_with_a_person_only()
    {
        var (project, person) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.True(Travels.Needed(new Assignment { Kind = AssignmentKind.Work, ProjectId = project, PlannedPersonId = person }));
        Assert.False(Travels.Needed(new Assignment { Kind = AssignmentKind.Work, ProjectId = project }));
        Assert.False(Travels.Needed(new Assignment { Kind = AssignmentKind.Work, CostCenterId = Guid.NewGuid(), PlannedPersonId = person }));
        Assert.False(Travels.Needed(new Assignment { Kind = AssignmentKind.Vacation, PlannedPersonId = person }));
    }

    [Fact]
    public void The_calendar_has_whole_day_entries_that_end_the_day_after_the_last_day()
    {
        var id = Guid.NewGuid();
        var text = PlannerRefinementService.Calendar([(id, new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 12), default, "VW17 Paint shop; Taubaté, line 2")],
            new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", text);
        Assert.Contains($"UID:{id:N}@fieldplanner\r\n", text);
        Assert.Contains("DTSTAMP:20270102T030405Z\r\n", text);
        Assert.Contains("DTSTART;VALUE=DATE:20270301\r\nDTEND;VALUE=DATE:20270313\r\n", text);
        Assert.Contains("SUMMARY:VW17 Paint shop\\; Taubaté\\, line 2\r\n", text);
        Assert.EndsWith("END:VCALENDAR\r\n", text);
    }

    [Fact]
    public void A_standard_task_is_due_some_days_before_or_after_the_first_or_last_day()
    {
        var row = Row("2027-03-01", "2027-03-12");
        Assert.Equal(new DateOnly(2027, 2, 15), new StandardTask { Title = "Book the flight", Anchor = TaskAnchor.FirstDay, OffsetDays = -14 }.Due(row));
        Assert.Equal(new DateOnly(2027, 3, 15), new StandardTask { Title = "Hand in the report", Anchor = TaskAnchor.LastDay, OffsetDays = 3 }.Due(row));
    }
}

/// <summary>The installation switch and the activation per department through the HTTP API against a real SQL Server.</summary>
[Collection(ApiCollection.Name)]
public sealed class FieldPlannerFlowTests(TeamPlannerApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions EnumJson = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly JsonSerializerOptions ProjectJson = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly Dictionary<string, string?> SwitchedOn = new() { ["FieldPlanner:Enabled"] = "true" };

    private sealed record IdBody(Guid Id);

    private Task<HttpClient> SignInAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string email, string password) => api.SignInAsync(email, factory);

    [Fact]
    public void A_moved_milestone_moves_what_starts_after_it_and_stretches_what_runs_across_it()
    {
        var milestone = new DateOnly(2027, 3, 1);
        // Ended before the milestone: stays.
        Assert.Null(Planning.Shifted(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 26), milestone, 7));
        // Starts on or after it: moves as a whole.
        Assert.Equal((new DateOnly(2027, 3, 8), new DateOnly(2027, 3, 19)), Planning.Shifted(milestone, new DateOnly(2027, 3, 12), milestone, 7));
        // Runs across it: ends later, or earlier but never before its first day.
        Assert.Equal((new DateOnly(2027, 2, 22), new DateOnly(2027, 3, 12)), Planning.Shifted(new DateOnly(2027, 2, 22), new DateOnly(2027, 3, 5), milestone, 7));
        Assert.Equal((new DateOnly(2027, 2, 22), new DateOnly(2027, 2, 22)), Planning.Shifted(new DateOnly(2027, 2, 22), new DateOnly(2027, 3, 5), milestone, -30));
        Assert.Null(Planning.Shifted(milestone, milestone, milestone, 0));
    }

    [Fact]
    public void The_personal_view_keeps_only_known_tiles_views_and_zooms()
    {
        Assert.True(new PersonalViewData().Valid);
        Assert.True(new PersonalViewData(Tiles: ["tasks", "schedule"], Hidden: ["calendar"], View: "myProjects", Zoom: "week").Valid);
        Assert.False(new PersonalViewData(Tiles: ["everything"]).Valid);
        Assert.False(new PersonalViewData(View: "all").Valid);
        Assert.False(new PersonalViewData(Zoom: "year").Valid);
        Assert.True(new PersonalViewData(Widths: new Dictionary<string, int> { ["urgent"] = 2, ["plan"] = 3 }).Valid);
        Assert.False(new PersonalViewData(Widths: new Dictionary<string, int> { ["urgent"] = 4 }).Valid);
        Assert.False(new PersonalViewData(Widths: new Dictionary<string, int> { ["everything"] = 2 }).Valid);
    }

    [Fact]
    public async Task Switched_off_by_the_setting_the_installation_has_no_Team_Planner()
    {
        await using var factory = api.CreateFactory(new Dictionary<string, string?> { ["FieldPlanner:Enabled"] = "false" });
        using var master = await api.SignInAsync(TeamPlannerApiFixture.AdminEmail, factory);
        var access = (await master.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!;
        Assert.False(access.Enabled);
        Assert.False(access.Open);
        Assert.False(access.Activate);

        var list = await master.GetAsync("/api/fieldplanner/departments");
        Assert.Equal(HttpStatusCode.Conflict, list.StatusCode);
        Assert.Equal(FieldPlannerErrors.ModuleOff, (await list.Content.ReadFromJsonAsync<ApiError>(Json))!.Code);
        var change = await master.PutAsJsonAsync($"/api/fieldplanner/departments/{Guid.NewGuid()}", new { active = true });
        Assert.Equal(HttpStatusCode.Conflict, change.StatusCode);

        using var anonymous = api.CreateClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/fieldplanner/access")).StatusCode);
    }

    [Fact]
    public async Task The_master_admin_switches_Field_Planner_on_for_a_department()
    {
        var (_, adminEmail, adminPassword) = await api.NewUserAsync(isAdmin: true);
        var (_, leadEmail, leadPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        using var master = await SignInAsync(factory, TeamPlannerApiFixture.AdminEmail, TeamPlannerApiFixture.AdminPassword);
        using var admin = await SignInAsync(factory, adminEmail, adminPassword);
        using var lead = await SignInAsync(factory, leadEmail, leadPassword);
        var leadId = (await lead.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var name = "Commissioning " + Guid.NewGuid().ToString("N")[..6];
        var id = await api.OpTasks.DepartmentAsync(name, leadId);

        // The master admin gets in and switches; an admin and the head of a department do not.
        var access = (await master.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!;
        Assert.True(access is { Enabled: true, Open: true, Activate: true, Utilisation: true });
        Assert.True((await admin.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))! is { Enabled: true, Open: false, Activate: false });
        // Every list is in the answer, empty for whoever cannot open it: a null "adminOf" turned the web app white (2026-12-04).
        using (var closed = JsonDocument.Parse(await admin.GetStringAsync("/api/fieldplanner/access")))
            foreach (var list in new[] { "leadOf", "memberOf", "adminOf" })
                Assert.Equal(JsonValueKind.Array, closed.RootElement.GetProperty(list).ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/fieldplanner/departments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PutAsJsonAsync($"/api/fieldplanner/departments/{id}", new { active = true })).StatusCode);

        var before = (await master.GetFromJsonAsync<List<PlannerDepartmentView>>("/api/fieldplanner/departments", Json))!.Single(d => d.Id == id);
        Assert.False(before.Active);
        Assert.Equal("Test Person", Assert.Single(before.Heads));

        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{id}", new { active = true })).EnsureSuccessStatusCode();
        Assert.True((await master.GetFromJsonAsync<List<PlannerDepartmentView>>("/api/fieldplanner/departments", Json))!.Single(d => d.Id == id).Active);
        Assert.Equal(HttpStatusCode.NotFound, (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{Guid.NewGuid()}", new { active = true })).StatusCode);

        // Its head is a lead now.
        var asLead = (await lead.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!;
        Assert.True(asLead is { Open: true, Activate: false, Utilisation: true, Projects: true, EnterProjects: true });
        Assert.Equal(id, Assert.Single(asLead.LeadOf).Id);

        // Switching is written to the audit log, once per change.
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{id}", new { active = true })).EnsureSuccessStatusCode();
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{id}", new { active = false })).EnsureSuccessStatusCode();
        Assert.False((await master.GetFromJsonAsync<List<PlannerDepartmentView>>("/api/fieldplanner/departments", Json))!.Single(d => d.Id == id).Active);
        Assert.Equal(2, await api.OpTasks.AuditCountAsync("fieldplanner.department.switched", id.ToString()));
        Assert.False((await lead.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!.Open);
    }

    [Fact]
    public async Task A_lead_enters_a_project_into_the_register_and_OpTasks_takes_it_over()
    {
        var (_, leadEmail, leadPassword) = await api.NewUserAsync();
        var (_, otherEmail, otherPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        using var master = await SignInAsync(factory, TeamPlannerApiFixture.AdminEmail, TeamPlannerApiFixture.AdminPassword);
        using var lead = await SignInAsync(factory, leadEmail, leadPassword);
        using var other = await SignInAsync(factory, otherEmail, otherPassword);
        var leadId = (await lead.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var departmentId = await api.OpTasks.DepartmentAsync("Planning " + Guid.NewGuid().ToString("N")[..6], leadId);
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{departmentId}", new { active = true })).EnsureSuccessStatusCode();

        // The lead enters a project with a milestone date; nobody else does.
        var code = "01-" + Random.Shared.Next(1000000, 9999999);
        var input = new
        {
            code,
            name = "Paint shop " + code,
            customer = "Volkswagen",
            site = "Taubaté",
            customerInitials = "vw",
            milestones = new object[] { new { name = "sop", date = "2027-09-01" } },
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/api/fieldplanner/projects", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/fieldplanner/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await master.PostAsJsonAsync("/api/fieldplanner/projects", input)).StatusCode);
        var entered = await lead.PostAsJsonAsync("/api/fieldplanner/projects", input);
        entered.EnsureSuccessStatusCode();
        var project = (await entered.Content.ReadFromJsonAsync<PlannerProject>(ProjectJson))!;
        Assert.True(project is { InUse: false, NumberFits: true, CustomerInitials: "VW" });
        Assert.Equal("VW" + code[^2..], project.ShortCode);
        Assert.Equal([new ProjectMilestone("SOP", new DateOnly(2027, 9, 1))], project.Milestones);
        Assert.Equal(HttpStatusCode.Conflict, (await lead.PostAsJsonAsync("/api/fieldplanner/projects", input)).StatusCode);

        // The register lists it, the rest of the app does not know it.
        var register = (await master.GetFromJsonAsync<PlannerProjectList>("/api/fieldplanner/projects", ProjectJson))!;
        Assert.Contains(register.Items, p => p.Id == project.Id && !p.InUse);
        Assert.False(register.CanEnter);
        Assert.Contains("SOP", register.StandardMilestones);
        await using (var db = new PlannerDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<PlannerDbContext>().UseSqlServer(api.DatabaseConnectionString).Options))
        {
            // In OpTasks it is a project of the register only, by the same rules as before the split.
            var row = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == project.Id);
            Assert.False(row.InUse);
            Assert.Equal(api.OpTasks.TenantId, row.TenantId);
        }

        // While only the register has it, the lead changes it.
        var changed = await lead.PutAsJsonAsync($"/api/fieldplanner/projects/{project.Id}", new { code, name = "Paint shop 2", customer = "Volkswagen", site = "Taubaté", customerInitials = "VW" });
        changed.EnsureSuccessStatusCode();
        Assert.True((await changed.Content.ReadFromJsonAsync<PlannerProject>(ProjectJson))! is { Name: "Paint shop 2", Milestones.Count: 1 });

        // An OpTasks admin takes it over ("New project" in OpTasks).
        await api.OpTasks.TakeOverAsync(project.Id, "Paint shop Taubaté");

        // From now on its data is edited in the rest of the app, and it cannot be taken over twice.
        Assert.Contains((await lead.GetFromJsonAsync<PlannerProjectList>("/api/fieldplanner/projects", ProjectJson))!.Items, p => p.Id == project.Id && p.InUse);
        var late = await lead.PutAsJsonAsync($"/api/fieldplanner/projects/{project.Id}", new { code, name = "Late" });
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal(FieldPlannerErrors.ProjectInUse, (await late.Content.ReadFromJsonAsync<ApiError>(Json))!.Code);
    }

    private async Task<(HttpClient Master, HttpClient Lead, Guid LeadId, Guid DepartmentId)> ActiveDepartmentAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        var (_, leadEmail, leadPassword) = await api.NewUserAsync();
        var master = await SignInAsync(factory, TeamPlannerApiFixture.AdminEmail, TeamPlannerApiFixture.AdminPassword);
        var lead = await SignInAsync(factory, leadEmail, leadPassword);
        var leadId = (await lead.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var departmentId = await api.OpTasks.DepartmentAsync("Team " + Guid.NewGuid().ToString("N")[..6], leadId);
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{departmentId}", new { active = true })).EnsureSuccessStatusCode();
        return (master, lead, leadId, departmentId);
    }

    private static async Task<string> CodeOfAsync(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<ApiError>(Json))!.Code;

    [Fact]
    public async Task The_code_lists_start_filled_and_are_kept_by_the_master_admin()
    {
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, _) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;

        var codes = (await lead.GetFromJsonAsync<PlannerCodes>("/api/fieldplanner/codes", Json))!;
        Assert.False(codes.CanEdit);
        Assert.Contains(codes.Trades, t => t.Name == "Oven EC");
        Assert.NotEmpty(codes.Functions);
        Assert.NotEmpty(codes.WbsAccounts);

        var input = new { functions = codes.Functions.Append(new CodeEntry("qa", "Quality")), fields = codes.Fields, wbsAccounts = codes.WbsAccounts };
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PutAsJsonAsync("/api/fieldplanner/codes", input)).StatusCode);
        var saved = await master.PutAsJsonAsync("/api/fieldplanner/codes", input);
        saved.EnsureSuccessStatusCode();
        Assert.Contains((await saved.Content.ReadFromJsonAsync<PlannerCodes>(Json))!.Functions, f => f == new CodeEntry("QA", "Quality"));
        var bad = await master.PutAsJsonAsync("/api/fieldplanner/codes", new { functions = new[] { new CodeEntry("A:B", "") }, fields = codes.Fields, wbsAccounts = codes.WbsAccounts });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(FieldPlannerErrors.CodeListInvalid, await CodeOfAsync(bad));
        // Back to the start, for the other tests.
        (await master.PutAsJsonAsync("/api/fieldplanner/codes", new { functions = codes.Functions, fields = codes.Fields, wbsAccounts = codes.WbsAccounts })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task A_lead_builds_the_team_from_accounts_and_people_without_access()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        var colleagueId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var (_, supplierEmail, _) = await api.NewUserAsync(companyId: await api.OpTasks.CompanyAsync("Supplier"));
        var team = $"/api/fieldplanner/departments/{departmentId}/team";

        // The search finds accounts by email, never those of suppliers.
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync("/api/fieldplanner/people?q=x")).StatusCode);
        var found = Assert.Single((await lead.GetFromJsonAsync<List<PersonCandidate>>($"/api/fieldplanner/people?q={colleagueEmail}", EnumJson))!);
        Assert.True(found is { PersonId: null, Internal: true, Access: PersonAccess.Account } && found.UserId == colleagueId);
        Assert.Empty((await lead.GetFromJsonAsync<List<PersonCandidate>>($"/api/fieldplanner/people?q={supplierEmail}", EnumJson))!);

        // An account is added with its function code; the plants are standard trades in their spelling, then own entries.
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync(team, new { userId = colleagueId })).StatusCode);
        Assert.Equal(FieldPlannerErrors.CodeUnknown, await CodeOfAsync(await lead.PostAsJsonAsync(team, new { userId = colleagueId, function = "XXX" })));
        Assert.Equal(FieldPlannerErrors.TooLong, await CodeOfAsync(await lead.PostAsJsonAsync(team, new { userId = colleagueId, function = "COM", trades = new[] { new string('x', 101) } })));
        var added = await lead.PostAsJsonAsync(team, new { userId = colleagueId, function = "com", field = "me", trades = new[] { "Test rig", "oven tc", "Oven EC", "test RIG" }, roleLabel = "Commissioner" });
        added.EnsureSuccessStatusCode();
        var member = (await added.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        Assert.Equal("COM:ME:Oven EC, Oven TC, Test rig", member.Code);
        Assert.True(member is { Internal: true, Access: PersonAccess.Account, RoleLabel: "Commissioner", Name: "Test Person" });
        Assert.Equal(HttpStatusCode.Conflict, (await lead.PostAsJsonAsync(team, new { userId = colleagueId })).StatusCode);

        // That is the invitation into Field Planner: the colleague sees it now, but not the team's administration.
        var access = (await colleague.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!;
        Assert.True(access is { Open: true, Projects: false, Utilisation: false });
        Assert.Equal(departmentId, Assert.Single(access.MemberOf).Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync(team)).StatusCode);

        // A person without access: name and company only, once in the list.
        var name = "Wei " + Guid.NewGuid().ToString("N")[..8];
        var without = await lead.PostAsJsonAsync(team, new { name, company = "DSCN", function = "SUP", field = "ME" });
        without.EnsureSuccessStatusCode();
        var plain = (await without.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        Assert.True(plain is { Internal: false, Access: PersonAccess.None, UserId: null, Company: "DSCN", Code: "SUP:ME" });
        Assert.Equal(FieldPlannerErrors.PersonExists, await CodeOfAsync(await lead.PostAsJsonAsync(team, new { name, company = "DSCN" })));
        var changed = await lead.PutAsJsonAsync($"{team}/{plain.Id}", new { name, company = "DSCN", @internal = true, function = "SUP", field = "ME", roleLabel = "Supervisor" });
        changed.EnsureSuccessStatusCode();
        Assert.True((await changed.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))! is { Internal: true, RoleLabel: "Supervisor" });

        // The lead reads and changes the team, the master admin reads it; internal people come first.
        var read = (await master.GetFromJsonAsync<TeamResponse>(team, EnumJson))!;
        Assert.False(read.CanEdit);
        Assert.Equal(2, read.Members.Count);
        Assert.True((await lead.GetFromJsonAsync<TeamResponse>(team, EnumJson))!.CanEdit);

        // Giving access later: Team Planner sends no invitation; it links the entry to the OpTasks
        // account of that email once OpTasks has one. The entry keeps its place in the team.
        var external = await api.OpTasks.CompanyAsync("External");
        var email = $"wei-{Guid.NewGuid():N}@ppm.test";
        var unknown = await lead.PostAsJsonAsync($"{team}/{plain.Id}/invite", new { email, firstName = "Wei", lastName = "Chai" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(AccountErrors.NoAccount, await CodeOfAsync(unknown));
        await api.OpTasks.UserAsync(email, "Wei", "Chai", external, status: "Invited");
        var invited = await lead.PostAsJsonAsync($"{team}/{plain.Id}/invite", new { email, firstName = "Wei", lastName = "Chai" });
        invited.EnsureSuccessStatusCode();
        var linked = (await invited.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        Assert.True(linked is { Access: PersonAccess.Invited, Internal: false, Name: "Wei Chai", RoleLabel: "Supervisor" } && linked.Id == plain.Id && linked.UserId is not null);
        Assert.Empty(api.Emails.To(email));
        Assert.Equal(FieldPlannerErrors.HasAccount, await CodeOfAsync(await lead.PostAsJsonAsync($"{team}/{plain.Id}/invite", new { email, firstName = "Wei", lastName = "Chai" })));

        // An email that already is a planned person: the two entries become one, without a second invitation.
        var twice = await lead.PostAsJsonAsync(team, new { name = "Test P. " + Guid.NewGuid().ToString("N")[..6], company = "typed again" });
        var twiceId = (await twice.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!.Id;
        var mails = api.Emails.To(colleagueEmail).Count;
        var merged = await lead.PostAsJsonAsync($"{team}/{twiceId}/invite", new { email = colleagueEmail, firstName = "x", lastName = "y" });
        merged.EnsureSuccessStatusCode();
        Assert.Equal(member.Id, (await merged.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!.Id);
        Assert.Equal(mails, api.Emails.To(colleagueEmail).Count);
        Assert.Equal(2, (await lead.GetFromJsonAsync<TeamResponse>(team, EnumJson))!.Members.Count);

        // Entered twice under two spellings: the master admin makes them one.
        var a = (await (await lead.PostAsJsonAsync(team, new { name = "Chai, Wei " + Guid.NewGuid().ToString("N")[..6] })).Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        var b = (await (await lead.PostAsJsonAsync(team, new { name = "Wei Chai " + Guid.NewGuid().ToString("N")[..6] })).Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PostAsJsonAsync($"/api/fieldplanner/people/{a.PersonId}/merge", new { intoId = b.PersonId })).StatusCode);
        (await master.PostAsJsonAsync($"/api/fieldplanner/people/{a.PersonId}/merge", new { intoId = b.PersonId })).EnsureSuccessStatusCode();
        var after = (await lead.GetFromJsonAsync<TeamResponse>(team, EnumJson))!.Members;
        Assert.Equal(3, after.Count);
        Assert.DoesNotContain(after, m => m.PersonId == a.PersonId);

        // Taken out of the team, the colleague no longer sees Field Planner.
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{team}/{member.Id}")).StatusCode);
        Assert.False((await colleague.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!.Open);
    }

    [Fact]
    public async Task A_lead_keeps_the_cost_centers_and_settings_of_the_department()
    {
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        var root = $"/api/fieldplanner/departments/{departmentId}";

        Assert.Equal(HttpStatusCode.Forbidden, (await master.PostAsJsonAsync($"{root}/cost-centers", new { number = "551111980", name = "Commissioning" })).StatusCode);
        var created = await lead.PostAsJsonAsync($"{root}/cost-centers", new { number = "551111980", name = "Commissioning", shortCode = "office" });
        created.EnsureSuccessStatusCode();
        var center = (await created.Content.ReadFromJsonAsync<CostCenterView>(Json))!;
        Assert.Equal("OFFICE", center.ShortCode);
        Assert.Equal(HttpStatusCode.Conflict, (await lead.PostAsJsonAsync($"{root}/cost-centers", new { number = "551111980", name = "Again" })).StatusCode);
        (await lead.PutAsJsonAsync($"{root}/cost-centers/{center.Id}", new { number = "551111981", name = "Commissioning software" })).EnsureSuccessStatusCode();

        Assert.Equal(new PlannerSettings(5, 1m), (await lead.GetFromJsonAsync<TeamResponse>($"{root}/team", EnumJson))!.Settings);
        Assert.Equal(HttpStatusCode.BadRequest, (await lead.PutAsJsonAsync($"{root}/settings", new { workingDaysPerWeek = 4, defaultShare = 1 })).StatusCode);
        // A share of the week is not kept any more, whatever is sent.
        (await lead.PutAsJsonAsync($"{root}/settings", new { workingDaysPerWeek = 6, defaultShare = 0.5 })).EnsureSuccessStatusCode();
        var team = (await lead.GetFromJsonAsync<TeamResponse>($"{root}/team", EnumJson))!;
        Assert.Equal(new PlannerSettings(6, 1m), team.Settings);
        Assert.Equal("551111981", Assert.Single(team.CostCenters).Number);

        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{root}/cost-centers/{center.Id}")).StatusCode);
        Assert.Empty((await lead.GetFromJsonAsync<TeamResponse>($"{root}/team", EnumJson))!.CostCenters);
    }

    [Fact]
    public async Task A_lead_gives_a_team_member_the_Admin_page_of_the_department()
    {
        var (_, memberEmail, memberPassword) = await api.NewUserAsync();
        var (_, mateEmail, matePassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var member = await SignInAsync(factory, memberEmail, memberPassword);
        using var mate = await SignInAsync(factory, mateEmail, matePassword);
        var root = $"/api/fieldplanner/departments/{departmentId}";
        async Task<TeamMemberView> AddAsync(object body)
        {
            var response = await lead.PostAsJsonAsync($"{root}/team", body);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        }
        var own = await AddAsync(new { userId = (await member.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id });
        await AddAsync(new { userId = (await mate.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id });
        var guest = await AddAsync(new { name = "Guest " + Guid.NewGuid().ToString("N")[..6], company = "DSCN" });
        var center = new { number = "551111982", name = "Office", shortCode = "OFF" };

        // A team member keeps nothing of the department until the lead says so.
        Assert.False(own.Admin);
        Assert.Empty((await member.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!.AdminOf!);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync($"{root}/standard-tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync($"{root}/cost-centers", center)).StatusCode);

        // Only a lead gives the page, and only to somebody who can sign in.
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync($"{root}/team/{own.Id}", new { admin = true })).StatusCode);
        var given = await lead.PutAsJsonAsync($"{root}/team/{own.Id}", new { admin = true });
        given.EnsureSuccessStatusCode();
        Assert.True((await given.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!.Admin);
        var toGuest = await lead.PutAsJsonAsync($"{root}/team/{guest.Id}", new { name = guest.Name, company = "DSCN", admin = true });
        toGuest.EnsureSuccessStatusCode();
        Assert.False((await toGuest.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!.Admin);

        // The member now keeps the lists of this department: standard tasks, cost centers, settings.
        Assert.Equal(departmentId, Assert.Single((await member.GetFromJsonAsync<PlannerAccess>("/api/fieldplanner/access", Json))!.AdminOf!).Id);
        Assert.True((await member.GetFromJsonAsync<StandardTasksResponse>($"{root}/standard-tasks", EnumJson))!.CanEdit);
        (await member.PostAsJsonAsync($"{root}/cost-centers", center)).EnsureSuccessStatusCode();
        (await member.PutAsJsonAsync($"{root}/settings", new { workingDaysPerWeek = 6 })).EnsureSuccessStatusCode();
        var lists = (await member.GetFromJsonAsync<TeamResponse>($"{root}/team", EnumJson))!;
        Assert.True(lists is { CanEdit: true, CanEditTeam: false, Settings.WorkingDaysPerWeek: 6 });
        Assert.Single(lists.CostCenters);
        // The page is no way to the team or to the plan: no people, nobody added, nothing planned, nothing of the master admin.
        Assert.Empty(lists.Members);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync($"{root}/team", new { name = "Somebody", company = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync($"{root}/assignments", new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-04-05", lastDay = "2027-04-09" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/fieldplanner/departments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mate.GetAsync($"{root}/standard-tasks")).StatusCode);

        // A change that says nothing about it leaves it; the lead takes it back.
        (await lead.PutAsJsonAsync($"{root}/team/{own.Id}", new { roleLabel = "Planner" })).EnsureSuccessStatusCode();
        Assert.True((await lead.GetFromJsonAsync<TeamResponse>($"{root}/team", EnumJson))!.Members.Single(m => m.Id == own.Id) is { Admin: true, RoleLabel: "Planner" });
        (await lead.PutAsJsonAsync($"{root}/team/{own.Id}", new { roleLabel = "Planner", admin = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync($"{root}/standard-tasks")).StatusCode);
    }

    [Fact]
    public async Task A_lead_plans_positions_and_absences_and_everybody_reads_what_is_theirs()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        var (_, outsiderEmail, outsiderPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        var (_, externalEmail, externalPassword) = await api.NewUserAsync(companyId: await api.OpTasks.CompanyAsync("External"));
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        using var outsider = await SignInAsync(factory, outsiderEmail, outsiderPassword);
        using var external = await SignInAsync(factory, externalEmail, externalPassword);
        var colleagueId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var externalId = (await external.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var department = $"/api/fieldplanner/departments/{departmentId}";

        async Task<TeamMemberView> MemberAsync(object body)
        {
            var response = await lead.PostAsJsonAsync($"{department}/team", body);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        }
        var own = await MemberAsync(new { userId = colleagueId, function = "COM", field = "ME", trades = new[] { "Oven TC" } });
        var hired = await MemberAsync(new { userId = externalId, function = "SUP" });

        // The WBS elements are written with the number without the letters of the company.
        var code = "BR01-" + Random.Shared.Next(1000000, 9999999);
        var entered = await lead.PostAsJsonAsync("/api/fieldplanner/projects", new { code, name = "Plant " + code, customerInitials = "VW" });
        entered.EnsureSuccessStatusCode();
        var projectId = (await entered.Content.ReadFromJsonAsync<PlannerProject>(ProjectJson))!.Id;

        // A WBS element is an account of the code list and a plant suffix; asking twice gives the same one.
        var wbsPath = $"/api/fieldplanner/projects/{projectId}/wbs";
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync(wbsPath, new { account = "A1M110" })).StatusCode);
        Assert.Equal(FieldPlannerErrors.WbsInvalid, await CodeOfAsync(await lead.PostAsJsonAsync(wbsPath, new { account = "NOPE" })));
        var wbsResponse = await lead.PostAsJsonAsync(wbsPath, new { account = "a1m110", plantSuffix = "820" });
        wbsResponse.EnsureSuccessStatusCode();
        var wbs = (await wbsResponse.Content.ReadFromJsonAsync<WbsElementView>(Json))!;
        Assert.Equal($"{code}-A1M110-820", wbs.Code); // with the letters of the company in front
        Assert.Equal(wbs.Id, (await (await lead.PostAsJsonAsync(wbsPath, new { account = "A1M110", plantSuffix = "820" })).Content.ReadFromJsonAsync<WbsElementView>(Json))!.Id);

        // Only the lead plans. What does not fit is refused with its reason.
        var path = $"{department}/assignments";
        object Work(Guid? personId, string first, string last, decimal? share = null) =>
            new { personId, kind = "Work", projectId, wbsElementId = wbs.Id, firstDay = first, lastDay = last, share };
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync(path, Work(own.PersonId, "2027-03-01", "2027-03-12"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await master.PostAsJsonAsync(path, Work(own.PersonId, "2027-03-01", "2027-03-12"))).StatusCode);
        Assert.Equal(FieldPlannerErrors.DatesInvalid, await CodeOfAsync(await lead.PostAsJsonAsync(path, Work(own.PersonId, "2027-03-12", "2027-03-01"))));
        Assert.Equal(FieldPlannerErrors.ShareInvalid, await CodeOfAsync(await lead.PostAsJsonAsync(path,
            new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12", daysPerWeek = 4 })));
        Assert.Equal(FieldPlannerErrors.MemberNotFound, await CodeOfAsync(await lead.PostAsJsonAsync(path, Work(Guid.NewGuid(), "2027-03-01", "2027-03-12"))));
        Assert.Equal(FieldPlannerErrors.TargetRequired, await CodeOfAsync(await lead.PostAsJsonAsync(path,
            new { personId = own.PersonId, kind = "Work", firstDay = "2027-03-01", lastDay = "2027-03-12" })));
        Assert.Equal(FieldPlannerErrors.PersonRequired, await CodeOfAsync(await lead.PostAsJsonAsync(path,
            new { kind = "Vacation", firstDay = "2027-03-01", lastDay = "2027-03-12" })));

        async Task<Guid> PlanAsync(object body)
        {
            var response = await lead.PostAsJsonAsync(path, body);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<IdBody>(Json))!.Id;
        }
        var first = await PlanAsync(Work(own.PersonId, "2027-03-01", "2027-03-12"));
        var vacation = await PlanAsync(new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-03-12", lastDay = "2027-03-19" });
        var hiredWork = await PlanAsync(Work(hired.PersonId, "2027-03-01", "2027-03-05", 0.5m));
        // A position nobody is on yet: a function for a time.
        var open = await PlanAsync(new { kind = "Work", projectId, function = "COM", field = "EL", trades = new[] { "Oven EC" }, firstDay = "2027-03-01", lastDay = "2027-03-05" });

        // The lead reads the whole plan: both lines, the open position, the overbooked day.
        var plan = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-02-15&to=2027-04-30", EnumJson))!;
        Assert.True(plan is { CanEdit: true, Whole: true });
        Assert.Equal(new[] { own.PersonId, hired.PersonId }, plan.People.Select(p => p.PersonId));
        Assert.Equal(4, plan.Assignments.Count);
        var firstRow = plan.Assignments.Single(a => a.Id == first);
        // The position takes the function of the person, not the plants: those are chosen for each position.
        Assert.True(firstRow is { Own: true, Code: "COM:ME", Trades.Count: 0, Share: 1m, DaysPerWeek: 5 });
        Assert.Equal("VW" + code[^2..], firstRow.Label);
        Assert.True(firstRow.Overbooked && plan.Assignments.Single(a => a.Id == vacation).Overbooked);
        Assert.False(plan.Assignments.Single(a => a.Id == hiredWork).Overbooked);
        Assert.True(plan.Assignments.Single(a => a.Id == open) is { PersonId: null, Code: "COM:EL:Oven EC" });
        Assert.Equal(wbs.Id, Assert.Single(plan.WbsElements).Id);
        Assert.Equal(projectId, Assert.Single(plan.Projects).Id);

        // Moving the first assignment off the vacation ends the conflict; the open position gets its person.
        (await lead.PutAsJsonAsync($"{path}/{first}", Work(own.PersonId, "2027-03-01", "2027-03-11"))).EnsureSuccessStatusCode();
        (await lead.PutAsJsonAsync($"{path}/{open}", new { personId = hired.PersonId, kind = "Work", projectId, function = "COM", field = "EL", firstDay = "2027-03-08", lastDay = "2027-03-12" }))
            .EnsureSuccessStatusCode();
        plan = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-02-15&to=2027-04-30", EnumJson))!;
        Assert.DoesNotContain(plan.Assignments, a => a.Overbooked);
        Assert.Equal(hired.PersonId, plan.Assignments.Single(a => a.Id == open).PersonId);

        // The internal team member and the master admin read the whole plan and change nothing.
        var asColleague = (await colleague.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-02-15&to=2027-04-30", EnumJson))!;
        Assert.True(asColleague is { CanEdit: false, Whole: true, People.Count: 2, Assignments.Count: 4 });
        Assert.True(asColleague.People.Single(p => p.Self).PersonId == own.PersonId);
        Assert.True((await master.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-02-15&to=2027-04-30", EnumJson))! is { CanEdit: false, Whole: true });
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.DeleteAsync($"{path}/{first}")).StatusCode);

        // The external sees the own line and the own assignments, nothing of the others; an outsider nothing at all.
        var asExternal = (await external.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-02-15&to=2027-04-30", EnumJson))!;
        Assert.True(asExternal is { CanEdit: false, Whole: false });
        Assert.Equal(hired.PersonId, Assert.Single(asExternal.People).PersonId);
        Assert.Equal(new[] { hiredWork, open }.Order(), asExternal.Assignments.Select(a => a.Id).Order());
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync($"{department}/schedule")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await external.GetAsync("/api/fieldplanner/utilisation")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync("/api/fieldplanner/utilisation")).StatusCode);

        // The utilisation plan: one internal head is the 100 %. Week of 2027-03-01: 5 days internal, 2.5 external.
        var utilisation = (await lead.GetFromJsonAsync<UtilisationResponse>("/api/fieldplanner/utilisation?from=2027-03-01&weeks=3", Json))!;
        var mine = utilisation.Departments.Single(d => d.DepartmentId == departmentId);
        Assert.True(mine is { Own: true, InternalHeads: 1, ExternalHeads: 1, Weeks.Count: 3 });
        Assert.Equal(new UtilisationWeek(new DateOnly(2027, 3, 1), 5m, 5m, 0m, 200m), mine.Weeks[0]);
        // Week of 2027-03-08: work to Thursday and vacation on Friday are 5 days, the external 5 more.
        Assert.Equal(new UtilisationWeek(new DateOnly(2027, 3, 8), 5m, 5m, 0m, 200m), mine.Weeks[1]);
        Assert.Equal(100m, mine.Weeks[2].Percent);
        Assert.NotNull((await master.GetFromJsonAsync<UtilisationResponse>("/api/fieldplanner/utilisation", Json))!.Departments.SingleOrDefault(d => d.DepartmentId == departmentId && !d.Own));

        // Somebody who is still planned stays in the team; a WBS element in use stays; a removed position is gone.
        Assert.Equal(FieldPlannerErrors.WbsInUse, await CodeOfAsync(await lead.DeleteAsync($"{wbsPath}/{wbs.Id}")));
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{path}/{hiredWork}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await lead.DeleteAsync($"{path}/{hiredWork}")).StatusCode);
        Assert.Equal(FieldPlannerErrors.MemberPlanned, await CodeOfAsync(await lead.DeleteAsync($"{department}/team/{own.Id}")));
    }

    [Fact]
    public async Task A_team_member_moves_the_own_assignment_enters_travel_and_subscribes_to_the_calendar()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        var (_, otherEmail, otherPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        using var other = await SignInAsync(factory, otherEmail, otherPassword);
        var department = $"/api/fieldplanner/departments/{departmentId}";

        async Task<TeamMemberView> MemberAsync(object body)
        {
            var response = await lead.PostAsJsonAsync($"{department}/team", body);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<TeamMemberView>(EnumJson))!;
        }
        var own = await MemberAsync(new { userId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id });
        var mate = await MemberAsync(new { userId = (await other.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id });
        var guest = await MemberAsync(new { name = "Guest " + Guid.NewGuid().ToString("N")[..6], company = "DSCN" });
        var code = "01-" + Random.Shared.Next(1000000, 9999999);
        var projectId = (await (await lead.PostAsJsonAsync("/api/fieldplanner/projects", new { code, name = "Plant " + code, customerInitials = "GM" }))
            .Content.ReadFromJsonAsync<PlannerProject>(ProjectJson))!.Id;
        async Task<Guid> PlanAsync(object body)
        {
            var response = await lead.PostAsJsonAsync($"{department}/assignments", body);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<IdBody>(Json))!.Id;
        }
        var mine = await PlanAsync(new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        var mates = await PlanAsync(new { personId = mate.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        var guests = await PlanAsync(new { personId = guest.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        var vacation = await PlanAsync(new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-04-05", lastDay = "2027-04-09" });
        const string window = "schedule?from=2027-02-15&to=2027-04-30";

        // The team member moves the own assignment freely; nobody else's, and not the vacation the lead planned.
        var days = new { firstDay = "2027-03-03", lastDay = "2027-03-10" };
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.PutAsJsonAsync($"{department}/assignments/{mates}/days", days)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.PutAsJsonAsync($"{department}/assignments/{vacation}/days", days)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await master.PutAsJsonAsync($"{department}/assignments/{mine}/days", days)).StatusCode);
        Assert.Equal(FieldPlannerErrors.DatesInvalid, await CodeOfAsync(await colleague.PutAsJsonAsync($"{department}/assignments/{mine}/days", new { firstDay = "2027-03-10", lastDay = "2027-03-03" })));
        (await colleague.PutAsJsonAsync($"{department}/assignments/{mine}/days", days)).EnsureSuccessStatusCode();

        // Days in the office the team member enters, moves and removes alone (Franz, 2026-12-03); nobody else's, and nothing but them.
        var officeResponse = await colleague.PostAsJsonAsync($"{department}/office-days", new { firstDay = "2027-03-04", lastDay = "2027-03-05" });
        officeResponse.EnsureSuccessStatusCode();
        var office = (await officeResponse.Content.ReadFromJsonAsync<IdBody>(Json))!.Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await master.PostAsJsonAsync($"{department}/office-days", days)).StatusCode);
        Assert.Equal(FieldPlannerErrors.DatesInvalid, await CodeOfAsync(await colleague.PostAsJsonAsync($"{department}/office-days", new { firstDay = "2027-03-10", lastDay = "2027-03-03" })));
        (await colleague.PutAsJsonAsync($"{department}/assignments/{office}/days", new { firstDay = "2027-03-04", lastDay = "2027-03-04" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"{department}/office-days/{office}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.DeleteAsync($"{department}/office-days/{mine}")).StatusCode);
        var withOffice = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!;
        var officeDay = withOffice.Assignments.Single(a => a.Id == office);
        // It lies on a day of the work and neither counts as planned twice nor as moved by the team.
        Assert.True(officeDay is { Kind: AssignmentKind.Office, Changed: false, Overbooked: false } && officeDay.LastDay == new DateOnly(2027, 3, 4));
        Assert.False(withOffice.Assignments.Single(a => a.Id == mine).Overbooked);
        Assert.Equal(HttpStatusCode.NoContent, (await colleague.DeleteAsync($"{department}/office-days/{office}")).StatusCode);

        // The lead sees it highlighted, with what it was before, until the lead has opened it.
        var plan = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!;
        var moved = plan.Assignments.Single(a => a.Id == mine);
        Assert.True(moved is { Changed: true, Mine: false, TravelMissing: true } && moved.FirstDay == new DateOnly(2027, 3, 3) && moved.LastDay == new DateOnly(2027, 3, 10));
        Assert.False(plan.Assignments.Single(a => a.Id == mates).Changed);
        var detail = (await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))!;
        var record = Assert.Single(detail.Changes);
        Assert.True(record is { Seen: false, By: "Test Person" } && record.FirstDayBefore == new DateOnly(2027, 3, 1) && record.LastDayAfter == new DateOnly(2027, 3, 10));
        Assert.True(detail is { CanMove: false, CanEditTravel: false, ReadsTravel: true, TravelNeeded: true });
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsync($"{department}/assignments/{mine}/seen", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await lead.PostAsync($"{department}/assignments/{mine}/seen", null)).StatusCode);
        Assert.False((await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!.Assignments.Single(a => a.Id == mine).Changed);

        // Travel data: the person enters the own, one entry per stay on site; half of it is saved and still marked as missing.
        var travelPath = $"{department}/assignments/{mine}/stays";
        static object Stays(params object[] stays) => new { stays };
        async Task<StayView[]> SavedAsync(HttpResponseMessage response)
        {
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<StayView[]>(EnumJson))!;
        }
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(travelPath, Stays(new { accommodationName = "x" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await lead.PutAsJsonAsync(travelPath, Stays(new { accommodationName = "x" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await master.PutAsJsonAsync(travelPath, Stays(new { accommodationName = "x" }))).StatusCode);
        Assert.Equal(FieldPlannerErrors.TravelInvalid, await CodeOfAsync(await colleague.PutAsJsonAsync(travelPath, Stays(new { arrivalDay = "2027-03-05", departureDay = "2027-03-02" }))));
        Assert.Equal(FieldPlannerErrors.TravelInvalid, await CodeOfAsync(await colleague.PutAsJsonAsync(travelPath,
            Stays(new { arrivalDay = "2027-03-03", departureDay = "2027-03-06" }, new { arrivalDay = "2027-03-05", departureDay = "2027-03-10" }))));
        var half = await SavedAsync(await colleague.PutAsJsonAsync(travelPath, Stays(new { accommodationName = "Hotel Ibis", accommodationPlace = "Taubaté" })));
        Assert.False(Assert.Single(half).Complete);
        var first = new
        {
            accommodationName = "Hotel Ibis",
            accommodationPlace = "Taubaté",
            arrivalDay = "2027-03-02",
            arrivalMeans = "Flight",
            departureDay = "2027-03-05",
            departureMeans = "Car",
            hoursOut = 6.5m,
            hoursBack = 3,
        };
        var full = await SavedAsync(await colleague.PutAsJsonAsync(travelPath, Stays(first)));
        Assert.True(Assert.Single(full) is { Complete: true, ArrivalMeans: TravelMeans.Flight, DepartureMeans: TravelMeans.Car, HoursOut: 6.5m });

        // The team and its lead read it; the master admin, who is in no team, reads the plan without it.
        var asMate = (await other.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!;
        Assert.True(asMate.Assignments.Single(a => a.Id == mine) is { TravelMissing: false, Mine: false, Changed: false, Stays.Count: 1 });
        Assert.True(asMate.Assignments.Single(a => a.Id == mates) is { TravelMissing: true, Mine: true, Stays.Count: 0 });
        Assert.True(asMate.Assignments.Single(a => a.Id == vacation) is { TravelMissing: null, Stays: null });
        Assert.Equal("Hotel Ibis", (await other.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))!.Stays.Single().AccommodationName);
        Assert.Equal("Taubaté", (await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))!.Stays.Single().AccommodationPlace);
        var asMaster = (await master.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!;
        Assert.All(asMaster.Assignments, a => Assert.True(a is { TravelMissing: null, Stays: null }));
        Assert.True((await master.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))! is { Stays.Count: 0, ReadsTravel: false, Changes.Count: 0 });

        // Home in between and back again: a second stay. The assignment stays one; the plan tells both
        // stays in the order of their days, and a stay that is not complete marks the travel as missing.
        var twice = await SavedAsync(await colleague.PutAsJsonAsync(travelPath, Stays(new { arrivalDay = "2027-03-08", departureDay = "2027-03-10" }, first)));
        Assert.True(twice is [{ Complete: true }, { Complete: false }] && twice[1].ArrivalDay == new DateOnly(2027, 3, 8));
        var split = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/{window}", EnumJson))!.Assignments.Single(a => a.Id == mine);
        Assert.True(split is { TravelMissing: true, Stays.Count: 2 } && split.FirstDay == new DateOnly(2027, 3, 3) && split.LastDay == new DateOnly(2027, 3, 10));
        Assert.Equal([new StaySpan(new(2027, 3, 2), new(2027, 3, 5)), new StaySpan(new(2027, 3, 8), new(2027, 3, 10))], split.Stays!);

        // Moved as a whole, the stays move with the assignment; made longer, they stay where they are.
        var position = new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-03-10", lastDay = "2027-03-17" };
        (await lead.PutAsJsonAsync($"{department}/assignments/{mine}", position)).EnsureSuccessStatusCode();
        var later = (await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))!.Stays;
        Assert.True(later.Count == 2 && later[0].ArrivalDay == new DateOnly(2027, 3, 9) && later[1].DepartureDay == new DateOnly(2027, 3, 17));
        (await lead.PutAsJsonAsync($"{department}/assignments/{mine}", position with { lastDay = "2027-03-19" })).EnsureSuccessStatusCode();
        Assert.Equal(new DateOnly(2027, 3, 17), (await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{mine}", EnumJson))!.Stays[1].DepartureDay);

        // For a person without access the lead enters the travel data. With somebody else on the position it is gone.
        Assert.True((await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{guests}", EnumJson))!.CanEditTravel);
        (await lead.PutAsJsonAsync($"{department}/assignments/{guests}/stays", Stays(new { accommodationName = "Pousada", accommodationPlace = "Taubaté" }))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.PutAsJsonAsync($"{department}/assignments/{guests}/stays", Stays(new { accommodationName = "x" }))).StatusCode);
        (await lead.PutAsJsonAsync($"{department}/assignments/{guests}", new { personId = mate.PersonId, kind = "Work", projectId, firstDay = "2027-05-03", lastDay = "2027-05-07" })).EnsureSuccessStatusCode();
        Assert.Empty((await lead.GetFromJsonAsync<AssignmentDetail>($"{department}/assignments/{guests}", EnumJson))!.Stays);

        // The calendar: an address with a secret token, shown once; project and days, nothing of the travel.
        Assert.False((await colleague.GetFromJsonAsync<CalendarFeedView>("/api/fieldplanner/calendar", Json))!.Active);
        var created = (await (await colleague.PostAsync("/api/fieldplanner/calendar", null)).Content.ReadFromJsonAsync<CalendarFeedView>(Json))!;
        Assert.True(created is { Active: true, Path: not null });
        Assert.True((await colleague.GetFromJsonAsync<CalendarFeedView>("/api/fieldplanner/calendar", Json))! is { Active: true, Path: null });
        using var anonymous = factory.CreateClient();
        var calendar = await anonymous.GetAsync(created.Path);
        Assert.Equal("text/calendar", calendar.Content.Headers.ContentType!.MediaType);
        var text = await calendar.Content.ReadAsStringAsync();
        Assert.Contains("DTSTART;VALUE=DATE:20270310\r\nDTEND;VALUE=DATE:20270320\r\n", text);
        Assert.Contains($"SUMMARY:GM{code[^2..]} Plant {code}", text);
        Assert.Contains("SUMMARY:Vacation", text);
        Assert.DoesNotContain("Ibis", text);
        Assert.Equal(2, text.Split("BEGIN:VEVENT").Length - 1);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/fieldplanner/calendar/" + new string('x', 43) + ".ics")).StatusCode);

        // A new address replaces the old one; revoking ends it.
        var second = (await (await colleague.PostAsync("/api/fieldplanner/calendar", null)).Content.ReadFromJsonAsync<CalendarFeedView>(Json))!;
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(created.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(second.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await colleague.DeleteAsync("/api/fieldplanner/calendar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(second.Path)).StatusCode);

        // A deactivated account's address ends with it (security review 2026-12-10).
        var third = (await (await colleague.PostAsync("/api/fieldplanner/calendar", null)).Content.ReadFromJsonAsync<CalendarFeedView>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(third.Path)).StatusCode);
        var colleagueId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        await api.OpTasks.DeactivateAsync(colleagueId);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(third.Path)).StatusCode);
    }

    [Fact]
    public async Task A_task_of_the_whole_project_is_given_once_and_handed_over()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        var (_, otherEmail, otherPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        using var other = await SignInAsync(factory, otherEmail, otherPassword);
        var department = $"/api/fieldplanner/departments/{departmentId}";
        async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
        {
            var response = await call;
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>(EnumJson))!;
        }
        var own = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { userId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id }));
        var mate = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { userId = (await other.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id }));
        var guest = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { name = "Guest " + Guid.NewGuid().ToString("N")[..6] }));
        var code = "01-" + Random.Shared.Next(1000000, 9999999);
        var projectId = (await OkAsync<PlannerProject>(lead.PostAsJsonAsync("/api/fieldplanner/projects", new { code, name = "Plant " + code, customerInitials = "BM" }))).Id;

        // One standard task per person, one for the whole project.
        var integration = await OkAsync<StandardTaskView>(lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = "Integration", anchor = "FirstDay", offsetDays = -7 }));
        var kickOff = await OkAsync<StandardTaskView>(lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = "Order the tool container", anchor = "FirstDay", offsetDays = -30, forProject = true }));
        Assert.True(integration is { ForProject: false } && kickOff is { ForProject: true });

        // Both planned into the project: each has the own task, the project has its task once, with whoever was planned first.
        async Task<Guid> PlanAsync(object body) => (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/assignments", body))).Id;
        var first = await PlanAsync(new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        await PlanAsync(new { personId = mate.PersonId, kind = "Work", projectId, firstDay = "2027-03-08", lastDay = "2027-03-19" });
        var all = (await lead.GetFromJsonAsync<List<PlannerTaskView>>($"{department}/tasks?projectId={projectId}", EnumJson))!;
        Assert.Equal(2, all.Count(t => t is { Title: "Integration", ForProject: false }));
        var container = Assert.Single(all, t => t.ForProject);
        Assert.True(container.PersonId == own.PersonId && container.DueDay == new DateOnly(2027, 1, 30));
        // By hand it is not given a second time either.
        Assert.Equal(container.Id, (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = mate.PersonId, projectId, standardTaskId = kickOff.Id }))).Id);

        // Handing over: the person who has it or a lead, to somebody of the team who can sign in; a person's own task stays.
        var path = $"/api/fieldplanner/tasks/{container.Id}";
        var opened = (await colleague.GetFromJsonAsync<PlannerTaskDetail>(path, EnumJson))!;
        Assert.Equal(mate.PersonId, Assert.Single(opened.HandOverTo!).Id);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"{path}/person", new { personId = mate.PersonId })).StatusCode);
        Assert.Equal(FieldPlannerErrors.MemberNotFound, await CodeOfAsync(await colleague.PutAsJsonAsync($"{path}/person", new { personId = guest.PersonId })));
        (await colleague.PutAsJsonAsync($"{path}/person", new { personId = mate.PersonId })).EnsureSuccessStatusCode();
        Assert.Contains((await other.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks, t => t.Id == container.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.GetAsync(path)).StatusCode);
        (await lead.PutAsJsonAsync($"{path}/person", new { personId = own.PersonId })).EnsureSuccessStatusCode();
        var personal = all.First(t => !t.ForProject);
        Assert.Null((await lead.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{personal.Id}", EnumJson))!.HandOverTo);
        Assert.Equal(FieldPlannerErrors.TaskInvalid, await CodeOfAsync(await lead.PutAsJsonAsync($"/api/fieldplanner/tasks/{personal.Id}/person", new { personId = mate.PersonId })));

        // The task of the project does not go away with the position of the person who was planned first.
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{department}/assignments/{first}")).StatusCode);
        all = (await lead.GetFromJsonAsync<List<PlannerTaskView>>($"{department}/tasks?projectId={projectId}", EnumJson))!;
        Assert.True(all.Count == 2 && all.Any(t => t.Id == container.Id));

        // An individual task of the whole project needs its project.
        Assert.Equal(FieldPlannerErrors.TaskInvalid, await CodeOfAsync(await lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, title = "Site rules", forProject = true })));
        var rules = (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, projectId, title = "Site rules", forProject = true }))).Id;
        Assert.True((await lead.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{rules}", EnumJson))!.Task.ForProject);
    }

    [Fact]
    public async Task Planning_tasks_come_from_the_standard_tasks_and_are_ticked_by_the_person()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        var (_, otherEmail, otherPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        using var other = await SignInAsync(factory, otherEmail, otherPassword);
        var department = $"/api/fieldplanner/departments/{departmentId}";
        async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
        {
            var response = await call;
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>(EnumJson))!;
        }
        var own = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { userId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id }));
        var mate = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { userId = (await other.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id }));
        var guest = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { name = "Guest " + Guid.NewGuid().ToString("N")[..6] }));
        var code = "01-" + Random.Shared.Next(1000000, 9999999);
        var projectId = (await OkAsync<PlannerProject>(lead.PostAsJsonAsync("/api/fieldplanner/projects", new { code, name = "Plant " + code, customerInitials = "BM" }))).Id;

        // The lead keeps the standard tasks of the department; nobody of the team does.
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"{department}/standard-tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync($"{department}/standard-tasks", new { title = "x", anchor = "FirstDay", offsetDays = 0 })).StatusCode);
        Assert.Equal(FieldPlannerErrors.TaskInvalid, await CodeOfAsync(await lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = " ", anchor = "FirstDay", offsetDays = 0 })));
        var flight = await OkAsync<StandardTaskView>(lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = "Book the flight", phase = "Before", anchor = "FirstDay", offsetDays = -14 }));
        var report = await OkAsync<StandardTaskView>(lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = "Hand in the report", anchor = "LastDay", offsetDays = 3 }));
        var visa = await OkAsync<StandardTaskView>(lead.PostAsJsonAsync($"{department}/standard-tasks", new { title = "Apply for the visa", anchor = "FirstDay", offsetDays = -60, preselected = false }));
        var standard = (await lead.GetFromJsonAsync<StandardTasksResponse>($"{department}/standard-tasks", EnumJson))!;
        Assert.True(standard is { CanEdit: true, Tasks.Count: 3 });
        Assert.False((await master.GetFromJsonAsync<StandardTasksResponse>($"{department}/standard-tasks", EnumJson))!.CanEdit);

        // Without a choice for the project the pre-selected tasks apply.
        var selection = (await lead.GetFromJsonAsync<TaskSelectionView>($"{department}/projects/{projectId}/task-selection", EnumJson))!;
        Assert.False(selection.Chosen);
        Assert.Equal(new[] { flight.Id, report.Id }.Order(), selection.StandardTaskIds.Order());

        // Planning a person with an account into the project gives them these tasks; a person without access gets none.
        async Task<Guid> PlanAsync(object body) => (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/assignments", body))).Id;
        var mine = await PlanAsync(new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        await PlanAsync(new { personId = guest.PersonId, kind = "Work", projectId, firstDay = "2027-03-01", lastDay = "2027-03-12" });
        await PlanAsync(new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-04-05", lastDay = "2027-04-09" });
        var my = (await colleague.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!;
        Assert.Equal(2, my.Tasks.Count);
        var book = my.Tasks.Single(t => t.Title == "Book the flight");
        Assert.True(book is { Done: false, Standard: true, Phase: "Before" } && book.DueDay == new DateOnly(2027, 2, 15) && book.Project == $"BM{code[^2..]} · Plant {code}");
        Assert.Equal(new DateOnly(2027, 3, 15), my.Tasks.Single(t => t.Title == "Hand in the report").DueDay);
        Assert.Empty(my.OpenItems);
        Assert.Equal(2, (await lead.GetFromJsonAsync<List<PlannerTaskView>>($"{department}/tasks", EnumJson))!.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"{department}/tasks")).StatusCode);

        // The person ticks the own task; a team mate does not. A ticked task keeps its day when the assignment moves, the open one follows.
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/fieldplanner/tasks/{book.Id}/done", new { done = true })).StatusCode);
        (await colleague.PutAsJsonAsync($"/api/fieldplanner/tasks/{book.Id}/done", new { done = true })).EnsureSuccessStatusCode();
        (await colleague.PutAsJsonAsync($"{department}/assignments/{mine}/days", new { firstDay = "2027-03-08", lastDay = "2027-03-19" })).EnsureSuccessStatusCode();
        my = (await colleague.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!;
        Assert.True(my.Tasks.Single(t => t.Id == book.Id) is { Done: true } ticked && ticked.DueDay == new DateOnly(2027, 2, 15));
        Assert.Equal(new DateOnly(2027, 3, 22), my.Tasks.Single(t => t.Title == "Hand in the report").DueDay);

        // The lead chooses other tasks for the project (here flight and visa) and gives the assignment to the team mate:
        // the open task goes with it, the ticked one stays, and the mate gets what is chosen now.
        (await lead.PutAsJsonAsync($"{department}/projects/{projectId}/task-selection", new { standardTaskIds = new[] { flight.Id, visa.Id } })).EnsureSuccessStatusCode();
        (await lead.PutAsJsonAsync($"{department}/assignments/{mine}", new { personId = mate.PersonId, kind = "Work", projectId, firstDay = "2027-03-08", lastDay = "2027-03-19" }))
            .EnsureSuccessStatusCode();
        var mates = (await other.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks;
        Assert.Equal(new[] { "Apply for the visa", "Hand in the report" }, mates.Select(t => t.Title).Order());
        Assert.Equal(new DateOnly(2027, 1, 7), mates.Single(t => t.Title == "Apply for the visa").DueDay);
        Assert.Equal(book.Id, Assert.Single((await colleague.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks).Id);

        // A task by hand, for somebody who can sign in; the lead ticks and removes tasks of the department.
        Assert.Equal(FieldPlannerErrors.MemberNotFound, await CodeOfAsync(await lead.PostAsJsonAsync($"{department}/tasks", new { personId = guest.PersonId, title = "Safety briefing" })));
        var byHand = (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, title = "Safety briefing", dueDay = "2027-02-01" }))).Id;
        Assert.Contains((await colleague.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks, t => t.Id == byHand && !t.Standard);
        (await lead.PutAsJsonAsync($"/api/fieldplanner/tasks/{byHand}/done", new { done = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.DeleteAsync($"{department}/tasks/{byHand}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{department}/tasks/{byHand}")).StatusCode);

        // The lead gives tasks by hand as well: a standard task of the department (the same one only once), or an individual one with a note.
        var given = (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, projectId, standardTaskId = visa.Id }))).Id;
        Assert.Equal(given, (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, projectId, standardTaskId = visa.Id }))).Id);
        Assert.Equal(FieldPlannerErrors.StandardTaskNotFound, await CodeOfAsync(await lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, standardTaskId = Guid.NewGuid() })));
        var individual = (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/tasks", new { personId = own.PersonId, projectId, title = "Bring the laptop", note = "The one with the PLC software" }))).Id;

        // The overview of one project and of one person holds everything, the ticked tasks as well.
        var ofProject = (await lead.GetFromJsonAsync<List<PlannerTaskView>>($"{department}/tasks?projectId={projectId}", EnumJson))!;
        Assert.Equal(5, ofProject.Count);
        Assert.Contains(ofProject, t => t.Id == given && t is { Standard: true, Title: "Apply for the visa" });
        var ofPerson = (await lead.GetFromJsonAsync<List<PlannerTaskView>>($"{department}/tasks?personId={own.PersonId}", EnumJson))!;
        Assert.Equal(new[] { book.Id, given, individual }.Order(), ofPerson.Select(t => t.Id).Order());

        // One task opened: the person whose task it is and the lead; the master admin reads; a team mate does not.
        var opened = (await colleague.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{individual}", EnumJson))!;
        Assert.True(opened is { Note: "The one with the PLC software", CanEdit: false, CanTick: true, Files.Count: 0, CreatedBy.Length: > 0 });
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/fieldplanner/tasks/{individual}")).StatusCode);
        Assert.True((await master.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{individual}", EnumJson))! is { CanEdit: false, CanTick: false });
        var change = new { title = "Bring the service laptop", dueDay = "2027-02-20", note = "" };
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.PutAsJsonAsync($"/api/fieldplanner/tasks/{individual}", change)).StatusCode);
        (await lead.PutAsJsonAsync($"/api/fieldplanner/tasks/{individual}", change)).EnsureSuccessStatusCode();

        // Documents and pictures: the person and the lead attach; the type is read from the content.
        static ByteArrayContent File(params byte[] head) => new([.. head, .. new byte[32]]) { Headers = { ContentType = new("application/octet-stream") } };
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], zip = [0x50, 0x4B, 0x03, 0x04];
        var filesPath = $"/api/fieldplanner/tasks/{individual}/files";
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"{filesPath}?fileName=a.png", File(png))).StatusCode);
        Assert.Equal(FieldPlannerErrors.TaskFileNotAllowed, await CodeOfAsync(await colleague.PostAsync($"{filesPath}?fileName=notes.txt", File("hello world"u8.ToArray()))));
        Assert.Equal(FieldPlannerErrors.TaskFileNotAllowed, await CodeOfAsync(await colleague.PostAsync($"{filesPath}?fileName=all.zip", File(zip))));
        var picture = (await OkAsync<IdBody>(colleague.PostAsync($"{filesPath}?fileName=site.png", File(png)))).Id;
        var document = (await OkAsync<IdBody>(lead.PostAsync($"{filesPath}?fileName=plan.docx", File(zip)))).Id;
        opened = (await colleague.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{individual}", EnumJson))!;
        Assert.True(opened.Task is { Title: "Bring the service laptop", Files: 2 } && opened.Task.DueDay == new DateOnly(2027, 2, 20));
        Assert.Equal(2, opened.Files.Count);
        Assert.Contains(opened.Files, f => f is { IsImage: true, FileName: "site.png", ContentType: "image/png", CanRemove: true, Url.Length: > 0 });
        Assert.Contains(opened.Files, f => f is { IsImage: false, FileName: "plan.docx", CanRemove: false });
        Assert.Equal(2, (await colleague.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks.Single(t => t.Id == individual).Files);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.DeleteAsync($"{filesPath}/{document}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{filesPath}/{picture}")).StatusCode);
        Assert.Single((await lead.GetFromJsonAsync<PlannerTaskDetail>($"/api/fieldplanner/tasks/{individual}", EnumJson))!.Files);

        // Removing the position removes its tasks; removing a standard task leaves what people already have.
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{department}/standard-tasks/{report.Id}")).StatusCode);
        Assert.Contains((await other.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks, t => t.Title == "Hand in the report");
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{department}/assignments/{mine}")).StatusCode);
        Assert.Empty((await other.GetFromJsonAsync<MyTasksResponse>("/api/fieldplanner/tasks/mine", EnumJson))!.Tasks);
    }

    [Fact]
    public async Task People_get_notices_arrange_their_view_and_a_moved_milestone_offers_to_move_positions()
    {
        var (_, colleagueEmail, colleaguePassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        var (master, lead, _, departmentId) = await ActiveDepartmentAsync(factory);
        using var _m = master;
        using var _l = lead;
        using var colleague = await SignInAsync(factory, colleagueEmail, colleaguePassword);
        var department = $"/api/fieldplanner/departments/{departmentId}";
        async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
        {
            var response = await call;
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>(EnumJson))!;
        }
        var own = await OkAsync<TeamMemberView>(lead.PostAsJsonAsync($"{department}/team", new { userId = (await colleague.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id }));
        var code = "01-" + Random.Shared.Next(1000000, 9999999);
        var project = new { code, name = "Plant " + code, customerInitials = "BM" };
        var projectId = (await OkAsync<PlannerProject>(lead.PostAsJsonAsync("/api/fieldplanner/projects",
            new { project.code, project.name, project.customerInitials, milestones = new[] { new { name = "SOI", date = "2027-03-01" }, new { name = "SOP", date = "2027-06-01" } } }))).Id;

        // Planned, changed, removed: the person reads it as a notice; the lead who did it gets none.
        async Task<Guid> PlanAsync(object body) => (await OkAsync<IdBody>(lead.PostAsJsonAsync($"{department}/assignments", body))).Id;
        var before = await PlanAsync(new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-02-01", lastDay = "2027-02-19" });
        var across = await PlanAsync(new { personId = own.PersonId, kind = "Work", projectId, firstDay = "2027-02-22", lastDay = "2027-03-05", share = 0.5 });
        var after = await PlanAsync(new { kind = "Work", projectId, function = "COM", firstDay = "2027-03-08", lastDay = "2027-03-19" });
        var vacation = await PlanAsync(new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-07-05", lastDay = "2027-07-09" });
        var updates = (await colleague.GetFromJsonAsync<UpdatesResponse>("/api/fieldplanner/updates", EnumJson))!;
        Assert.Equal(3, updates.Unread);
        Assert.All(updates.Items, u => Assert.True(u is { What: UpdateKind.Planned, Read: false }));
        Assert.Contains(updates.Items, u => u.Label == $"BM{code[^2..]}" && u.FirstDay == new DateOnly(2027, 2, 1));
        Assert.Equal(0, (await lead.GetFromJsonAsync<UpdatesResponse>("/api/fieldplanner/updates", EnumJson))!.Unread);
        Assert.Equal(HttpStatusCode.NoContent, (await colleague.PostAsync("/api/fieldplanner/updates/read", null)).StatusCode);
        (await lead.PutAsJsonAsync($"{department}/assignments/{vacation}", new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-07-12", lastDay = "2027-07-16" }))
            .EnsureSuccessStatusCode();
        // The note alone is no news.
        (await lead.PutAsJsonAsync($"{department}/assignments/{vacation}", new { personId = own.PersonId, kind = "Vacation", firstDay = "2027-07-12", lastDay = "2027-07-16", note = "x" }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await lead.DeleteAsync($"{department}/assignments/{vacation}")).StatusCode);
        updates = (await colleague.GetFromJsonAsync<UpdatesResponse>("/api/fieldplanner/updates", EnumJson))!;
        Assert.Equal(2, updates.Unread);
        Assert.Equal(UpdateKind.Removed, updates.Items[0].What);
        Assert.Equal(AssignmentKind.Vacation, updates.Items[0].Kind);
        Assert.False(updates.Items[0].Read);
        Assert.True(updates.Items[1] is { What: UpdateKind.Changed, Read: false } changed && changed.FirstDayBefore == new DateOnly(2027, 7, 5) && changed.FirstDay == new DateOnly(2027, 7, 12));
        Assert.Equal(5, updates.Items.Count);

        // Everybody arranges Field Planner for themselves; "Reset" brings the standard back.
        Assert.True((await colleague.GetFromJsonAsync<PersonalViewData>("/api/fieldplanner/view", Json))! is { Tiles: null, View: null });
        Assert.Equal(FieldPlannerErrors.ViewInvalid, await CodeOfAsync(await colleague.PutAsJsonAsync("/api/fieldplanner/view", new { tiles = new[] { "nonsense" } })));
        (await colleague.PutAsJsonAsync("/api/fieldplanner/view", new { tiles = new[] { "tasks", "schedule" }, hidden = new[] { "calendar" }, view = "myProjects", zoom = "week" }))
            .EnsureSuccessStatusCode();
        Assert.True((await colleague.GetFromJsonAsync<PersonalViewData>("/api/fieldplanner/view", Json))! is { View: "myProjects", Zoom: "week", Tiles: ["tasks", "schedule"], Hidden: ["calendar"] });
        Assert.True((await lead.GetFromJsonAsync<PersonalViewData>("/api/fieldplanner/view", Json))! is { View: null });
        (await colleague.DeleteAsync("/api/fieldplanner/view")).EnsureSuccessStatusCode();
        Assert.True((await colleague.GetFromJsonAsync<PersonalViewData>("/api/fieldplanner/view", Json))! is { Tiles: null, View: null });

        // Nothing is proposed while the milestones stand where the department planned with them; only leads ask.
        Assert.Empty((await lead.GetFromJsonAsync<List<MilestoneProposal>>($"{department}/milestone-proposals", Json))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"{department}/milestone-proposals")).StatusCode);

        // SOI moves by a week: what ended before stays, what runs across ends later, what starts after moves.
        (await lead.PutAsJsonAsync($"/api/fieldplanner/projects/{projectId}",
            new { project.code, project.name, project.customerInitials, milestones = new[] { new { name = "SOI", date = "2027-03-08" }, new { name = "SOP", date = "2027-06-01" } } }))
            .EnsureSuccessStatusCode();
        var proposal = Assert.Single((await lead.GetFromJsonAsync<List<MilestoneProposal>>($"{department}/milestone-proposals", Json))!);
        Assert.True(proposal is { Milestone: "SOI", Days: 7, Positions.Count: 2 } && proposal.From == new DateOnly(2027, 3, 1) && proposal.To == new DateOnly(2027, 3, 8));
        Assert.DoesNotContain(proposal.Positions, p => p.AssignmentId == before);
        Assert.True(proposal.Positions.Single(p => p.AssignmentId == across) is { Person: not null } stretched
            && stretched.NewFirstDay == new DateOnly(2027, 2, 22) && stretched.NewLastDay == new DateOnly(2027, 3, 12));
        Assert.True(proposal.Positions.Single(p => p.AssignmentId == after) is { Person: null } moved && moved.NewFirstDay == new DateOnly(2027, 3, 15));

        // Nothing moved yet. The lead leaves the open position out and confirms: one position moves, the person is told, the proposal is gone.
        (await colleague.PostAsync("/api/fieldplanner/updates/read", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync($"{department}/milestone-proposals", new { projectId, milestone = "SOI", assignmentIds = new[] { across } })).StatusCode);
        Assert.Equal(FieldPlannerErrors.ProposalNotFound, await CodeOfAsync(await lead.PostAsJsonAsync($"{department}/milestone-proposals", new { projectId, milestone = "SOP" })));
        (await lead.PostAsJsonAsync($"{department}/milestone-proposals", new { projectId, milestone = "soi", assignmentIds = new[] { across } })).EnsureSuccessStatusCode();
        var plan = (await lead.GetFromJsonAsync<ScheduleResponse>($"{department}/schedule?from=2027-01-01&to=2027-12-31", EnumJson))!;
        Assert.Equal(new DateOnly(2027, 3, 12), plan.Assignments.Single(a => a.Id == across).LastDay);
        Assert.Equal(new DateOnly(2027, 3, 8), plan.Assignments.Single(a => a.Id == after).FirstDay);
        Assert.Empty((await lead.GetFromJsonAsync<List<MilestoneProposal>>($"{department}/milestone-proposals", Json))!);
        updates = (await colleague.GetFromJsonAsync<UpdatesResponse>("/api/fieldplanner/updates", EnumJson))!;
        Assert.True(updates is { Unread: 1 } && updates.Items[0] is { What: UpdateKind.Changed } told && told.LastDayBefore == new DateOnly(2027, 3, 5) && told.LastDay == new DateOnly(2027, 3, 12));

        // Excel: the lead downloads schedule and utilisation plan; a team member does not.
        var workbook = await lead.GetAsync($"{department}/schedule.xlsx?from=2027-02-01");
        workbook.EnsureSuccessStatusCode();
        using (var book = new ClosedXML.Excel.XLWorkbook(await workbook.Content.ReadAsStreamAsync()))
        {
            var sheet = book.Worksheet("Assignments");
            Assert.Equal("Person", sheet.Cell(1, 1).GetString());
            Assert.Equal(3, sheet.RowsUsed().Count() - 1);
            Assert.Contains(sheet.RowsUsed().Skip(1), r => r.Cell(1).GetString() == "(open position)" && r.Cell(8).GetString().StartsWith("COM"));
            Assert.Contains(sheet.RowsUsed().Skip(1), r => r.Cell(5).GetString() == $"BM{code[^2..]}" && r.Cell(11).GetDouble() == 5 && r.Cell(12).GetDouble() == 15);
            var weeks = book.Worksheet("Weeks");
            // 2027-02-22 is the fourth week from 2027-02-01: five days.
            Assert.Equal(5, weeks.RowsUsed().Skip(1).First(r => r.Cell(1).GetString() == own.Name).Cell(7).GetDouble());
        }
        var utilisation = await lead.GetAsync($"{department}/utilisation.xlsx?from=2027-02-01&weeks=8");
        utilisation.EnsureSuccessStatusCode();
        using (var book = new ClosedXML.Excel.XLWorkbook(await utilisation.Content.ReadAsStreamAsync()))
        {
            var sheet = book.Worksheet("Utilisation");
            Assert.Equal(9, sheet.RowsUsed().Count());
            Assert.Equal(5, sheet.Cell(2, 8).GetDouble());
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"{department}/schedule.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"{department}/utilisation.xlsx")).StatusCode);
    }
}
