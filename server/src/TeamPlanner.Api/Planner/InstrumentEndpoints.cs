using Microsoft.AspNetCore.Mvc;
using TeamPlanner.Api.Common;
using TeamPlanner.Api.OpTasks;

namespace TeamPlanner.Api.Planner;

/// <summary>
/// HTTP endpoints of the measuring instruments of Team Planner (docs/field-planner.md, "Measuring
/// instruments"), inside the group of <see cref="FieldPlannerEndpoints"/>, so they are refused
/// while the installation has no Team Planner.
/// </summary>
public static class InstrumentEndpoints
{
    public static void MapInstrumentEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/instruments", async (HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            return Results.Ok(await instruments.ListAsync(actor, permissions.CanManageInstruments(actor, roles), permissions.CanImportInstruments(actor, roles), ct));
        }).WithSummary("Every measuring instrument with its calibration and who has it, and what the signed-in person may do with them.");

        group.MapGet("/instruments.xlsx", async (HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanManageInstruments(actor, roles)) return Results.Forbid();
            var list = await instruments.ListAsync(actor, true, false, ct);
            return Results.File(InstrumentSheet.Export(list.Instruments.OrderBy(i => i.SourceId ?? int.MaxValue)), Workbooks.ContentType, $"instruments-{instruments.Today():yyyy-MM-dd}.xlsx");
        }).WithSummary("Every instrument as an Excel workbook with the columns of the SharePoint list, in the order of its ID (new ones last), to bring that list up to date (managers).");

        group.MapGet("/instruments/{id:guid}", async (Guid id, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            return await instruments.DetailAsync(actor.TenantId, id, ct) is { } detail ? Results.Ok(detail) : Error(InstrumentErrors.NotFound);
        }).WithSummary("One instrument with its history (taken, returned, calibration).");

        group.MapPost("/instruments/take", async (TakeInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            var roles = await access.RolesAsync(actor, ct);
            if (!permissions.CanOpenFieldPlanner(actor, roles)) return Results.Forbid();
            var result = await instruments.TakeAsync(actor, body, permissions.CanManageInstruments(actor, roles), ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Take an instrument by its inventory number into the own inventory; managers may book it for a planned person.");

        group.MapPost("/instruments/return", async (ReturnInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanOpenFieldPlanner(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.ReturnAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Return an instrument by its inventory number to its storage place (or the place given).");

        group.MapPost("/instruments/calibration", async (SendToCalibrationInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanManageInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.SendToCalibrationAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(new { Count = result.Value }) : Error(result.Error!);
        }).WithSummary("Send several instruments to calibration at once (managers).");

        group.MapPost("/instruments/delete", async (DeleteInstrumentsInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanImportInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.DeleteAsync(actor, body, ct);
            return result.Succeeded ? Results.Ok(new { Count = result.Value }) : Error(result.Error!);
        }).WithSummary("Delete several instruments with their history (master admins).");

        group.MapPost("/instruments/{id:guid}/calibrated", async (Guid id, CalibratedInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanManageInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.CalibratedAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("An instrument is back from calibration, valid until the new date (managers).");

        group.MapPost("/instruments", async (InstrumentInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments, IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanManageInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.PutAsync(actor, null, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Add an instrument (managers).");

        group.MapPut("/instruments/{id:guid}", async (Guid id, InstrumentInput body, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanManageInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            var result = await instruments.PutAsync(actor, id, body, ct);
            return result.Succeeded ? Results.Ok(new { Id = result.Value }) : Error(result.Error!);
        }).WithSummary("Change an instrument, its calibration or its status (managers).");

        group.MapPost("/instruments/import", async ([FromQuery] bool? apply, HttpContext http, PlannerAccessService access, PlannerInstrumentService instruments,
            IPermissionService permissions, CancellationToken ct) =>
        {
            var actor = http.User.ToActor();
            if (!permissions.CanImportInstruments(actor, await access.RolesAsync(actor, ct))) return Results.Forbid();
            if (http.Request.ContentLength > InstrumentSheet.MaxBytes) return ApiResults.Error(StatusCodes.Status413PayloadTooLarge, InstrumentErrors.NotAWorkbook);
            using var buffer = new MemoryStream();
            await http.Request.Body.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            var read = InstrumentSheet.Read(buffer);
            if (!read.Succeeded) return ApiResults.Error(StatusCodes.Status400BadRequest, read.Error!);
            return Results.Ok(await instruments.ImportAsync(actor, read.Value!, apply == true, ct));
        }).WithMetadata(new RequestSizeLimitAttribute(InstrumentSheet.MaxBytes)).Accepts<Stream>("application/octet-stream")
            .WithSummary("Read the Excel export of the instrument list (.xlsx as request body) and show what would change; ?apply=true takes it over (master admins).");
    }

    private static IResult Error(string code) => ApiResults.Error(code switch
    {
        InstrumentErrors.NotFound or InstrumentErrors.PersonNotFound => StatusCodes.Status404NotFound,
        InstrumentErrors.NumberExists or InstrumentErrors.NotAvailable or InstrumentErrors.CalibrationExpired or InstrumentErrors.NotLent or InstrumentErrors.NotPlanned
            => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    }, code);
}
