using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// HTTP endpoints of the mandatory trainings of Team Planner (docs/field-planner.md, "Mandatory
/// trainings"), inside the group of <see cref="FieldPlannerEndpoints"/>, so they are refused while
/// the installation has no Team Planner.
/// </summary>
public static class TrainingEndpoints
{
    public static void MapTrainingEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/training-types", async (HttpContext http, PlannerAccessService access, PlannerTrainingService trainings, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))
                ? Results.Ok(await trainings.TypesAsync(actor.TenantId, ct))
                : Results.Forbid();
        }).WithSummary("The mandatory trainings of the installation (NR-10, NR-35 ...), each with how many people must hold it.");

        group.MapPost("/training-types", async (TrainingTypeInput body, HttpContext http, PlannerAccessService access, PlannerTrainingService trainings,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepPlannerLists(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await trainings.PutTypeAsync(actor, null, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Add a training to the list (master admins).");

        group.MapPut("/training-types/{id:guid}", async (Guid id, TrainingTypeInput body, HttpContext http, PlannerAccessService access, PlannerTrainingService trainings,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepPlannerLists(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await trainings.PutTypeAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(result.Value) : Error(result.Error!);
        }).WithSummary("Rename a training or change its description (master admins).");

        group.MapDelete("/training-types/{id:guid}", async (Guid id, HttpContext http, PlannerAccessService access, PlannerTrainingService trainings,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanKeepPlannerLists(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await trainings.RemoveTypeAsync(actor, id, ct);
            return result.Succeeded ? Results.NoContent() : Error(result.Error!);
        }).WithSummary("Remove a training nobody has to hold (master admins); 409 training_in_use otherwise.");

        group.MapGet("/trainings/mine", async (HttpContext http, PlannerAccessService access, PlannerTrainingService trainings, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            return permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))
                ? Results.Ok(await trainings.MineAsync(actor, ct))
                : Results.Forbid();
        }).WithSummary("The mandatory trainings of the signed-in person with their validity and state.");

        group.MapPut("/trainings/{id:guid}/valid-until", async (Guid id, ValidUntilInput body, HttpContext http, PlannerAccessService access, PlannerTrainingService trainings,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var training = await trainings.FindAsync(actor.TenantId, id, ct);
            if (training is null) return Error(FieldPlannerErrors.TrainingNotFound);
            // The person enters it; a lead of one of the person's teams may enter it for them.
            var allowed = await trainings.IsOwnAsync(actor, training, ct)
                || (await trainings.DepartmentsOfAsync(training, ct)).Any(d => permissions.CanAssignTrainings(actor, roles, d));
            if (!allowed) return Results.Forbid();
            var result = await trainings.SetValidUntilAsync(actor, id, body.ValidUntil, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Enter until when a training is valid (the person, or a lead of one of the person's teams). Null takes the date out.");

        var team = group.MapGroup("/departments/{id:guid}");

        team.MapGet("/trainings", async (Guid id, HttpContext http, PlannerAccessService access, PlannerTrainingService trainings, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanReadTeamTrainings(actor, roles, id)) return Results.Forbid();
            return await trainings.TeamAsync(actor.TenantId, id, permissions.CanAssignTrainings(actor, roles, id), ct) is { } response
                ? Results.Ok(response)
                : Error(FieldPlannerErrors.DepartmentNotFound);
        }).WithSummary("Every person of the team with their mandatory trainings and validities (its leads; master admins read).");

        team.MapPut("/people/{personId:guid}/trainings", async (Guid id, Guid personId, PersonTrainingsInput body, HttpContext http, PlannerAccessService access,
            PlannerTrainingService trainings, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanAssignTrainings(actor, await access.RolesAsync(actor, ct), id)) return Results.Forbid();
            var result = await trainings.SetForPersonAsync(actor, id, personId, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Set which trainings a person of the team must hold; what is sent replaces what was there (its leads).");
    }

    private static IResult Error(string code) => ApiResults.Error(code switch
    {
        FieldPlannerErrors.TrainingNotFound or FieldPlannerErrors.MemberNotFound or FieldPlannerErrors.DepartmentNotFound => StatusCodes.Status404NotFound,
        FieldPlannerErrors.TrainingExists or FieldPlannerErrors.TrainingInUse => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    }, code);
}
