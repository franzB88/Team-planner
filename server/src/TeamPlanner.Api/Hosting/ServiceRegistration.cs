using System.Text.Json.Serialization;
using Azure.Communication.Email;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using TeamPlanner.Api.Data;
using TeamPlanner.Api.Planner;

namespace TeamPlanner.Api.Hosting;

/// <summary>Registers all services of Team Planner.</summary>
public static class ServiceRegistration
{
    public static void AddTeamPlanner(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var config = builder.Configuration;

        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddProblemDetails();
        services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(365));
        services.AddOpenApi();

        services.Configure<AppOptions>(config.GetSection(AppOptions.Section));
        services.Configure<MaintenanceOptions>(config.GetSection(MaintenanceOptions.Section));
        services.Configure<InstallationOptions>(config.GetSection(InstallationOptions.Section));

        AddDatabase(services, config);
        services.AddSignIn(config, builder.Environment);
        AddFiles(services, config);
        AddEmail(services, config);

        // OpTasks: people, departments and projects come from its tables; open tasks from its key API.
        services.Configure<OpTasksOptions>(config.GetSection(OpTasksOptions.Section));
        services.AddHttpClient<OpenTasksClient>(c =>
        {
            c.Timeout = TimeSpan.FromSeconds(10);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("TeamPlanner");
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<DepartmentService>();
        services.AddScoped<PeopleDirectory>();
        services.AddScoped<ProjectService>();
        services.AddScoped<ProjectStandardsService>();

        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<IPermissionService, PermissionService>();
        services.Configure<FieldPlannerOptions>(config.GetSection(FieldPlannerOptions.Section));
        services.AddScoped<PlannerAccessService>().AddScoped<PlannerProjectService>().AddScoped<PlannerTeamService>().AddScoped<PlannerScheduleService>()
            .AddScoped<PlannerRefinementService>().AddScoped<PlannerTaskService>().AddScoped<PlannerNoticeService>().AddScoped<PlannerMilestoneService>()
            .AddScoped<PlannerTrainingService>().AddScoped<TrainingReminderService>().AddScoped<PlannerInstrumentService>();
        services.Configure<ReminderEmailOptions>(config.GetSection(ReminderEmailOptions.Section));
        services.AddHostedService<TrainingReminderWorker>();

        services.AddHealthChecks().AddDbContextCheck<PlannerDbContext>("database", tags: ["ready"]);
    }

    private static void AddDatabase(IServiceCollection services, IConfiguration config)
    {
        // The database of OpTasks. In Azure the connection string uses "Authentication=Active
        // Directory Managed Identity" with the identity of the Team Planner web app (no password).
        var connectionString = config.GetConnectionString("Planner")
            ?? throw new InvalidOperationException("Connection string 'Planner' is not configured.");
        services.AddDbContext<PlannerDbContext>(o => o.UseSqlServer(connectionString, sql =>
        {
            sql.EnableRetryOnFailure(5);
            sql.MigrationsHistoryTable(PlannerDbContext.MigrationsHistoryTable, FieldPlannerModel.Schema);
        }));
    }

    private static void AddFiles(IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection(FileStorageOptions.Section);
        services.Configure<FileStorageOptions>(section);
        var files = section.Get<FileStorageOptions>() ?? new FileStorageOptions();
        switch (files.Provider)
        {
            case "Local":
                services.AddSingleton<IBlobStore, LocalBlobStore>();
                break;
            case "AzureBlob":
                services.AddSingleton(_ => !string.IsNullOrEmpty(files.BlobConnectionString)
                    ? new BlobServiceClient(files.BlobConnectionString)
                    : new BlobServiceClient(new Uri(files.BlobServiceUri
                        ?? throw new InvalidOperationException("Files:BlobServiceUri is not configured.")), new DefaultAzureCredential()));
                services.AddSingleton<AzureBlobStore>();
                services.AddSingleton<IBlobStore>(sp => sp.GetRequiredService<AzureBlobStore>());
                break;
            default:
                throw new InvalidOperationException($"Unknown Files:Provider '{files.Provider}'.");
        }

        services.AddScoped<FileService>();
    }

    private static void AddEmail(IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection(EmailOptions.Section);
        services.Configure<EmailOptions>(section);
        var email = section.Get<EmailOptions>() ?? new EmailOptions();
        services.AddSingleton<EmailTemplates>();
        switch (email.Provider)
        {
            case "Pickup":
                services.AddSingleton<IEmailSender, PickupDirectoryEmailSender>();
                break;
            case "AzureCommunication":
                services.AddSingleton(_ => new EmailClient(new Uri(email.AzureCommunicationEndpoint
                    ?? throw new InvalidOperationException("Email:AzureCommunicationEndpoint is not configured.")), new DefaultAzureCredential()));
                services.AddSingleton<IEmailSender, AzureCommunicationEmailSender>();
                break;
            default:
                throw new InvalidOperationException($"Unknown Email:Provider '{email.Provider}'.");
        }
    }
}
