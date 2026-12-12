using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TeamPlanner.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fieldplanner");

            migrationBuilder.CreateTable(
                name: "CodeLists",
                schema: "fieldplanner",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Functions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Fields = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    WbsAccounts = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodeLists", x => x.TenantId);
                });

            migrationBuilder.CreateTable(
                name: "CostCenters",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ShortCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CostCenters", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Departments",
                schema: "fieldplanner",
                columns: table => new
                {
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    WorkingDaysPerWeek = table.Column<int>(type: "int", nullable: false, defaultValue: 5),
                    DefaultShare = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false, defaultValue: 1m),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.DepartmentId);
                });

            migrationBuilder.CreateTable(
                name: "MilestoneBases",
                schema: "fieldplanner",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Milestones = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MilestoneBases", x => new { x.ProjectId, x.DepartmentId });
                });

            migrationBuilder.CreateTable(
                name: "PersonalViews",
                schema: "fieldplanner",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonalViews", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "PlannedPeople",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Company = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Internal = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlannedPeople", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProjectTaskSelections",
                schema: "fieldplanner",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StandardTaskIds = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectTaskSelections", x => new { x.ProjectId, x.DepartmentId });
                });

            migrationBuilder.CreateTable(
                name: "StandardTasks",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phase = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Anchor = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OffsetDays = table.Column<int>(type: "int", nullable: false),
                    Preselected = table.Column<bool>(type: "bit", nullable: false),
                    ForProject = table.Column<bool>(type: "bit", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StandardTasks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TaskSets",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    StandardTaskIds = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskSets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TrainingTypes",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WbsElements",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Account = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PlantSuffix = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WbsElements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CalendarFeeds",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalendarFeeds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CalendarFeeds_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Instruments",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NumberKey = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Area = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Manufacturer = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Accuracy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Range = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Responsible = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CalibrationKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CalibrationLab = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CertificateNumber = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IntervalMonths = table.Column<int>(type: "int", nullable: true),
                    LastCalibrated = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    HolderPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HolderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TakenOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Storage = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpectedBack = table.Column<DateOnly>(type: "date", nullable: true),
                    Order = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Invoice = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SourceId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Instruments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Instruments_PlannedPeople_HolderPersonId",
                        column: x => x.HolderPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "TeamMembers",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FunctionCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Trades = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RoleLabel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Admin = table.Column<bool>(type: "bit", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AddedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeamMembers_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Updates",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    What = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: false),
                    FirstDayBefore = table.Column<DateOnly>(type: "date", nullable: true),
                    LastDayBefore = table.Column<DateOnly>(type: "date", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Updates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Updates_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RequiredTrainings",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TrainingTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidUntilChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ValidUntilChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequiredTrainings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequiredTrainings_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RequiredTrainings_TrainingTypes_TrainingTypeId",
                        column: x => x.TrainingTypeId,
                        principalSchema: "fieldplanner",
                        principalTable: "TrainingTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Assignments",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WbsElementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CostCenterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FunctionCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Trades = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: false),
                    Share = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    DaysPerWeek = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StandardTaskIds = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    JobTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Assignments_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "fieldplanner",
                        principalTable: "CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Assignments_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Assignments_WbsElements_WbsElementId",
                        column: x => x.WbsElementId,
                        principalSchema: "fieldplanner",
                        principalTable: "WbsElements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentEvents",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InstrumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Person = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstrumentEvents_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalSchema: "fieldplanner",
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrainingReminders",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequiredTrainingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    Step = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingReminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingReminders_RequiredTrainings_RequiredTrainingId",
                        column: x => x.RequiredTrainingId,
                        principalSchema: "fieldplanner",
                        principalTable: "RequiredTrainings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChangeRecords",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FirstDayBefore = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDayBefore = table.Column<DateOnly>(type: "date", nullable: false),
                    FirstDayAfter = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDayAfter = table.Column<DateOnly>(type: "date", nullable: false),
                    SeenByLead = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChangeRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChangeRecords_Assignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "fieldplanner",
                        principalTable: "Assignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Stays",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccommodationName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AccommodationPlace = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ArrivalDay = table.Column<DateOnly>(type: "date", nullable: true),
                    ArrivalMeans = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DepartureDay = table.Column<DateOnly>(type: "date", nullable: true),
                    DepartureMeans = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    HoursOut = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    HoursBack = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    Position = table.Column<int>(type: "int", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stays_Assignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "fieldplanner",
                        principalTable: "Assignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Tasks",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StandardTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phase = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DueDay = table.Column<DateOnly>(type: "date", nullable: true),
                    Done = table.Column<bool>(type: "bit", nullable: false),
                    DoneAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false, defaultValue: ""),
                    ForProject = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Tasks_Assignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "fieldplanner",
                        principalTable: "Assignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Tasks_PlannedPeople_PlannedPersonId",
                        column: x => x.PlannedPersonId,
                        principalSchema: "fieldplanner",
                        principalTable: "PlannedPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Travels",
                schema: "fieldplanner",
                columns: table => new
                {
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccommodationName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AccommodationPlace = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ArrivalDay = table.Column<DateOnly>(type: "date", nullable: true),
                    ArrivalMeans = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DepartureDay = table.Column<DateOnly>(type: "date", nullable: true),
                    DepartureMeans = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    HoursOut = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    HoursBack = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Travels", x => x.AssignmentId);
                    table.ForeignKey(
                        name: "FK_Travels_Assignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "fieldplanner",
                        principalTable: "Assignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaskFiles",
                schema: "fieldplanner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskFiles_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalSchema: "fieldplanner",
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_CostCenterId",
                schema: "fieldplanner",
                table: "Assignments",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_DepartmentId_LastDay",
                schema: "fieldplanner",
                table: "Assignments",
                columns: new[] { "DepartmentId", "LastDay" });

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_PlannedPersonId",
                schema: "fieldplanner",
                table: "Assignments",
                column: "PlannedPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_ProjectId",
                schema: "fieldplanner",
                table: "Assignments",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_WbsElementId",
                schema: "fieldplanner",
                table: "Assignments",
                column: "WbsElementId");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarFeeds_PlannedPersonId",
                schema: "fieldplanner",
                table: "CalendarFeeds",
                column: "PlannedPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarFeeds_TokenHash",
                schema: "fieldplanner",
                table: "CalendarFeeds",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChangeRecords_AssignmentId_SeenByLead",
                schema: "fieldplanner",
                table: "ChangeRecords",
                columns: new[] { "AssignmentId", "SeenByLead" });

            migrationBuilder.CreateIndex(
                name: "IX_CostCenters_DepartmentId_Number",
                schema: "fieldplanner",
                table: "CostCenters",
                columns: new[] { "DepartmentId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_TenantId",
                schema: "fieldplanner",
                table: "Departments",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentEvents_InstrumentId_At",
                schema: "fieldplanner",
                table: "InstrumentEvents",
                columns: new[] { "InstrumentId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_Instruments_HolderPersonId",
                schema: "fieldplanner",
                table: "Instruments",
                column: "HolderPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Instruments_TenantId_NumberKey",
                schema: "fieldplanner",
                table: "Instruments",
                columns: new[] { "TenantId", "NumberKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPeople_TenantId_UserId",
                schema: "fieldplanner",
                table: "PlannedPeople",
                columns: new[] { "TenantId", "UserId" },
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RequiredTrainings_PlannedPersonId_TrainingTypeId",
                schema: "fieldplanner",
                table: "RequiredTrainings",
                columns: new[] { "PlannedPersonId", "TrainingTypeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequiredTrainings_TrainingTypeId",
                schema: "fieldplanner",
                table: "RequiredTrainings",
                column: "TrainingTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_RequiredTrainings_ValidUntil",
                schema: "fieldplanner",
                table: "RequiredTrainings",
                column: "ValidUntil");

            migrationBuilder.CreateIndex(
                name: "IX_StandardTasks_DepartmentId",
                schema: "fieldplanner",
                table: "StandardTasks",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Stays_AssignmentId",
                schema: "fieldplanner",
                table: "Stays",
                column: "AssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskFiles_TaskId",
                schema: "fieldplanner",
                table: "TaskFiles",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_AssignmentId",
                schema: "fieldplanner",
                table: "Tasks",
                column: "AssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_DepartmentId_Done",
                schema: "fieldplanner",
                table: "Tasks",
                columns: new[] { "DepartmentId", "Done" });

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_PlannedPersonId_Done",
                schema: "fieldplanner",
                table: "Tasks",
                columns: new[] { "PlannedPersonId", "Done" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskSets_DepartmentId",
                schema: "fieldplanner",
                table: "TaskSets",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMembers_DepartmentId_PlannedPersonId",
                schema: "fieldplanner",
                table: "TeamMembers",
                columns: new[] { "DepartmentId", "PlannedPersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeamMembers_PlannedPersonId",
                schema: "fieldplanner",
                table: "TeamMembers",
                column: "PlannedPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingReminders_RequiredTrainingId_ValidUntil_Step",
                schema: "fieldplanner",
                table: "TrainingReminders",
                columns: new[] { "RequiredTrainingId", "ValidUntil", "Step" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingReminders_Status_Day",
                schema: "fieldplanner",
                table: "TrainingReminders",
                columns: new[] { "Status", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingTypes_TenantId",
                schema: "fieldplanner",
                table: "TrainingTypes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Updates_PlannedPersonId_Number",
                schema: "fieldplanner",
                table: "Updates",
                columns: new[] { "PlannedPersonId", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_WbsElements_ProjectId_Account_PlantSuffix",
                schema: "fieldplanner",
                table: "WbsElements",
                columns: new[] { "ProjectId", "Account", "PlantSuffix" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CalendarFeeds",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "ChangeRecords",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "CodeLists",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Departments",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "InstrumentEvents",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "MilestoneBases",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "PersonalViews",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "ProjectTaskSelections",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "StandardTasks",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Stays",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "TaskFiles",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "TaskSets",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "TeamMembers",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "TrainingReminders",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Travels",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Updates",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Instruments",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Tasks",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "RequiredTrainings",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "Assignments",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "TrainingTypes",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "CostCenters",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "PlannedPeople",
                schema: "fieldplanner");

            migrationBuilder.DropTable(
                name: "WbsElements",
                schema: "fieldplanner");
        }
    }
}
