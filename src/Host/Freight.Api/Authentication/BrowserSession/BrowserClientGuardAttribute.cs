using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Authentication.BrowserSession;

/// <summary>Applies <see cref="BrowserClientGuardFilter"/> to an endpoint that accepts the browser refresh cookie.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class BrowserClientGuardAttribute() : TypeFilterAttribute(typeof(BrowserClientGuardFilter));
