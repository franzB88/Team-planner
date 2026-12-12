using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Hosting;

/// <summary>
/// Sign-in settings (configuration section <c>Auth</c>). Team Planner has no passwords of its own:
/// people sign in with Microsoft Entra ID and are matched by email to their OpTasks account
/// (docs/decisions/0001-separate-app.md).
/// </summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>Name of the session cookie. <c>__Host-</c> needs HTTPS; development uses another name.</summary>
    public string CookieName { get; set; } = "__Host-tp_session";

    /// <summary>Whether the cookie is sent over HTTPS only (off only for local development over http).</summary>
    public bool CookieSecure { get; set; } = true;

    /// <summary>How long a session lasts without use.</summary>
    public TimeSpan SessionIdle { get; set; } = TimeSpan.FromHours(10);

    /// <summary>How often a running session is checked against the OpTasks account (removed, deactivated, rights).</summary>
    public TimeSpan RecheckEvery { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Sign-in by email without Entra ID, for local development and the integration tests only.
    /// Refused outside the Development environment, whatever this says.
    /// </summary>
    public bool DevSignIn { get; set; }
}

/// <summary>The Entra ID directory and app registration (configuration section <c>Entra</c>).</summary>
public sealed class EntraOptions
{
    public const string Section = "Entra";

    /// <summary>Sign-in host of Microsoft.</summary>
    public string Instance { get; set; } = "https://login.microsoftonline.com/";

    /// <summary>
    /// Id of the directory (tenant). Only accounts of this one directory can sign in. Today an own
    /// directory of Team Planner; later the one of Dürr, by changing this value and the two below.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>Application (client) id of the app registration.</summary>
    public string? ClientId { get; set; }

    /// <summary>Client secret of the app registration; comes from Key Vault, never from a file.</summary>
    public string? ClientSecret { get; set; }

    public bool Configured => !string.IsNullOrWhiteSpace(TenantId) && !string.IsNullOrWhiteSpace(ClientId);
}

/// <summary>Turns a signed-in email into the claims of the matching OpTasks account.</summary>
public sealed class SignInService(PlannerDbContext db, IAuditLog audit)
{
    public const string Refused = "no_optasks_account";

    /// <summary>The claims for this email, or null when no active OpTasks account has it.</summary>
    public async Task<ClaimsIdentity?> IdentityForAsync(string? email, string authenticationType, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var normalized = EmailAddress.Normalize(email);
        // One installation holds one company; should several tenants hold the address, none signs in.
        var users = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized && u.Status == UserStatus.Active && u.RemovedAt == null)
            .Take(2).ToListAsync(ct);
        if (users.Count != 1) return null;
        var user = users[0];
        var internalCompany = await db.Companies.AsNoTracking().AnyAsync(c => c.Id == user.CompanyId && c.Kind == CompanyKind.Internal, ct);
        var identity = new ClaimsIdentity(
        [
            new Claim(PlannerClaims.UserId, user.Id.ToString()),
            new Claim(PlannerClaims.TenantId, user.TenantId.ToString()),
            new Claim(PlannerClaims.IsMasterAdmin, user.IsMasterAdmin ? "true" : "false"),
            new Claim(PlannerClaims.IsInternal, internalCompany ? "true" : "false"),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim(ClaimTypes.Email, user.Email),
        ], authenticationType, ClaimTypes.Name, ClaimTypes.Role);
        return identity;
    }

    public async Task RecordAsync(ClaimsIdentity identity, string how, CancellationToken ct)
    {
        var actor = new ClaimsPrincipal(identity).ToActor();
        audit.Record(AuditActions.SignedIn, actor.TenantId, actor.UserId, details: new { how });
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Cookie session plus Entra ID (OpenID Connect) sign-in.</summary>
public static class SignInSetup
{
    public const string EntraScheme = OpenIdConnectDefaults.AuthenticationScheme;

    public static void AddSignIn(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        var authSection = config.GetSection(AuthOptions.Section);
        services.Configure<AuthOptions>(authSection);
        var auth = authSection.Get<AuthOptions>() ?? new AuthOptions();
        var entraSection = config.GetSection(EntraOptions.Section);
        services.Configure<EntraOptions>(entraSection);
        var entra = entraSection.Get<EntraOptions>() ?? new EntraOptions();
        if (!entra.Configured && !env.IsDevelopment())
            throw new InvalidOperationException("Entra:TenantId and Entra:ClientId must be configured outside development.");

        services.AddScoped<SignInService>();
        var builder = services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.Cookie.Name = auth.CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = auth.CookieSecure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                // Lax: the browser returns from Microsoft's sign-in page with a cross-site POST.
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.ExpireTimeSpan = auth.SessionIdle;
                o.SlidingExpiration = true;
                o.Events = new CookieAuthenticationEvents
                {
                    // The API answers 401/403; only the web client decides to send the person to sign in.
                    OnRedirectToLogin = c => Status(c, StatusCodes.Status401Unauthorized),
                    OnRedirectToAccessDenied = c => Status(c, StatusCodes.Status403Forbidden),
                    OnValidatePrincipal = RecheckAsync,
                };
            });

        if (entra.Configured)
        {
            builder.AddOpenIdConnect(EntraScheme, o =>
            {
                o.Authority = $"{entra.Instance.TrimEnd('/')}/{entra.TenantId}/v2.0";
                o.ClientId = entra.ClientId;
                o.ClientSecret = entra.ClientSecret;
                o.ResponseType = "code";
                o.UsePkce = true;
                o.MapInboundClaims = false;
                o.SaveTokens = false;
                o.Scope.Clear();
                o.Scope.Add("openid");
                o.Scope.Add("profile");
                o.Scope.Add("email");
                o.CallbackPath = "/signin-oidc";
                o.SignedOutCallbackPath = "/signout-callback-oidc";
                o.TokenValidationParameters.ValidateIssuer = true; // only the one configured directory
                o.Events = new OpenIdConnectEvents
                {
                    OnTokenValidated = async c =>
                    {
                        var principal = c.Principal!;
                        var email = principal.FindFirstValue("email") ?? principal.FindFirstValue("preferred_username");
                        var service = c.HttpContext.RequestServices.GetRequiredService<SignInService>();
                        var identity = await service.IdentityForAsync(email, CookieAuthenticationDefaults.AuthenticationScheme, c.HttpContext.RequestAborted);
                        if (identity is null)
                        {
                            c.HandleResponse();
                            c.Response.Redirect("/signin-refused");
                            return;
                        }

                        await service.RecordAsync(identity, "entra", c.HttpContext.RequestAborted);
                        c.Principal = new ClaimsPrincipal(identity);
                    },
                    OnRemoteFailure = c =>
                    {
                        c.HandleResponse();
                        c.Response.Redirect("/signin-refused?reason=failed");
                        return Task.CompletedTask;
                    },
                };
            });
        }

        services.AddAuthorizationBuilder()
            // Everything requires a signed-in person unless an endpoint says AllowAnonymous.
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .AddAuthenticationSchemes(CookieAuthenticationDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().RequireClaim(PlannerClaims.UserId).Build());
    }

    private static Task Status(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }

    /// <summary>A removed or deactivated OpTasks account ends the session; changed rights are taken over.</summary>
    private static async Task RecheckAsync(CookieValidatePrincipalContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value;
        var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
        var checkedAt = context.Properties.Items.TryGetValue("tp.checked", out var value) && DateTimeOffset.TryParse(value, out var at) ? at : DateTimeOffset.MinValue;
        if (clock.GetUtcNow() - checkedAt < options.RecheckEvery) return;

        var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
        var identity = await context.HttpContext.RequestServices.GetRequiredService<SignInService>()
            .IdentityForAsync(email, CookieAuthenticationDefaults.AuthenticationScheme, context.HttpContext.RequestAborted);
        if (identity is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        context.Properties.Items["tp.checked"] = clock.GetUtcNow().ToString("O");
        context.ReplacePrincipal(new ClaimsPrincipal(identity));
        context.ShouldRenew = true;
    }

    /// <summary>Sign-in, sign-out and "who am I" for the web client.</summary>
    public static void MapSignInEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/auth/signin", (string? returnUrl, IOptions<EntraOptions> entra) =>
        {
            if (!entra.Value.Configured) return Results.Redirect("/signin-refused?reason=not_configured");
            var target = returnUrl is { Length: > 0 } && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//", StringComparison.Ordinal) ? returnUrl : "/";
            return Results.Challenge(new AuthenticationProperties { RedirectUri = target }, [EntraScheme]);
        }).AllowAnonymous().ExcludeFromDescription();

        app.MapPost("/api/auth/signout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).AllowAnonymous().WithTags("Sign-in").WithSummary("Ends the session of Team Planner (the Microsoft sign-in itself stays).");

        app.MapGet("/api/me", (HttpContext http) =>
        {
            var u = http.User;
            var actor = u.ToActor();
            return Results.Ok(new MeView(actor.UserId, u.FindFirstValue(ClaimTypes.Name) ?? "", u.FindFirstValue(ClaimTypes.Email) ?? "", actor.IsMasterAdmin, actor.IsInternal));
        }).WithTags("Sign-in").WithSummary("The signed-in person (their OpTasks account).");

        app.MapGet("/api/auth/options", (IOptions<EntraOptions> entra, IOptions<AuthOptions> auth, IHostEnvironment env) =>
                Results.Ok(new { entra = entra.Value.Configured, devSignIn = auth.Value.DevSignIn && env.IsDevelopment() }))
            .AllowAnonymous().WithTags("Sign-in").WithSummary("Which ways of signing in this installation offers.");

        // Development and tests only: sign in as the OpTasks account with this email, no password.
        app.MapPost("/api/auth/dev-signin", async (DevSignInInput input, HttpContext http, SignInService signIn, IOptions<AuthOptions> auth, IHostEnvironment env, CancellationToken ct) =>
        {
            if (!auth.Value.DevSignIn || !env.IsDevelopment()) return Results.NotFound();
            var identity = await signIn.IdentityForAsync(input.Email, CookieAuthenticationDefaults.AuthenticationScheme, ct);
            if (identity is null) return ApiResults.Error(StatusCodes.Status403Forbidden, SignInService.Refused);
            await signIn.RecordAsync(identity, "development", ct);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Results.NoContent();
        }).AllowAnonymous().ExcludeFromDescription();
    }
}

public sealed record MeView(Guid Id, string DisplayName, string Email, bool IsMasterAdmin, bool IsInternal);

public sealed record DevSignInInput(string Email);
