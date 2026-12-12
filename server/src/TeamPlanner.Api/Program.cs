using TeamPlanner.Api.Hosting;
using TeamPlanner.Api.Planner;

// Team Planner API host. Serves the REST API under /api and the built web client (wwwroot) for
// every other path. See docs/architecture.md.
var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPlanner();

var app = builder.Build();

if (args.Length > 0 && Commands.Names.Contains(args[0]))
    return await Commands.RunAsync(app, args);

app.UseMiddleware<MaintenanceModeMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseExceptionHandler();
app.UseStatusCodePages();

var webFiles = StaticWebFiles.Options();
app.UseDefaultFiles();
app.UsePrecompressedWebFiles(app.Environment.WebRootFileProvider);
app.UseStaticFiles(webFiles);

app.UseMiddleware<ClientHeaderMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
app.MapGet("/health/version", () => Results.Json(new { version = AppVersion.Current })).AllowAnonymous().ExcludeFromDescription();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapSignInEndpoints();
app.MapFieldPlannerEndpoints();
app.MapLocalFileEndpoints();

// Unknown /api paths are 404; everything else is a client-side route of the web client.
app.MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallbackToFile("index.html", webFiles).AllowAnonymous();

await app.RunAsync();
return 0;

/// <summary>Entry point type, visible to the integration tests (WebApplicationFactory).</summary>
public partial class Program;
