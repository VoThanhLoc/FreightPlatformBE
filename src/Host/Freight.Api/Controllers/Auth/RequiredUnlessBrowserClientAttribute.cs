using System.ComponentModel.DataAnnotations;
using Freight.Api.Authentication.BrowserSession;

namespace Freight.Api.Controllers.Auth;

/// <summary>
/// <see cref="RequiredAttribute"/> for native mode (same rule, same message, so the native 400 response is unchanged);
/// skipped in browser mode, where the value comes from the refresh cookie instead.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class RequiredUnlessBrowserClientAttribute : RequiredAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        ArgumentNullException.ThrowIfNull(validationContext);
        var request = (validationContext.GetService(typeof(IHttpContextAccessor)) as IHttpContextAccessor)?.HttpContext?.Request;
        return request is not null && BrowserClient.IsSelected(request) ? ValidationResult.Success : base.IsValid(value, validationContext);
    }
}
