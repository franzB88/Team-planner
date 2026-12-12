using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TeamPlanner.Api.Planner;

namespace TeamPlanner.Api.Data;

/// <summary>
/// Table mapping of Team Planner (schema <c>fieldplanner</c>). Its rows point to
/// departments, users and projects by id only: no foreign keys across schemas, so the module can
/// be moved to a database of its own (docs/decisions/0001-separate-app.md).
/// </summary>
public static class FieldPlannerModel
{
    public const string Schema = "fieldplanner";

    private static ValueConverter<List<T>?, string?> Json<T>() => new(
        v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => v == null ? null : JsonSerializer.Deserialize<List<T>>(v, (JsonSerializerOptions?)null));

    private static ValueComparer<List<T>?> Compare<T>() => new(
        (a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
        v => v == null ? 0 : v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
        v => v == null ? null : v.ToList());

    public static void Configure(ModelBuilder b)
    {
        b.Entity<PlannerDepartment>(e =>
        {
            e.ToTable("Departments", Schema);
            e.HasKey(x => x.DepartmentId);
            e.Property(x => x.DepartmentId).ValueGeneratedNever();
            e.Property(x => x.WorkingDaysPerWeek).HasDefaultValue(5).HasSentinel(5);
            e.Property(x => x.DefaultShare).HasPrecision(4, 2).HasDefaultValue(1m).HasSentinel(1m);
            e.HasIndex(x => x.TenantId);
        });

        b.Entity<CostCenter>(e =>
        {
            e.ToTable("CostCenters", Schema);
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.ShortCode).HasMaxLength(20);
            e.HasIndex(x => new { x.DepartmentId, x.Number }).IsUnique();
        });

        b.Entity<CodeLists>(e =>
        {
            e.ToTable("CodeLists", Schema);
            e.HasKey(x => x.TenantId);
            e.Property(x => x.TenantId).ValueGeneratedNever();
            // Short lists that are only ever read and written as a whole: kept as JSON text.
            e.Property(x => x.Functions).HasConversion(Json<CodeEntry>(), Compare<CodeEntry>());
            e.Property(x => x.Fields).HasConversion(Json<CodeEntry>(), Compare<CodeEntry>());
            e.Property(x => x.WbsAccounts).HasConversion(Json<CodeEntry>(), Compare<CodeEntry>());
        });

        b.Entity<PlannedPerson>(e =>
        {
            e.ToTable("PlannedPeople", Schema);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Company).HasMaxLength(200);
            // An account is one planned person.
            e.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        });

        b.Entity<TeamMember>(e =>
        {
            e.ToTable("TeamMembers", Schema);
            e.Property(x => x.FunctionCode).HasMaxLength(40);
            e.Property(x => x.RoleLabel).HasMaxLength(100);
            e.Property(x => x.Trades).HasConversion(Json<string>(), Compare<string>());
            // A person is in the team of a department once.
            e.HasIndex(x => new { x.DepartmentId, x.PlannedPersonId }).IsUnique();
            e.HasIndex(x => x.PlannedPersonId);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<WbsElement>(e =>
        {
            e.ToTable("WbsElements", Schema);
            e.Property(x => x.Account).HasMaxLength(20);
            e.Property(x => x.PlantSuffix).HasMaxLength(10);
            e.HasIndex(x => new { x.ProjectId, x.Account, x.PlantSuffix }).IsUnique();
        });

        b.Entity<Assignment>(e =>
        {
            e.ToTable("Assignments", Schema);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FunctionCode).HasMaxLength(40);
            e.Property(x => x.Trades).HasConversion(Json<string>(), Compare<string>());
            e.Property(x => x.StandardTaskIds).HasConversion(Json<Guid>(), Compare<Guid>());
            e.Property(x => x.Share).HasPrecision(4, 2);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.DepartmentId, x.LastDay });
            e.HasIndex(x => x.PlannedPersonId);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<WbsElement>().WithMany().HasForeignKey(x => x.WbsElementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CostCenter>().WithMany().HasForeignKey(x => x.CostCenterId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Travel>(e =>
        {
            e.ToTable("Travels", Schema);
            e.HasKey(x => x.AssignmentId);
            e.Property(x => x.AssignmentId).ValueGeneratedNever();
            e.Property(x => x.AccommodationName).HasMaxLength(200);
            e.Property(x => x.AccommodationPlace).HasMaxLength(200);
            e.Property(x => x.ArrivalMeans).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DepartureMeans).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.HoursOut).HasPrecision(4, 1);
            e.Property(x => x.HoursBack).HasPrecision(4, 1);
            e.Ignore(x => x.Complete);
            e.HasOne<Assignment>().WithOne().HasForeignKey<Travel>(x => x.AssignmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Stay>(e =>
        {
            e.ToTable("Stays", Schema);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.AccommodationName).HasMaxLength(200);
            e.Property(x => x.AccommodationPlace).HasMaxLength(200);
            e.Property(x => x.ArrivalMeans).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DepartureMeans).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.HoursOut).HasPrecision(4, 1);
            e.Property(x => x.HoursBack).HasPrecision(4, 1);
            e.Ignore(x => x.Complete);
            e.HasIndex(x => x.AssignmentId);
            e.HasOne<Assignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ChangeRecord>(e =>
        {
            e.ToTable("ChangeRecords", Schema);
            e.HasIndex(x => new { x.AssignmentId, x.SeenByLead });
            e.HasOne<Assignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CalendarFeed>(e =>
        {
            e.ToTable("CalendarFeeds", Schema);
            e.Property(x => x.TokenHash).HasMaxLength(32);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.PlannedPersonId);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StandardTask>(e =>
        {
            e.ToTable("StandardTasks", Schema);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Phase).HasMaxLength(50);
            e.Property(x => x.Anchor).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.DepartmentId);
        });

        b.Entity<TaskSet>(e =>
        {
            e.ToTable("TaskSets", Schema);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.StandardTaskIds).HasConversion(Json<Guid>(), Compare<Guid>());
            e.HasIndex(x => x.DepartmentId);
        });

        b.Entity<ProjectTaskSelection>(e =>
        {
            e.ToTable("ProjectTaskSelections", Schema);
            e.HasKey(x => new { x.ProjectId, x.DepartmentId });
            e.Property(x => x.StandardTaskIds).HasConversion(Json<Guid>(), Compare<Guid>());
        });

        b.Entity<PlannerTask>(e =>
        {
            e.ToTable("Tasks", Schema);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Phase).HasMaxLength(50);
            e.HasIndex(x => new { x.PlannedPersonId, x.Done });
            e.HasIndex(x => new { x.DepartmentId, x.Done });
            e.HasIndex(x => x.AssignmentId);
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Assignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Note).HasMaxLength(2000).HasDefaultValue("");
        });

        b.Entity<PlannerTaskFile>(e =>
        {
            e.ToTable("TaskFiles", Schema);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.TaskId);
            e.HasOne<PlannerTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PlanUpdate>(e =>
        {
            // No link to the assignment: the notice outlives a removed one.
            e.ToTable("Updates", Schema);
            e.Property(x => x.Number).UseIdentityColumn().Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
            e.Property(x => x.What).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Label).HasMaxLength(100);
            e.HasIndex(x => new { x.PlannedPersonId, x.Number });
            e.HasOne<PlannedPerson>().WithMany().HasForeignKey(x => x.PlannedPersonId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PersonalView>(e =>
        {
            e.ToTable("PersonalViews", Schema);
            e.HasKey(x => x.UserId);
        });

        b.Entity<MilestoneBasis>(e =>
        {
            e.ToTable("MilestoneBases", Schema);
            e.HasKey(x => new { x.ProjectId, x.DepartmentId });
            e.Property(x => x.Milestones).HasConversion(Json<ProjectMilestone>(), Compare<ProjectMilestone>());
        });

        TrainingModel.Configure(b);
        InstrumentModel.Configure(b);
    }
}
