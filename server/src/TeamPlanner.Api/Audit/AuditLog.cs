using System.Text.Json;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Common;

/// <summary>One entry of the audit log of Team Planner (table <c>fieldplanner.AuditEvents</c>), append-only.</summary>
public sealed class AuditEvent
{
    public long Id { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public Guid? TenantId { get; init; }

    /// <summary>The OpTasks account that acted.</summary>
    public Guid? ActorUserId { get; init; }

    public required string Action { get; init; }
    public string? SubjectType { get; init; }
    public string? SubjectId { get; init; }
    public string? IpAddress { get; init; }

    /// <summary>What changed, as JSON.</summary>
    public string? Details { get; init; }
}

/// <summary>The actions written to the audit log.</summary>
public static class AuditActions
{
    /// <summary>Somebody signed in with Entra ID.</summary>
    public const string SignedIn = "auth.signed_in";
    /// <summary>A master admin switched Team Planner on or off for a department.</summary>
    public const string FieldPlannerDepartmentSwitched = "fieldplanner.department.switched";
    /// <summary>Somebody was added to or taken out of the team of a department, changed, linked to an account or merged.</summary>
    public const string FieldPlannerTeamChanged = "fieldplanner.team.changed";
    public const string FieldPlannerCodesChanged = "fieldplanner.codes.changed";
    public const string FieldPlannerPlanChanged = "fieldplanner.plan.changed";
    /// <summary>A measuring instrument was taken, returned, sent to calibration, changed or imported.</summary>
    public const string FieldPlannerInstrumentsChanged = "fieldplanner.instruments.changed";
    /// <summary>A project was entered into the project register or changed there.</summary>
    public const string RegisterProjectChanged = "fieldplanner.register.changed";
}

/// <summary>Writes the audit log.</summary>
public interface IAuditLog
{
    /// <summary>Adds an event to the current unit of work. The caller saves.</summary>
    void Record(string action, Guid? tenantId, Guid? actorUserId, string? subjectType = null,
        string? subjectId = null, object? details = null);
}

/// <inheritdoc />
public sealed class AuditLog(PlannerDbContext db, TimeProvider clock, IHttpContextAccessor http) : IAuditLog
{
    /// <inheritdoc />
    public void Record(string action, Guid? tenantId, Guid? actorUserId, string? subjectType = null,
        string? subjectId = null, object? details = null)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = clock.GetUtcNow(),
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = action,
            SubjectType = subjectType,
            SubjectId = subjectId,
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            Details = details is null ? null : JsonSerializer.Serialize(details),
        });
    }
}
