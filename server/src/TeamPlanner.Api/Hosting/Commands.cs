using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Hosting;

/// <summary>
/// One-off administration commands, run as <c>dotnet TeamPlanner.Api.dll &lt;command&gt;</c> instead of
/// starting the web server:
/// <list type="bullet">
/// <item><c>migrate</c> – apply the migrations of Team Planner (schema <c>fieldplanner</c> only,
/// history in <c>fieldplanner.__TeamPlannerMigrations</c>). Never run on app start
/// (docs/deployment.md). The tables of OpTasks are never touched.</item>
/// </list>
/// </summary>
public static class Commands
{
    public static readonly string[] Names = ["migrate"];

    /// <summary>The first migration: exactly the tables Team Planner had as a module of OpTasks.</summary>
    public const string BaselineMigration = "20261212131332_Baseline";

    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var ct = CancellationToken.None;
        switch (args[0])
        {
            case "migrate":
                var db = sp.GetRequiredService<PlannerDbContext>();
                if (await AdoptTablesOfOpTasksAsync(db, ct))
                    Console.WriteLine($"Took over the existing Team Planner tables of OpTasks ({BaselineMigration}).");
                var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
                Console.WriteLine(pending.Count == 0 ? "No pending migrations." : $"Applying {pending.Count} migrations: {string.Join(", ", pending)}");
                await db.Database.MigrateAsync(ct);
                Console.WriteLine("Database is up to date.");
                return 0;
            default:
                Console.Error.WriteLine($"Unknown command '{args[0]}'.");
                return 2;
        }
    }

    /// <summary>
    /// The database of OpTasks already holds the tables of Team Planner, with their rows, created by
    /// the migrations of OpTasks until 2026-12-10 (docs/decisions/0001-separate-app.md). On the first
    /// run the baseline migration is marked as applied instead of creating them again; the later
    /// migrations then run as usual. Nothing changes when the history already has rows or the
    /// tables are not there (a new, empty database). Returns whether the baseline was marked.
    /// </summary>
    public static async Task<bool> AdoptTablesOfOpTasksAsync(PlannerDbContext db, CancellationToken ct)
    {
        if (!await db.Database.CanConnectAsync(ct)) return false; // no database yet: the migrations create it
        const string schema = FieldPlannerModel.Schema;
        const string history = PlannerDbContext.MigrationsHistoryTable;
        var product = typeof(DbContext).Assembly.GetName().Version?.ToString(3) ?? "10.0.0";
        // One batch in one transaction: create the history table if needed, then mark the
        // baseline only when the old tables exist and the history is empty.
        var sql =
            "SET XACT_ABORT ON; BEGIN TRANSACTION; DECLARE @adopted int = 0; " +
            $"IF OBJECT_ID(N'[{schema}].[PlannedPeople]') IS NOT NULL AND OBJECT_ID(N'[{schema}].[Assignments]') IS NOT NULL " +
            "BEGIN " +
            $"IF OBJECT_ID(N'[{schema}].[{history}]') IS NULL " +
            $"CREATE TABLE [{schema}].[{history}] ([MigrationId] nvarchar(150) NOT NULL CONSTRAINT [PK_{history}] PRIMARY KEY, [ProductVersion] nvarchar(32) NOT NULL); " +
            $"IF NOT EXISTS (SELECT 1 FROM [{schema}].[{history}] WITH (UPDLOCK, HOLDLOCK)) " +
            "BEGIN " +
            $"INSERT INTO [{schema}].[{history}] ([MigrationId], [ProductVersion]) VALUES (N'{BaselineMigration}', @product); " +
            "SET @adopted = 1; " +
            "END " +
            "END " +
            "COMMIT; SELECT @adopted AS [Value];";
        var adopted = await db.Database.SqlQueryRaw<int>(sql, new Microsoft.Data.SqlClient.SqlParameter("@product", product)).ToListAsync(ct);
        return adopted.FirstOrDefault() == 1;
    }
}
