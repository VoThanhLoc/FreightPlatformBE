using System.Reflection;
using Freight.Api.Authentication.BrowserSession;
using Freight.Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Freight.Api.UnitTests;

/// <summary>Every endpoint that can read, set or delete the browser refresh cookie must carry the CSRF/origin guard.</summary>
public sealed class BrowserSessionEndpointTests
{
    private static IEnumerable<MethodInfo> Actions() =>
        typeof(AuthController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly));

    [Fact]
    public void Every_action_using_the_refresh_cookie_is_guarded_and_post_only()
    {
        var cookieActions = Actions().Where(a => a.GetParameters().Any(p => p.ParameterType == typeof(BrowserRefreshCookie))).ToList();

        Assert.Equal(["Login", "Logout", "LogoutAll", "RefreshToken"], cookieActions.Select(a => a.Name).Order(StringComparer.Ordinal));
        foreach (var action in cookieActions)
        {
            Assert.True(action.IsDefined(typeof(BrowserClientGuardAttribute)), $"{action.Name} must carry [BrowserClientGuard]");
            var verbs = action.GetCustomAttributes<HttpMethodAttribute>().SelectMany(m => m.HttpMethods).Distinct().ToList();
            Assert.Equal(["POST"], verbs);
        }
    }

    [Fact]
    public void The_guard_is_only_applied_where_the_cookie_is_used()
    {
        var guarded = Actions().Where(a => a.IsDefined(typeof(BrowserClientGuardAttribute)));

        Assert.All(guarded, a => Assert.Contains(a.GetParameters(), p => p.ParameterType == typeof(BrowserRefreshCookie)));
    }
}
