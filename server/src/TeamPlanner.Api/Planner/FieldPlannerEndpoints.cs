using Microsoft.AspNetCore.Mvc;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;

namespace TeamPlanner.Api.Planner;

public sealed record PlannerActivationRequest(bool Active);

/// <summary>The entry of the list of planned people that stays when two are made one.</summary>
public sealed record MergeRequest(Guid IntoId);

/// <summary>
/// HTTP endpoints of Team Planner under <c>/api/fieldplanner</c> (docs/field-planner.md). While
/// the installation has no Team Planner every call but <c>/access</c> is refused with
/// <see cref="FieldPlannerErrors.ModuleOff"/>; <c>/access</c> then says so, because every signed-in
/// client asks it to know whether to show the entry.
/// </summary>
public static class FieldPlannerEndpoints
{
    public static void MapFieldPlannerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/fieldplanner/access", async (HttpContext http, PlannerAccessService access, CancellationToken ct) =>
                Results.Ok(await access.AccessAsync(http.User.ToActor(), ct)))
            .WithTags("Team Planner").WithSummary("What the signed-in person is in Team Planner: whether the installation has it, whether they may open it, the departments they plan and the teams they are in.");

        var group = app.MapGroup("/api/fieldplanner").WithTags("Team Planner").AddEndpointFilter(SwitchedOnAsync);

        group.MapGet("/departments", async (HttpContext http, PlannerAccessService access, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanActivateFieldPlanner(actor, await access.RolesAsync(actor, ct))
                ? Results.Ok(await access.DepartmentsAsync(actor.TenantId, ct))
                : Results.Forbid();
        }).WithSummary("Every department with whether it uses Team Planner (master admins).");

        group.MapPut("/departments/{id:guid}", async (Guid id, PlannerActivationRequest body, HttpContext http, PlannerAccessService access,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanActivateFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await access.SetActiveAsync(actor, id, body.Active, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : ApiResults.Error(StatusCodes.Status404NotFound, result.Error!);
        }).WithSummary("Switch Team Planner on or off for a department (master admins). Its heads plan it then; nothing is deleted when it is switched off.");

        group.MapGet("/projects", async (HttpContext http, PlannerAccessService access, PlannerProjectService register, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            return permissions.CanReadProjectRegister(actor, roles)
                ? Results.Ok(await register.ListAsync(actor, permissions.CanEnterRegisterProjects(actor, roles), ct))
                : Results.Forbid();
        }).WithSummary("The project register: every project of the installation, also the ones the rest of the app does not use yet (leads and master admins).");

        group.MapPost("/projects", async (PlannerProjectInput body, HttpContext http, PlannerAccessService access, PlannerProjectService register,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanEnterRegisterProjects(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await register.EnterAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : ProjectErrors.Result(result.Error!);
        }).WithSummary("Enter a project into the register, optionally with milestone dates (leads). The rest of the app shows it once it is taken over under Admin > Projects > New project.");

        group.MapPut("/projects/{id:guid}", async (Guid id, PlannerProjectInput body, HttpContext http, PlannerAccessService access, PlannerProjectService register,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanEnterRegisterProjects(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await register.ChangeAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : ProjectErrors.Result(result.Error!);
        }).WithSummary("Change a project that only stands in the register (leads). A project the rest of the app uses is edited there: 409 project_in_use.");

        group.MapGet("/codes", async (HttpContext http, PlannerAccessService access, PlannerTeamService teams, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            return permissions.CanOpenFieldPlanner(actor, roles)
                ? Results.Ok(await teams.CodesAsync(actor.TenantId, permissions.CanKeepPlannerLists(actor, roles), ct))
                : Results.Forbid();
        }).WithSummary("The code lists of the installation (functions, fields, WBS accounts) and the standard trades a function code names as plants.");

        group.MapPut("/codes", async (PlannerCodesInput body, HttpContext http, PlannerAccessService access, PlannerTeamService teams, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanKeepPlannerLists(actor, roles)) return Results.Forbid();
            var result = await teams.SetCodesAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(await teams.CodesAsync(actor.TenantId, true, ct)) : Error(result.Error!);
        }).WithSummary("Replace the code lists (master admins). Codes already written in function codes stay as they are.");

        group.MapGet("/people", async (string? q, HttpContext http, PlannerAccessService access, PlannerTeamService teams, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanSearchPlannedPeople(actor, await access.RolesAsync(actor, ct))
                ? Results.Ok(await teams.CandidatesAsync(actor.TenantId, q, ct))
                : Results.Forbid();
        }).WithSummary("Whom a lead can add to a team: the list of planned people and the accounts not planned yet, searched by name or company (at most 30).");

        group.MapGet("/companies", async (HttpContext http, PlannerAccessService access, PeopleDirectory directory, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanSearchPlannedPeople(actor, await access.RolesAsync(actor, ct))
                ? Results.Ok((await directory.CompaniesAsync(actor.TenantId, ct)).Where(c => c.Kind != nameof(CompanyKind.Supplier)).ToList())
                : Results.Forbid();
        }).WithSummary("The companies a person without access can be invited into: all but suppliers (leads).");

        group.MapPost("/people/{id:guid}/merge", async (Guid id, MergeRequest body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepPlannerLists(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await teams.MergeAsync(actor, id, body.IntoId, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Make two entries of the list of planned people one: everything of the person without access {id} goes to intoId (master admins).");

        group.MapTrainingEndpoints();
        group.MapInstrumentEndpoints();

        var team = group.MapGroup("/departments/{id:guid}");

        team.MapGet("/team", async (Guid id, HttpContext http, PlannerAccessService access, PlannerTeamService teams, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            // Whoever keeps the lists of the department changes its cost centers and settings; only a lead changes the team.
            var keeps = permissions.CanKeepDepartmentLists(actor, roles, id);
            var plans = permissions.CanPlanDepartment(actor, roles, id);
            var master = permissions.CanKeepPlannerLists(actor, roles);
            if (!keeps && !master) return Results.Forbid();
            return await teams.TeamAsync(actor.TenantId, id, keeps, plans, plans || master, ct) is { } response ? Results.Ok(response) : Error(FieldPlannerErrors.DepartmentNotFound);
        }).WithSummary("The team of a department with function codes, its cost centers and settings (its leads; master admins read).");

        team.MapPost("/team", async (Guid id, TeamMemberInput body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.AddAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Add somebody to the team: an entry of the list of planned people, an account, or a new person without access (name, company). That is the invitation into Team Planner.");

        team.MapPut("/team/{memberId:guid}", async (Guid id, Guid memberId, TeamMemberInput body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.ChangeAsync(actor, id, memberId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Change the function code and role label of a team member; name and company of a person without access.");

        team.MapDelete("/team/{memberId:guid}", async (Guid id, Guid memberId, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.RemoveAsync(actor, id, memberId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Take somebody out of the team. The entry in the list of planned people stays.");

        team.MapPost("/team/{memberId:guid}/invite", async (Guid id, Guid memberId, PlannerInvitationInput body, HttpContext http, PlannerAccessService access,
            PlannerTeamService teams, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.InviteAsync(actor, id, memberId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Invite a person without access: the normal invitation is sent and the account linked to the entry, which keeps everything planned. An email that has an account is linked without an invitation.");

        team.MapPut("/settings", async (Guid id, PlannerSettings body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.SetSettingsAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Working days per week (5, 6, 7) and the share a new assignment starts with (above 0 up to 1); the leads.");

        team.MapPost("/cost-centers", async (Guid id, CostCenterInput body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.PutCostCenterAsync(actor, id, null, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Add a cost center of the department (number, name, short code); the leads.");

        team.MapPut("/cost-centers/{centerId:guid}", async (Guid id, Guid centerId, CostCenterInput body, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.PutCostCenterAsync(actor, id, centerId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Change a cost center.");

        team.MapDelete("/cost-centers/{centerId:guid}", async (Guid id, Guid centerId, HttpContext http, PlannerAccessService access, PlannerTeamService teams,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await teams.RemoveCostCenterAsync(actor, id, centerId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a cost center.");

        // ---- step 4: the plan

        team.MapGet("/schedule", async (Guid id, DateOnly? from, DateOnly? to, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            var whole = permissions.CanReadDepartmentPlan(actor, roles, id);
            if (!whole && !permissions.CanReadOwnPlan(actor, roles, id)) return Results.Forbid();
            var first = from ?? Planning.WeekStart(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)).AddDays(-14);
            var response = await schedule.ScheduleAsync(actor, id, first, to ?? first.AddDays(182), permissions.CanPlanDepartment(actor, roles, id),
                whole ? null : actor.UserId, permissions.CanReadTravel(actor, roles, id), ct);
            return response is not null ? Results.Ok(response) : Error(FieldPlannerErrors.DepartmentNotFound);
        }).WithSummary("The plan of a department between two days: its leads, its internal team members and master admins the whole team, an external only the own line.");

        team.MapPost("/assignments", async (Guid id, AssignmentInput body, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await schedule.AddAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Plan a position: work in a project or on a cost center, with or without a person, or vacation or training of a person.");

        team.MapPut("/assignments/{assignmentId:guid}", async (Guid id, Guid assignmentId, AssignmentInput body, HttpContext http, PlannerAccessService access,
            PlannerScheduleService schedule, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await schedule.ChangeAsync(actor, id, assignmentId, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Change a position: days, share, person, project.");

        team.MapDelete("/assignments/{assignmentId:guid}", async (Guid id, Guid assignmentId, HttpContext http, PlannerAccessService access,
            PlannerScheduleService schedule, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await schedule.RemoveAsync(actor, id, assignmentId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a position.");

        group.MapGet("/utilisation", async (DateOnly? from, int? weeks, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanReadUtilisation(actor, roles)) return Results.Forbid();
            return Results.Ok(await schedule.UtilisationAsync(actor, roles.LeadOf, from ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), weeks ?? 53, ct));
        }).WithSummary("The utilisation plan of every department that uses Team Planner, per week in days and percent (leads and master admins).");

        group.MapGet("/projects/{projectId:guid}/wbs", async (Guid projectId, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanReadProjectRegister(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            return await schedule.WbsAsync(actor.TenantId, projectId, ct) is { } list ? Results.Ok(list) : Error(FieldPlannerErrors.ProjectNotFound);
        }).WithSummary("The WBS elements of a project.");

        group.MapPost("/projects/{projectId:guid}/wbs", async (Guid projectId, WbsElementInput body, HttpContext http, PlannerAccessService access,
            PlannerScheduleService schedule, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanEnterRegisterProjects(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await schedule.AddWbsAsync(actor, projectId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Add a WBS element to a project: an account of the code list and a plant suffix (leads).");

        group.MapDelete("/projects/{projectId:guid}/wbs/{wbsId:guid}", async (Guid projectId, Guid wbsId, HttpContext http, PlannerAccessService access,
            PlannerScheduleService schedule, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanEnterRegisterProjects(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await schedule.RemoveWbsAsync(actor, projectId, wbsId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a WBS element nothing is planned on.");

        // ---- step 5: refinement by the team member

        team.MapGet("/assignments/{assignmentId:guid}", async (Guid id, Guid assignmentId, HttpContext http, PlannerAccessService access, PlannerRefinementService refinement,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            var whole = permissions.CanReadDepartmentPlan(actor, roles, id);
            if (!whole && !permissions.CanReadOwnPlan(actor, roles, id)) return Results.Forbid();
            var detail = await refinement.DetailAsync(actor, id, assignmentId, whole, permissions.CanReadTravel(actor, roles, id), permissions.CanPlanDepartment(actor, roles, id), ct);
            return detail is not null ? Results.Ok(detail) : Error(FieldPlannerErrors.AssignmentNotFound);
        }).WithSummary("What belongs to one assignment: the travel data (the person, the team and its leads), the moves by the team member, and what the person who asks may do.");

        team.MapPut("/assignments/{assignmentId:guid}/days", async (Guid id, Guid assignmentId, AssignmentDaysInput body, HttpContext http, PlannerAccessService access,
            PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanReadOwnPlan(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await refinement.MoveOwnAsync(actor, id, assignmentId, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("The team member moves or shortens the own assignment: no approval, no notice; the lead sees it highlighted until opened.");

        team.MapPost("/office-days", async (Guid id, AssignmentDaysInput body, HttpContext http, PlannerAccessService access,
            PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanReadOwnPlan(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await refinement.AddOwnOfficeAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("The team member enters the days they come to the office: no approval, no notice.");

        team.MapDelete("/office-days/{assignmentId:guid}", async (Guid id, Guid assignmentId, HttpContext http, PlannerAccessService access,
            PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanReadOwnPlan(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await refinement.RemoveOwnOfficeAsync(actor, id, assignmentId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("The team member takes the own days in the office out again.");

        team.MapPut("/assignments/{assignmentId:guid}/stays", async (Guid id, Guid assignmentId, StaysInput body, HttpContext http, PlannerAccessService access,
            PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanReadTravel(actor, roles, id)) return Results.Forbid();
            var result = await refinement.SetStaysAsync(actor, id, assignmentId, body, permissions.CanPlanDepartment(actor, roles, id), ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Enter the travel data of an assignment, one entry per stay on site (replaces what was there): the person themselves; the lead for a person without access.");

        team.MapPost("/assignments/{assignmentId:guid}/seen", async (Guid id, Guid assignmentId, HttpContext http, PlannerAccessService access,
            PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            await refinement.SeenAsync(actor, id, assignmentId, ct);
            return Results.NoContent();
        }).WithSummary("The lead has opened a moved assignment: its highlight ends.");

        group.MapGet("/calendar", async (HttpContext http, PlannerAccessService access, PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            return Results.Ok(await refinement.FeedAsync(actor, ct));
        }).WithSummary("Whether the person has a calendar address for the own assignments.");

        group.MapPost("/calendar", async (HttpContext http, PlannerAccessService access, PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await refinement.NewFeedAsync(actor, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("A new calendar address for the own assignments; it is shown once and replaces the address before.");

        group.MapDelete("/calendar", async (HttpContext http, PlannerAccessService access, PlannerRefinementService refinement, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            await refinement.RevokeFeedAsync(actor, ct);
            return Results.NoContent();
        }).WithSummary("Revoke the calendar address.");

        // Calendar programs cannot sign in: the secret token in the address is the key. Project and days only.
        group.MapGet("/calendar/{token}.ics", async (string token, PlannerRefinementService refinement, CancellationToken ct) =>
                await refinement.CalendarAsync(token, ct) is { } calendar ? Results.Text(calendar, "text/calendar; charset=utf-8") : Results.NotFound())
            .AllowAnonymous().WithSummary("The own assignments, vacation and training as an iCalendar feed (address with a secret token).");

        // ---- step 6: planning tasks

        group.MapGet("/tasks/mine", async (HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            return Results.Ok(await tasks.MineAsync(actor, ct));
        }).WithSummary("The own planning tasks, and next to them the person's open tasks, permits and checks of the rest of the app (read only).");

        group.MapPut("/tasks/{taskId:guid}/done", async (Guid taskId, TaskDoneInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var result = await tasks.SetDoneAsync(actor, taskId, body.Done, roles.LeadOf, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Tick a planning task or take the tick back: the person whose task it is, or a lead of its department.");

        group.MapGet("/tasks/{taskId:guid}", async (Guid taskId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            return await tasks.DetailAsync(actor, taskId, roles.LeadOf, permissions.CanKeepPlannerLists(actor, roles), ct) is { } detail
                ? Results.Ok(detail) : Error(FieldPlannerErrors.TaskNotFound);
        }).WithSummary("One planning task with its note and attachments: the person whose task it is and the leads of its department; master admins read.");

        group.MapPut("/tasks/{taskId:guid}", async (Guid taskId, PlannerTaskChange body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var result = await tasks.ChangeAsync(actor, taskId, body, roles.LeadOf, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Change title, due day and note of a planning task: a lead of its department.");

        group.MapPut("/tasks/{taskId:guid}/person", async (Guid taskId, TaskHandOverInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var result = await tasks.HandOverAsync(actor, taskId, body.PersonId, roles.LeadOf, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Hand a task of the whole project to somebody else of the team: a lead of its department or the person who has it.");

        group.MapPost("/tasks/{taskId:guid}/files", async (Guid taskId, [FromQuery] string? fileName, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
                IPermissionService permissions, CancellationToken ct) =>
            {
                var actor = http.User.ToActor();
                var roles = await access.RolesAsync(actor, ct);
                if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
                if (http.Request.ContentLength > PlannerTaskService.MaxFileBytes) return ApiResults.Error(StatusCodes.Status413PayloadTooLarge, FieldPlannerErrors.TaskFileTooLarge);
                var result = await tasks.AttachAsync(actor, taskId, fileName, http.Request.Body, roles.LeadOf, ct);
                return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
            })
            .WithMetadata(new RequestSizeLimitAttribute(PlannerTaskService.MaxFileBytes))
            .Accepts<Stream>("application/octet-stream")
            .WithSummary("Attach a picture (JPEG, PNG, WebP), a PDF or a Word, Excel or PowerPoint file to a planning task: the file as request body. The person whose task it is, or a lead.");

        group.MapDelete("/tasks/{taskId:guid}/files/{fileId:guid}", async (Guid taskId, Guid fileId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var result = await tasks.DetachAsync(actor, taskId, fileId, roles.LeadOf, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Take an attachment off a planning task: whoever attached it, or a lead.");

        team.MapGet("/tasks", async (Guid id, Guid? projectId, Guid? personId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanPlanDepartment(actor, roles, id) && !permissions.CanKeepPlannerLists(actor, roles)) return Results.Forbid();
            return Results.Ok(await tasks.OfDepartmentAsync(actor.TenantId, id, projectId, personId, ct));
        }).WithSummary("The planning tasks of a department: the open ones and what was ticked in the last two weeks; with projectId or personId all tasks of that project or person (its leads; master admins read).");

        team.MapGet("/standard-tasks", async (Guid id, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            var keeps = permissions.CanKeepDepartmentLists(actor, roles, id);
            if (!keeps && !permissions.CanKeepPlannerLists(actor, roles)) return Results.Forbid();
            return Results.Ok(await tasks.StandardAsync(actor.TenantId, id, keeps, ct));
        }).WithSummary("The standard tasks of a department and its task sets.");

        team.MapGet("/projects/{projectId:guid}/task-selection", async (Guid id, Guid projectId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            return await tasks.SelectionAsync(actor.TenantId, id, projectId, ct) is { } selection ? Results.Ok(selection) : Error(FieldPlannerErrors.ProjectNotFound);
        }).WithSummary("Which standard tasks the department gives in a project.");

        team.MapPost("/tasks", async (Guid id, PlannerTaskInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.AddAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Give a planning task to somebody of the team: an individual one, or a standard task of the department.");

        team.MapDelete("/tasks/{taskId:guid}", async (Guid id, Guid taskId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.RemoveAsync(actor, id, taskId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a planning task.");

        team.MapPost("/standard-tasks", async (Guid id, StandardTaskInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.PutStandardAsync(actor, id, null, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Add a standard task.");

        team.MapPut("/standard-tasks/{taskId:guid}", async (Guid id, Guid taskId, StandardTaskInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.PutStandardAsync(actor, id, taskId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Change a standard task.");

        team.MapDelete("/standard-tasks/{taskId:guid}", async (Guid id, Guid taskId, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepDepartmentLists(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.RemoveStandardAsync(actor, id, taskId, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a standard task; tasks people already have stay.");

        team.MapPut("/projects/{projectId:guid}/task-selection", async (Guid id, Guid projectId, TaskSelectionInput body, HttpContext http, PlannerAccessService access, PlannerTaskService tasks, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await tasks.SetSelectionAsync(actor, id, projectId, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Choose the standard tasks the department gives in a project.");

        // ---- step 7: notices, the person's own arrangement, moved milestones, Excel

        group.MapGet("/updates", async (HttpContext http, PlannerAccessService access, PlannerNoticeService notices, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct)) ? Results.Ok(await notices.MineAsync(actor, ct)) : Results.Forbid();
        }).WithSummary("The notices of the signed-in person: a lead planned them, changed or removed their assignment (the last 90 days, newest first).");

        group.MapPost("/updates/read", async (HttpContext http, PlannerAccessService access, PlannerNoticeService notices, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            await notices.ReadAsync(actor, ct);
            return Results.NoContent();
        }).WithSummary("Mark the own notices as read.");

        group.MapGet("/view", async (HttpContext http, PlannerAccessService access, PlannerNoticeService notices, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct)) ? Results.Ok(await notices.ViewAsync(actor, ct)) : Results.Forbid();
        }).WithSummary("How the signed-in person arranged Team Planner: tiles of the start page, view, zoom and filter of the schedule, order of the lines.");

        group.MapPut("/view", async (PersonalViewData body, HttpContext http, PlannerAccessService access, PlannerNoticeService notices, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await notices.SetViewAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Keep the own arrangement. It never changes what the person may see.");

        group.MapDelete("/view", async (HttpContext http, PlannerAccessService access, PlannerNoticeService notices, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            return Results.Ok((await notices.SetViewAsync(actor, null, ct)).Value);
        }).WithSummary("Reset: bring the standard arrangement back.");

        team.MapGet("/milestone-proposals", async (Guid id, HttpContext http, PlannerAccessService access, PlannerMilestoneService milestones, IPermissionService permissions,
            CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id) ? Results.Ok(await milestones.ProposalsAsync(actor, id, ct)) : Results.Forbid();
        }).WithSummary("The project milestones that moved since the department planned with them, each with the positions that would move by the same days (leads).");

        team.MapPost("/milestone-proposals", async (Guid id, MilestoneShiftInput body, HttpContext http, PlannerAccessService access, PlannerMilestoneService milestones,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await milestones.ApplyAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Moved = result.Value }) : Error(result.Error!);
        }).WithSummary("Confirm a proposal: move the positions named and take the new milestone date over; with no positions nothing moves and the proposal is closed.");

        team.MapGet("/schedule.xlsx", async (Guid id, DateOnly? from, DateOnly? to, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanPlanDepartment(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var first = Planning.WeekStart(from ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            var plan = await schedule.ScheduleAsync(actor, id, first, to ?? first.AddDays(53 * 7 - 1), canEdit: true, onlyUserId: null, readsTravel: false, ct);
            return plan is null ? Error(FieldPlannerErrors.DepartmentNotFound)
                : Results.File(PlannerWorkbook.Schedule(plan), Workbooks.ContentType, $"schedule-{first:yyyy-MM-dd}.xlsx");
        }).WithSummary("The schedule of the department as an Excel workbook: every position and the planned days per person and week (leads). No travel data.");

        team.MapGet("/utilisation.xlsx", async (Guid id, DateOnly? from, int? weeks, HttpContext http, PlannerAccessService access, PlannerScheduleService schedule,
            IPermissionService permissions, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanReadUtilisation(actor, roles)) return Results.Forbid();
            var first = from ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var plan = (await schedule.UtilisationAsync(actor, roles.LeadOf, first, weeks ?? 53, ct)).Departments.FirstOrDefault(d => d.DepartmentId == id);
            return plan is null ? Error(FieldPlannerErrors.DepartmentNotFound)
                : Results.File(PlannerWorkbook.Utilisation(plan), Workbooks.ContentType, $"utilisation-{Planning.WeekStart(first):yyyy-MM-dd}.xlsx");
        }).WithSummary("The utilisation plan of a department as an Excel workbook, one row per week (leads and master admins).");
    }

    /// <summary>Maps an error code of Team Planner, or of a service it calls, to an HTTP status.</summary>
    private static IResult Error(string code) => ApiResults.Error(code switch
    {
        FieldPlannerErrors.DepartmentNotFound or FieldPlannerErrors.MemberNotFound or FieldPlannerErrors.PersonNotFound or FieldPlannerErrors.CostCenterNotFound
            or FieldPlannerErrors.ProjectNotFound or FieldPlannerErrors.AssignmentNotFound or FieldPlannerErrors.WbsNotFound or FieldPlannerErrors.TaskNotFound or FieldPlannerErrors.StandardTaskNotFound or FieldPlannerErrors.ProposalNotFound
            or AccountErrors.NoAccount => StatusCodes.Status404NotFound,
        FieldPlannerErrors.AlreadyInTeam or FieldPlannerErrors.PersonExists or FieldPlannerErrors.HasAccount or FieldPlannerErrors.CostCenterExists
            or FieldPlannerErrors.ProjectInUse or FieldPlannerErrors.WbsInUse or FieldPlannerErrors.CostCenterInUse or FieldPlannerErrors.MemberPlanned or FieldPlannerErrors.TaskFilesFull or AccountErrors.Deactivated
            => StatusCodes.Status409Conflict,
        FieldPlannerErrors.TaskFileNotAllowed => StatusCodes.Status415UnsupportedMediaType,
        _ => StatusCodes.Status400BadRequest,
    }, code);

    /// <summary>Refuses every call while the installation has no Team Planner, as a function switched off in a project is refused.</summary>
    private static async ValueTask<object?> SwitchedOnAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.RequestServices.GetRequiredService<PlannerAccessService>().Enabled
            ? await next(context)
            : ApiResults.Error(StatusCodes.Status409Conflict, FieldPlannerErrors.ModuleOff);
}
