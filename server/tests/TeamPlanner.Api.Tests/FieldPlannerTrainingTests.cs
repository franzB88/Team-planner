using TeamPlanner.Api.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Data;
using TeamPlanner.Api.Hosting;
using TeamPlanner.Api.Planner;
using TeamPlanner.Api.Tests.Infrastructure;

namespace TeamPlanner.Api.Tests;

/// <summary>When a mandatory training is reminded and how it stands (Franz, 2026-12-07). Pure rules, tested without a database.</summary>
public sealed class TrainingStepTests
{
    private static readonly DateOnly Until = new(2027, 6, 30);

    [Fact]
    public void Reminders_come_two_months_one_month_two_weeks_and_one_week_before_then_daily()
    {
        Assert.Null(TrainingSteps.StepOn(Until, new DateOnly(2027, 4, 29)));
        Assert.Equal("2M", TrainingSteps.StepOn(Until, new DateOnly(2027, 4, 30)));
        Assert.Equal("2M", TrainingSteps.StepOn(Until, new DateOnly(2027, 5, 29)));
        Assert.Equal("1M", TrainingSteps.StepOn(Until, new DateOnly(2027, 5, 30)));
        Assert.Equal("1M", TrainingSteps.StepOn(Until, new DateOnly(2027, 6, 15)));
        Assert.Equal("2W", TrainingSteps.StepOn(Until, new DateOnly(2027, 6, 16)));
        Assert.Equal("1W", TrainingSteps.StepOn(Until, new DateOnly(2027, 6, 23)));
        // The last valid day is still "one week"; every day after it is a reminder of its own.
        Assert.Equal("1W", TrainingSteps.StepOn(Until, Until));
        Assert.Equal("Expired:2027-07-01", TrainingSteps.StepOn(Until, new DateOnly(2027, 7, 1)));
        Assert.Equal("Expired:2027-07-02", TrainingSteps.StepOn(Until, new DateOnly(2027, 7, 2)));
    }

    [Fact]
    public void A_training_is_a_task_from_two_months_before_its_expiry()
    {
        Assert.Equal(TrainingState.Missing, TrainingSteps.StateOn(null, Until));
        Assert.Equal(TrainingState.Valid, TrainingSteps.StateOn(Until, new DateOnly(2027, 4, 29)));
        Assert.Equal(TrainingState.DueSoon, TrainingSteps.StateOn(Until, new DateOnly(2027, 4, 30)));
        Assert.Equal(TrainingState.DueSoon, TrainingSteps.StateOn(Until, Until));
        Assert.Equal(TrainingState.Expired, TrainingSteps.StateOn(Until, new DateOnly(2027, 7, 1)));
    }
}

/// <summary>Mandatory trainings through the HTTP API against a real SQL Server.</summary>
[Collection(ApiCollection.Name)]
public sealed class FieldPlannerTrainingFlowTests(TeamPlannerApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static readonly Dictionary<string, string?> SwitchedOn = new() { ["FieldPlanner:Enabled"] = "true" };

    private sealed record IdBody(Guid Id);

    private Task<HttpClient> SignInAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string email, string password) => api.SignInAsync(email, factory);

    private static async Task<string> CodeOfAsync(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<ApiError>(Json))!.Code;

    [Fact]
    public async Task The_master_admin_lists_trainings_a_lead_gives_them_and_the_person_enters_the_validity_and_is_reminded()
    {
        var (_, leadEmail, leadPassword) = await api.NewUserAsync();
        var (_, memberEmail, memberPassword) = await api.NewUserAsync();
        var (_, otherEmail, otherPassword) = await api.NewUserAsync();
        await using var factory = api.CreateFactory(SwitchedOn);
        using var master = await SignInAsync(factory, TeamPlannerApiFixture.AdminEmail, TeamPlannerApiFixture.AdminPassword);
        using var lead = await SignInAsync(factory, leadEmail, leadPassword);
        using var member = await SignInAsync(factory, memberEmail, memberPassword);
        using var other = await SignInAsync(factory, otherEmail, otherPassword);
        var leadId = (await lead.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var memberId = (await member.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var otherId = (await other.GetFromJsonAsync<IdBody>("/api/me", Json))!.Id;
        var departmentId = await api.OpTasks.DepartmentAsync("Team " + Guid.NewGuid().ToString("N")[..6], leadId);
        (await master.PutAsJsonAsync($"/api/fieldplanner/departments/{departmentId}", new { active = true })).EnsureSuccessStatusCode();
        var department = $"/api/fieldplanner/departments/{departmentId}";
        var person = (await (await lead.PostAsJsonAsync($"{department}/team", new { userId = memberId })).Content.ReadFromJsonAsync<TeamMemberView>(Json))!;
        (await lead.PostAsJsonAsync($"{department}/team", new { userId = otherId })).EnsureSuccessStatusCode();

        // The master admin keeps the list; a lead does not.
        var name = "NR-10 " + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PostAsJsonAsync("/api/fieldplanner/training-types", new { name })).StatusCode);
        Assert.Equal(FieldPlannerErrors.NameRequired, await CodeOfAsync(await master.PostAsJsonAsync("/api/fieldplanner/training-types", new { name = " " })));
        var added = await master.PostAsJsonAsync("/api/fieldplanner/training-types", new { name, description = "Electrical safety" });
        added.EnsureSuccessStatusCode();
        var type = (await added.Content.ReadFromJsonAsync<TrainingTypeView>(Json))!;
        Assert.Equal(FieldPlannerErrors.TrainingExists, await CodeOfAsync(await master.PostAsJsonAsync("/api/fieldplanner/training-types", new { name = name.ToLowerInvariant() })));
        Assert.Contains((await member.GetFromJsonAsync<List<TrainingTypeView>>("/api/fieldplanner/training-types", Json))!, t => t.Id == type.Id);

        // The lead gives it to a person of the team; the person cannot give it to themselves.
        var trainingsOf = $"{department}/people/{person.PersonId}/trainings";
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync(trainingsOf, new { trainingTypeIds = new[] { type.Id } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync($"{department}/trainings")).StatusCode);
        (await lead.PutAsJsonAsync(trainingsOf, new { trainingTypeIds = new[] { type.Id } })).EnsureSuccessStatusCode();
        var team = (await master.GetFromJsonAsync<TeamTrainings>($"{department}/trainings", Json))!;
        Assert.False(team.CanAssign);
        var row = Assert.Single(team.People.Single(p => p.PersonId == person.PersonId).Trainings);
        Assert.Equal(TrainingState.Missing, row.State);
        Assert.Equal(FieldPlannerErrors.TrainingInUse, await CodeOfAsync(await master.DeleteAsync($"/api/fieldplanner/training-types/{type.Id}")));

        // The person enters the validity; somebody else of the team cannot.
        var mine = Assert.Single((await member.GetFromJsonAsync<MyTrainings>("/api/fieldplanner/trainings/mine", Json))!.Trainings);
        Assert.Equal(row.Id, mine.Id);
        using var scope = factory.Services.CreateScope();
        var zone = scope.ServiceProvider.GetRequiredService<IOptions<InstallationOptions>>().Value.Zone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Clock.GetUtcNow(), zone).DateTime);
        var until = today.AddDays(120);
        var validUntil = $"/api/fieldplanner/trainings/{mine.Id}/valid-until";
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(validUntil, new { validUntil = until })).StatusCode);
        Assert.Equal(FieldPlannerErrors.TrainingDateInvalid, await CodeOfAsync(await member.PutAsJsonAsync(validUntil, new { validUntil = today.AddYears(40) })));
        (await member.PutAsJsonAsync(validUntil, new { validUntil = today.AddDays(20) })).EnsureSuccessStatusCode();
        Assert.Equal(TrainingState.DueSoon, Assert.Single((await member.GetFromJsonAsync<MyTrainings>("/api/fieldplanner/trainings/mine", Json))!.Trainings).State);
        // The lead may correct it for the person.
        (await lead.PutAsJsonAsync(validUntil, new { validUntil = until })).EnsureSuccessStatusCode();
        Assert.Equal(TrainingState.Valid, Assert.Single((await member.GetFromJsonAsync<MyTrainings>("/api/fieldplanner/trainings/mine", Json))!.Trainings).State);

        // Reminders at 08:00: two months, one month, two weeks, one week before, then every day.
        DateTimeOffset At(DateOnly day, int hour, int minute = 0)
        {
            var local = day.ToDateTime(new TimeOnly(hour, minute));
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }
        async Task RemindAsync(DateOnly day, int hour, int minute = 0)
        {
            using var run = factory.Services.CreateScope();
            await run.ServiceProvider.GetRequiredService<TrainingReminderService>().SendDueAsync(At(day, hour, minute), CancellationToken.None);
        }
        int Sent() => api.Emails.To(memberEmail).Count(m => m.Subject.Contains(name));

        await RemindAsync(until.AddMonths(-2).AddDays(-1), 9);
        Assert.Equal(0, Sent());
        await RemindAsync(until.AddMonths(-2), 7, 59);
        Assert.Equal(0, Sent());
        await RemindAsync(until.AddMonths(-2), 8);
        Assert.Equal(1, Sent());
        Assert.Contains("in two months", api.Emails.To(memberEmail).Last(m => m.Subject.Contains(name)).Subject);
        await RemindAsync(until.AddMonths(-2), 15);
        await RemindAsync(until.AddMonths(-2).AddDays(3), 8);
        Assert.Equal(1, Sent());
        await RemindAsync(until.AddMonths(-1), 8);
        await RemindAsync(until.AddDays(-14), 8);
        await RemindAsync(until.AddDays(-7), 8);
        await RemindAsync(until, 8);
        Assert.Equal(4, Sent());
        // The lead gets nothing before the expiry (Franz, 2026-12-07: only when it has expired), then one email.
        int SentToLead() => api.Emails.To(leadEmail).Count(m => m.Subject.Contains(name));
        Assert.Equal(0, SentToLead());
        await RemindAsync(until.AddDays(1), 8);
        await RemindAsync(until.AddDays(2), 8);
        Assert.Equal(6, Sent());
        Assert.Equal(1, SentToLead());
        Assert.Contains("has expired", api.Emails.To(leadEmail).Single(m => m.Subject.Contains(name)).Subject);
        var last = api.Emails.To(memberEmail).Last(m => m.Subject.Contains(name));
        Assert.Contains("has expired", last.Subject);
        Assert.Contains("/fieldplanner/trainings", last.PlainText);
        // Nobody else got anything.
        Assert.DoesNotContain(api.Emails.To(otherEmail), m => m.Subject.Contains(name));

        // Taken away, the training and its reminders go; then the kind can leave the list.
        (await lead.PutAsJsonAsync(trainingsOf, new { trainingTypeIds = Array.Empty<Guid>() })).EnsureSuccessStatusCode();
        Assert.Empty((await member.GetFromJsonAsync<MyTrainings>("/api/fieldplanner/trainings/mine", Json))!.Trainings);
        var db = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        Assert.False(await db.TrainingReminders.AnyAsync(r => r.RequiredTrainingId == mine.Id));
        Assert.Equal(HttpStatusCode.NoContent, (await master.DeleteAsync($"/api/fieldplanner/training-types/{type.Id}")).StatusCode);
    }
}
