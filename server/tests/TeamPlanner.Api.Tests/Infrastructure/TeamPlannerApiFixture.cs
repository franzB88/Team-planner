using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.Data;
using TeamPlanner.Api.Hosting;
using Testcontainers.MsSql;

namespace TeamPlanner.Api.Tests.Infrastructure;

/// <summary>
/// Starts a real SQL Server in Docker (Testcontainers), creates the OpTasks tables Team Planner
/// reads (Infrastructure/OpTasksTables.sql), applies the migrations of Team Planner and hosts the
/// API in memory. People sign in through the development sign-in (no Entra ID in tests); OpTasks
/// itself is stood in for by rows written straight into its tables (<see cref="OpTasksRows"/>).
/// </summary>
public sealed class TeamPlannerApiFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@ppm.test";

    /// <summary>Kept so that the tests read as before; Team Planner has no passwords.</summary>
    public const string AdminPassword = "";

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly string _fileRoot = Path.Combine(Path.GetTempPath(), "tp-tests-" + Guid.NewGuid().ToString("N"));

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public CapturingEmailSender Emails { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public OpTasksRows OpTasks { get; private set; } = null!;
    public string DatabaseConnectionString => _sql.GetConnectionString() + ";Database=tp_tests";
    public string ServerConnectionString => _sql.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        Factory = CreateFactory();
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PlannerDbContext>().Database.MigrateAsync();
        await CreateOpTasksTablesAsync(DatabaseConnectionString);
        OpTasks = new OpTasksRows(DatabaseConnectionString, Clock);
        await OpTasks.SeedAsync(AdminEmail);
    }

    /// <summary>Creates the OpTasks tables Team Planner reads in an existing database.</summary>
    public static async Task CreateOpTasksTablesAsync(string connectionString)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Infrastructure", "OpTasksTables.sql"));
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(script, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A host with extra settings, sharing the same database.</summary>
    public WebApplicationFactory<Program> CreateFactory(IDictionary<string, string?>? settings = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            // Development: the sign-in by email is only offered there.
            b.UseEnvironment("Development");
            b.UseSetting("ConnectionStrings:Planner", DatabaseConnectionString);
            b.UseSetting("App:PublicBaseUrl", "https://teamplanner.test");
            b.UseSetting("App:OpTasksBaseUrl", "https://optasks.test");
            b.UseSetting("Auth:CookieName", "tp_session");
            b.UseSetting("Auth:CookieSecure", "false");
            b.UseSetting("Auth:DevSignIn", "true");
            b.UseSetting("Entra:TenantId", "");
            b.UseSetting("Entra:ClientId", "");
            b.UseSetting("OpTasks:BaseUrl", "");
            b.UseSetting("Files:Provider", "Local");
            b.UseSetting("Files:LocalRootPath", _fileRoot);
            b.UseSetting("Email:Provider", "Pickup");
            // Tests run the reminders themselves, so that nothing is sent behind their back.
            b.UseSetting("Reminders:Enabled", "false");
            foreach (var (k, v) in settings ?? new Dictionary<string, string?>()) b.UseSetting(k, v);
            b.ConfigureTestServices(s =>
            {
                s.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
                s.Replace(ServiceDescriptor.Singleton<IEmailSender>(Emails));
            });
        });

    /// <summary>A browser-like client with its own cookie jar and the client header.</summary>
    public HttpClient CreateClient(WebApplicationFactory<Program>? factory = null)
    {
        var client = (factory ?? Factory).CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost"),
        });
        client.DefaultRequestHeaders.Add(ClientHeaderMiddleware.HeaderName, "tests");
        return client;
    }

    /// <summary>A client of <paramref name="factory"/> signed in as the OpTasks account with this email.</summary>
    public async Task<HttpClient> SignInAsync(string email, WebApplicationFactory<Program>? factory = null)
    {
        var client = CreateClient(factory);
        (await client.PostAsJsonAsync("/api/auth/dev-signin", new { email })).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>A client signed in as the master admin of OpTasks.</summary>
    public Task<HttpClient> AdminClientAsync() => SignInAsync(AdminEmail);

    /// <summary>A new active OpTasks account (named "Test Person"), of the own company unless another is given.</summary>
    public async Task<(Guid Id, string Email, string Password)> NewUserAsync(bool isAdmin = false, string language = "en",
        bool isManager = false, Guid? companyId = null)
    {
        var email = $"user-{Guid.NewGuid():N}@ppm.test";
        var id = await OpTasks.UserAsync(email, "Test", "Person", companyId, isAdmin: isAdmin, isManager: isManager, language: language);
        return (id, email, "");
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _sql.DisposeAsync();
        if (Directory.Exists(_fileRoot)) Directory.Delete(_fileRoot, recursive: true);
    }
}

/// <summary>
/// Writes rows into the OpTasks tables as OpTasks would (accounts, companies, departments,
/// projects), because in the tests there is no OpTasks next to Team Planner.
/// </summary>
public sealed class OpTasksRows(string connectionString, TimeProvider clock)
{
    public Guid TenantId { get; } = Guid.NewGuid();
    public Guid OwnCompanyId { get; } = Guid.NewGuid();
    public Guid AdminId { get; private set; }

    public async Task SeedAsync(string adminEmail)
    {
        await RunAsync("INSERT INTO [identity].[Companies] (Id, TenantId, Name, Kind, CreatedAt) VALUES (@id, @tenant, N'Dürr Brasil', N'Internal', @now)",
            ("@id", OwnCompanyId));
        AdminId = await UserAsync(adminEmail, "Test", "Admin", OwnCompanyId, isAdmin: true, isMasterAdmin: true);
    }

    /// <summary>A company of this kind (Internal, DurrWorld, External, Supplier).</summary>
    public async Task<Guid> CompanyAsync(string kind)
    {
        var id = Guid.NewGuid();
        await RunAsync("INSERT INTO [identity].[Companies] (Id, TenantId, Name, Kind, CreatedAt) VALUES (@id, @tenant, @name, @kind, @now)",
            ("@id", id), ("@name", $"{kind} {id:N}"[..20]), ("@kind", kind));
        return id;
    }

    public async Task<Guid> UserAsync(string email, string firstName, string lastName, Guid? companyId = null, bool isAdmin = false,
        bool isMasterAdmin = false, bool isManager = false, string language = "en", string status = "Active")
    {
        var id = Guid.NewGuid();
        await RunAsync("""
            INSERT INTO [identity].[Users] (Id, TenantId, CompanyId, Email, NormalizedEmail, DisplayName, FirstName, LastName, Language, Status,
                IsAdmin, IsManager, IsMasterAdmin, FailedLoginCount, CreatedAt)
            VALUES (@id, @tenant, @company, @email, @normalized, @display, @first, @last, @language, @status, @admin, @manager, @master, 0, @now)
            """,
            ("@id", id), ("@company", companyId ?? OwnCompanyId), ("@email", email), ("@normalized", email.Trim().ToLowerInvariant()),
            ("@display", $"{firstName} {lastName}"), ("@first", firstName), ("@last", lastName), ("@language", language), ("@status", status),
            ("@admin", isAdmin || isMasterAdmin), ("@manager", isManager), ("@master", isMasterAdmin));
        return id;
    }

    /// <summary>A department of OpTasks with these heads; returns its id.</summary>
    public async Task<Guid> DepartmentAsync(string name, params Guid[] heads)
    {
        var id = Guid.NewGuid();
        await RunAsync("INSERT INTO [identity].[Departments] (Id, TenantId, Name) VALUES (@id, @tenant, @name)", ("@id", id), ("@name", name));
        foreach (var head in heads)
            await RunAsync("INSERT INTO [identity].[DepartmentHeads] (DepartmentId, UserId) VALUES (@id, @user)", ("@id", id), ("@user", head));
        return id;
    }

    /// <summary>Deactivates an account, as an OpTasks admin does.</summary>
    public Task DeactivateAsync(Guid userId) =>
        RunAsync("UPDATE [identity].[Users] SET Status = N'Deactivated', DeactivatedAt = @now WHERE Id = @id", ("@id", userId));

    /// <summary>Takes a project of the register over into OpTasks, as an OpTasks admin does.</summary>
    public Task TakeOverAsync(Guid projectId, string name) =>
        RunAsync("UPDATE [projects].[Projects] SET InUse = 1, Name = @name WHERE Id = @id", ("@id", projectId), ("@name", name));

    /// <summary>How many audit entries of this action name this subject in their details or subject.</summary>
    public async Task<int> AuditCountAsync(string action, string subject)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM [fieldplanner].[AuditEvents] WHERE Action = @action AND (SubjectId = @subject OR Details LIKE N'%' + @subject + N'%')", connection);
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@subject", subject);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private async Task RunAsync(string sql, params (string Name, object Value)[] values)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@now", clock.GetUtcNow());
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>Collects sent emails in memory.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    public Task<string?> SendAsync(EmailMessage message, CancellationToken ct)
    {
        Sent.Enqueue(message);
        return Task.FromResult<string?>(Guid.NewGuid().ToString());
    }

    public IReadOnlyList<EmailMessage> To(string email) =>
        Sent.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).ToList();
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<TeamPlannerApiFixture>
{
    public const string Name = "api";
}
