using System.Security.Claims;

namespace TeamPlanner.Api.Common;

/// <summary>
/// The signed-in person: the OpTasks account that the email of the Entra ID sign-in belongs to
/// (docs/decisions/0001-separate-app.md, "Sign-in").
/// </summary>
/// <param name="UserId">Id of the OpTasks account.</param>
/// <param name="IsMasterAdmin">Master admin in OpTasks.</param>
/// <param name="IsInternal">Works for the own company of the installation.</param>
public sealed record Actor(Guid UserId, Guid TenantId, bool IsMasterAdmin, bool IsInternal);

/// <summary>The claims Team Planner adds to the sign-in, and how they become an <see cref="Actor"/>.</summary>
public static class PlannerClaims
{
    public const string UserId = "tp:user";
    public const string TenantId = "tp:tenant";
    public const string IsMasterAdmin = "tp:master";
    public const string IsInternal = "tp:internal";

    public static Actor ToActor(this ClaimsPrincipal principal) => new(
        Guid.Parse(principal.FindFirstValue(UserId)!),
        Guid.Parse(principal.FindFirstValue(TenantId)!),
        principal.HasClaim(IsMasterAdmin, "true"),
        principal.HasClaim(IsInternal, "true"));
}
