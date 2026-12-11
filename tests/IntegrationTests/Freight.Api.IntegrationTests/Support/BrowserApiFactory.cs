using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.IntegrationTests.Support;

/// <summary>
/// A <see cref="FreightApiFactory"/> with browser-session settings. By default it allows the single origin
/// <see cref="AppOrigin"/>; <paramref name="settings"/> replaces that default entirely. Test requests may carry
/// <see cref="RemoteIpHeader"/> to play the TCP peer address (the in-memory server has none), so forwarded-header trust
/// can be tested as it behaves behind Kestrel.
/// </summary>
public class BrowserApiFactory(string environment, string databaseConnectionString, IReadOnlyDictionary<string, string?>? settings = null)
    : FreightApiFactory(environment, databaseConnectionString)
{
    public const string AppOrigin = "https://app.freight.test";

    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        foreach (var (key, value) in settings ?? new Dictionary<string, string?> { ["BrowserSession:AllowedOrigins:0"] = AppOrigin })
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>());
    }

    private sealed class TestRemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(RemoteIpHeader, out var value) && IPAddress.TryParse(value, out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                    context.Request.Headers.Remove(RemoteIpHeader);
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

public sealed class ProductionBrowserApiFactory() : BrowserApiFactory("Production", UnreachableDatabase);
