using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace TeamPlanner.Api.OpTasks;

// What Team Planner reads of the OpTasks database (docs/opTasks-data.md). Only the columns used here
// are mapped. These tables belong to OpTasks: they are excluded from the migrations of this app,
// which never creates, changes or drops them.

public enum CompanyKind
{
    Internal,
    External,
    Supplier,
    DurrWorld,
}

public enum UserStatus
{
    Invited,
    Active,
    Deactivated,
}

public enum ProjectStatus
{
    Active,
    Closed,
}

/// <summary>An OpTasks account (<c>identity.Users</c>). Read only.</summary>
public sealed class User
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? DepartmentId { get; init; }
    public string Email { get; init; } = "";
    public string NormalizedEmail { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public UserStatus Status { get; init; }
    public bool IsAdmin { get; init; }
    public bool IsMasterAdmin { get; init; }
    public DateTimeOffset? RemovedAt { get; init; }
}

/// <summary>A company of OpTasks (<c>identity.Companies</c>). Read only.</summary>
public sealed class Company
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public string Name { get; init; } = "";
    public CompanyKind Kind { get; init; }
}

/// <summary>A department of OpTasks (<c>identity.Departments</c>). Read only.</summary>
public sealed class Department
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public required string Name { get; init; }
    public string Code { get; init; } = "";
    public Guid? ParentId { get; init; }
}

/// <summary>A head of a department (<c>identity.DepartmentHeads</c>). Read only.</summary>
public sealed class DepartmentHead
{
    public Guid DepartmentId { get; init; }
    public Guid UserId { get; init; }
}

/// <summary>A milestone of a project with its date, if known.</summary>
public sealed record ProjectMilestone(string Name, DateOnly? Date);

/// <summary>
/// A project of the OpTasks project register (<c>projects.Projects</c>). Team Planner reads every
/// project and writes only projects that stand in the register alone (<see cref="InUse"/> false,
/// entered by a department head here) and the milestones of those.
/// </summary>
public sealed class Project
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Customer { get; set; }
    public string? Site { get; set; }
    public string? Number { get; set; }
    public ProjectStatus Status { get; set; }
    public List<ProjectMilestone>? Milestones { get; set; }

    /// <summary>Used in OpTasks. False: only in the register, until OpTasks takes it over.</summary>
    public bool InUse { get; set; } = true;
    public string? LeadingEntity { get; set; }
    public string? CustomerInitials { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedByUserId { get; init; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>The standards of OpTasks (<c>organization.ProjectStandards</c>): trades and milestones. Read only.</summary>
public sealed class ProjectStandards
{
    public Guid TenantId { get; init; }
    public List<string> Trades { get; init; } = [];
    public string? TradeItems { get; init; }
    public List<string>? Milestones { get; init; }
}


public static class OpTasksModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("Users", "identity", t => t.ExcludeFromMigrations());
            e.Property(x => x.Status).HasConversion<string>();
        });
        b.Entity<Company>(e =>
        {
            e.ToTable("Companies", "identity", t => t.ExcludeFromMigrations());
            e.Property(x => x.Kind).HasConversion<string>();
        });
        b.Entity<Department>(e => e.ToTable("Departments", "identity", t => t.ExcludeFromMigrations()));
        b.Entity<DepartmentHead>(e =>
        {
            e.ToTable("DepartmentHeads", "identity", t => t.ExcludeFromMigrations());
            e.HasKey(x => new { x.DepartmentId, x.UserId });
        });
        b.Entity<Project>(e =>
        {
            e.ToTable("Projects", "projects", t => t.ExcludeFromMigrations());
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.InUse).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.Milestones).HasConversion(
                v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => v == null ? null : JsonSerializer.Deserialize<List<ProjectMilestone>>(v, (JsonSerializerOptions?)null),
                new ValueComparer<List<ProjectMilestone>?>((a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
                    v => v == null ? 0 : v.Aggregate(0, (h, x) => HashCode.Combine(h, x)), v => v == null ? null : v.ToList()));
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        b.Entity<ProjectStandards>(e =>
        {
            e.ToTable("ProjectStandards", "organization", t => t.ExcludeFromMigrations());
            e.HasKey(x => x.TenantId);
            e.Property(x => x.Trades).HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>(),
                new ValueComparer<List<string>>((a, c) => a!.SequenceEqual(c!), v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)), v => v.ToList()));
            e.Property(x => x.Milestones).HasConversion(
                v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => v == null ? null : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null),
                new ValueComparer<List<string>?>((a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
                    v => v == null ? 0 : v.Aggregate(0, (h, x) => HashCode.Combine(h, x)), v => v == null ? null : v.ToList()));
        });
        b.Entity<StoredFile>(e =>
        {
            e.ToTable("StoredFiles", "files", t => t.ExcludeFromMigrations());
            e.Property(x => x.Container).HasConversion<string>();
        });
    }
}
