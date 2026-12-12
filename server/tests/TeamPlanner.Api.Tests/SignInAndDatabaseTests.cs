using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamPlanner.Api.Data;
using TeamPlanner.Api.Hosting;
using TeamPlanner.Api.Tests.Infrastructure;

namespace TeamPlanner.Api.Tests;

/// <summary>Sign-in with an OpTasks account, and taking over the tables Team Planner had in OpTasks.</summary>
[Collection(ApiCollection.Name)]
public sealed class SignInAndDatabaseTests(TeamPlannerApiFixture api)
{
    private sealed record Me(Guid Id, string DisplayName, string Email, bool IsMasterAdmin, bool IsInternal);

    [Fact]
    public async Task Only_an_active_OpTasks_account_signs_in()
    {
        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/me")).StatusCode);
        var refused = await anonymous.PostAsJsonAsync("/api/auth/dev-signin", new { email = $"nobody-{Guid.NewGuid():N}@ppm.test" });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var (id, email, _) = await api.NewUserAsync();
        using var client = await api.SignInAsync(email.ToUpperInvariant());
        var me = (await client.GetFromJsonAsync<Me>("/api/me"))!;
        Assert.True(me is { DisplayName: "Test Person", IsMasterAdmin: false, IsInternal: true } && me.Id == id);

        using var master = await api.AdminClientAsync();
        Assert.True((await master.GetFromJsonAsync<Me>("/api/me"))!.IsMasterAdmin);

        // An external person signs in too; Team Planner decides what they see.
        var external = await api.OpTasks.CompanyAsync("External");
        var guest = $"guest-{Guid.NewGuid():N}@ppm.test";
        await api.OpTasks.UserAsync(guest, "Guest", "Person", external);
        using var guestClient = await api.SignInAsync(guest);
        Assert.False((await guestClient.GetFromJsonAsync<Me>("/api/me"))!.IsInternal);

        // Invited (not yet accepted) and deactivated accounts do not.
        var invited = $"invited-{Guid.NewGuid():N}@ppm.test";
        await api.OpTasks.UserAsync(invited, "Not", "Yet", status: "Invited");
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.PostAsJsonAsync("/api/auth/dev-signin", new { email = invited })).StatusCode);
        await api.OpTasks.DeactivateAsync(id);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.PostAsJsonAsync("/api/auth/dev-signin", new { email })).StatusCode);

        // A running session ends at the next check after the account is deactivated.
        api.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Without_Entra_ID_settings_the_sign_in_page_says_so_and_changes_need_the_client_header()
    {
        using var anonymous = api.CreateClient();
        var signIn = await anonymous.GetAsync("/auth/signin");
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        Assert.Equal("/signin-refused?reason=not_configured", signIn.Headers.Location!.OriginalString);

        var (_, email, _) = await api.NewUserAsync();
        using var client = await api.SignInAsync(email);
        client.DefaultRequestHeaders.Remove(ClientHeaderMiddleware.HeaderName);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/auth/signout", null)).StatusCode);
    }

    [Fact]
    public async Task The_tables_of_OpTasks_are_taken_over_with_their_rows_and_never_created_twice()
    {
        var connection = api.ServerConnectionString + ";Database=tp_takeover_" + Guid.NewGuid().ToString("N")[..8];
        await using var factory = api.CreateFactory(new Dictionary<string, string?> { ["ConnectionStrings:Planner"] = connection });
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();

        // As OpTasks left the database: the Team Planner tables with a row, but no history of Team Planner.
        await db.Database.MigrateAsync(Commands.BaselineMigration);
        await db.Database.ExecuteSqlRawAsync("DROP TABLE [fieldplanner].[__TeamPlannerMigrations]");
        var tenant = Guid.NewGuid();
        await db.Database.ExecuteSqlRawAsync("INSERT INTO [fieldplanner].[CostCenters] (Id, TenantId, DepartmentId, Number, Name, ShortCode) VALUES (NEWID(), {0}, NEWID(), N'4711', N'Kept', N'')", tenant);

        Assert.True(await Commands.AdoptTablesOfOpTasksAsync(db, CancellationToken.None));
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal("Kept", (await db.CostCenters.AsNoTracking().SingleAsync(c => c.TenantId == tenant)).Name);
        Assert.Equal(0, await db.AuditEvents.CountAsync());

        // A second run changes nothing.
        Assert.False(await Commands.AdoptTablesOfOpTasksAsync(db, CancellationToken.None));
        await db.Database.EnsureDeletedAsync();
    }
}
