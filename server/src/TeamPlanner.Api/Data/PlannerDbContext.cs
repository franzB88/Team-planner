using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Planner;

namespace TeamPlanner.Api.Data;

/// <summary>
/// The database of Team Planner: its own tables in the schema <c>fieldplanner</c> (the ones it had
/// as a module of OpTasks, with all their rows) and, read only, the OpTasks tables it needs
/// (<see cref="OpTasksModel"/>). The migrations of this app only ever touch the schema
/// <c>fieldplanner</c>; their history is kept in <c>fieldplanner.__TeamPlannerMigrations</c>.
/// </summary>
public sealed class PlannerDbContext(DbContextOptions<PlannerDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__TeamPlannerMigrations";

    // Read from OpTasks
    public DbSet<User> Users => Set<User>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<DepartmentHead> DepartmentHeads => Set<DepartmentHead>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectStandards> ProjectStandards => Set<ProjectStandards>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    // Team Planner
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<PlannerDepartment> PlannerDepartments => Set<PlannerDepartment>();
    public DbSet<PlannedPerson> PlannedPeople => Set<PlannedPerson>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<CostCenter> CostCenters => Set<CostCenter>();
    public DbSet<CodeLists> PlannerCodeLists => Set<CodeLists>();
    public DbSet<WbsElement> WbsElements => Set<WbsElement>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<Travel> Travels => Set<Travel>();
    public DbSet<Stay> Stays => Set<Stay>();
    public DbSet<PlannerTaskFile> PlannerTaskFiles => Set<PlannerTaskFile>();
    public DbSet<ChangeRecord> ChangeRecords => Set<ChangeRecord>();
    public DbSet<CalendarFeed> CalendarFeeds => Set<CalendarFeed>();
    public DbSet<StandardTask> StandardTasks => Set<StandardTask>();
    public DbSet<TaskSet> TaskSets => Set<TaskSet>();
    public DbSet<ProjectTaskSelection> ProjectTaskSelections => Set<ProjectTaskSelection>();
    public DbSet<PlannerTask> PlannerTasks => Set<PlannerTask>();
    public DbSet<PlanUpdate> PlanUpdates => Set<PlanUpdate>();
    public DbSet<PersonalView> PersonalViews => Set<PersonalView>();
    public DbSet<MilestoneBasis> MilestoneBases => Set<MilestoneBasis>();
    public DbSet<TrainingType> TrainingTypes => Set<TrainingType>();
    public DbSet<RequiredTraining> RequiredTrainings => Set<RequiredTraining>();
    public DbSet<TrainingReminder> TrainingReminders => Set<TrainingReminder>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<InstrumentEvent> InstrumentEvents => Set<InstrumentEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        OpTasksModel.Configure(modelBuilder);
        FieldPlannerModel.Configure(modelBuilder);
        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.ToTable("AuditEvents", FieldPlannerModel.Schema);
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.SubjectType).HasMaxLength(50);
            e.Property(x => x.SubjectId).HasMaxLength(100);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.HasIndex(x => new { x.TenantId, x.OccurredAt });
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as text, as OpTasks does: readable in SQL and safe when new values are added.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
