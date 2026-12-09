using BuildingBlocks.Application.Abstractions;

namespace Freight.Api.Authentication;

/// <summary><see cref="ICurrentUser"/> from the validated access token of the current HTTP request (never from client input).</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId => IsAuthenticated ? httpContextAccessor.HttpContext!.User.GetUserId() : null;

    public bool IsAuthenticated => httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;
}
