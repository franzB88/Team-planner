namespace TeamPlanner.Api.Common;

/// <summary>Result of an operation that can fail with an error code the web client translates.</summary>
public readonly record struct Outcome<T>(T? Value, string? Error)
{
    public bool Succeeded => Error is null;
    public static Outcome<T> Ok(T value) => new(value, null);
    public static Outcome<T> Fail(string error) => new(default, error);
}

/// <summary>Uniform error bodies: <c>{ "code": "…" }</c>. The web client translates the code.</summary>
public static class ApiResults
{
    public static IResult Error(int status, string code) => Results.Json(new ApiError(code), statusCode: status);
}

/// <summary>Error body of every failed API call.</summary>
public sealed record ApiError(string Code);

/// <summary>Content type of the Excel workbooks the app gives out.</summary>
public static class Workbooks
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}

/// <summary>General settings (configuration section <c>App</c>).</summary>
public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Public URL of the web client, used to build links in emails.</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5174";

    /// <summary>Public URL of OpTasks, for the links to a person's open OpTasks tasks.</summary>
    public string OpTasksBaseUrl { get; set; } = "http://localhost:5173";
}

/// <summary>Maintenance mode (configuration section <c>Maintenance</c>): every request but <c>/health</c> gets 503.</summary>
public sealed class MaintenanceOptions
{
    public const string Section = "Maintenance";
    public bool Enabled { get; set; }
}

/// <summary>
/// The installation the app runs for (configuration section <c>Installation</c>), the same values
/// as the OpTasks installation whose people and projects it reads. Defaults: Dürr Brasil.
/// </summary>
public sealed class InstallationOptions
{
    public const string Section = "Installation";
    public const string BrasiliaTimeZone = "America/Sao_Paulo";

    /// <summary>Name of the app as users see it: header, emails.</summary>
    public string Name { get; set; } = "Team Planner";

    /// <summary>IANA time zone of "today". Brasília time by default.</summary>
    public string TimeZone { get; set; } = BrasiliaTimeZone;

    /// <summary>The configured time zone; Brasília time is known also without time zone data.</summary>
    public TimeZoneInfo Zone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (Exception e) when (e is (TimeZoneNotFoundException or InvalidTimeZoneException) && TimeZone == BrasiliaTimeZone)
        {
            return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");
        }
    }
}

/// <summary>Settings of the reminder emails about mandatory trainings (configuration section <c>Reminders</c>).</summary>
public sealed class ReminderEmailOptions
{
    public const string Section = "Reminders";

    /// <summary>Off on instances that must not send, e.g. a restore test.</summary>
    public bool Enabled { get; set; } = true;

    public int MaxAttempts { get; set; } = 6;

    /// <summary>Local time of the installation at which reminders go out.</summary>
    public TimeOnly ReminderAt { get; set; } = new(8, 0);

    /// <summary>How often the trainings are checked for reminders that are due.</summary>
    public TimeSpan ReminderInterval { get; set; } = TimeSpan.FromMinutes(2);
}

/// <summary>State of one reminder email.</summary>
public enum DueReminderStatus
{
    Pending,
    Sent,
    /// <summary>Not sent on purpose: the person is not active any more, or the day has passed.</summary>
    Skipped,
    /// <summary>Given up after repeated errors.</summary>
    Failed,
}
