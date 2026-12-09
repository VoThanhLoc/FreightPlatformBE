using Microsoft.AspNetCore.Authorization;

namespace Freight.Api.Authorization;

/// <summary>Requires the authenticated user to hold <paramref name="permission"/> through one of their global roles.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(string permission) : AuthorizeAttribute(PermissionPolicyProvider.PolicyPrefix + permission)
{
    public string Permission { get; } = permission;
}
