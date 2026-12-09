using System.Security.Claims;
using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Identity.Application.Users;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Freight.Api.Authentication;

public static class AuthenticationExtensions
{
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>
    /// JWT bearer authentication. Validates signature (HS256 only), issuer, audience and lifetime, then checks that the
    /// token's session is still active and the account not suspended, so logout, logout-all, password change and token
    /// reuse revocation take effect immediately rather than when the access token expires.
    /// The same query returns the user's current roles, which replace the token's role claims.
    /// </summary>
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.IncludeErrorDetails = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.CreateSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = ClockSkew,
                    NameClaimType = AccessTokenClaims.Subject,
                    RoleClaimType = AccessTokenClaims.Role,
                };
                bearer.Events = new JwtBearerEvents { OnTokenValidated = ValidateSessionAsync };
            });

        return services;
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        var userId = principal.GetUserId();
        var sessionId = principal.GetSessionId();
        if (userId is null || sessionId is null)
        {
            context.Fail("The access token has no user or session.");
            return;
        }

        var permissions = context.HttpContext.RequestServices.GetRequiredService<UserPermissionService>();
        var currentRoles = await permissions.GetActiveSessionRolesAsync(sessionId.Value, userId.Value, context.HttpContext.RequestAborted);
        if (currentRoles is null)
        {
            context.Fail("The session is no longer active.");
            return;
        }

        // Role claims in the token may be stale (a role removed after issuance). Replace them with the current roles,
        // loaded by the same query, so [Authorize(Roles = ...)] reflects revocation immediately.
        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var staleRole in identity.FindAll(AccessTokenClaims.Role).ToList())
        {
            identity.RemoveClaim(staleRole);
        }

        foreach (var role in currentRoles)
        {
            identity.AddClaim(new Claim(AccessTokenClaims.Role, role));
        }
    }
}
