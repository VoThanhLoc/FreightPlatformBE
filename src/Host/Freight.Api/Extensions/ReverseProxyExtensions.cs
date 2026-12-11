using System.Net;
using Freight.Api.Configuration;
using Microsoft.AspNetCore.HttpOverrides;

namespace Freight.Api.Extensions;

public static class ReverseProxyExtensions
{
    /// <summary>
    /// Configures forwarded headers for the TLS-terminating proxy from <see cref="ReverseProxyOptions"/>: only
    /// <c>X-Forwarded-For</c> (client IP, used by rate limiting) and <c>X-Forwarded-Proto</c> (HTTPS detection) are read,
    /// one hop, and only from the configured proxies or networks; ASP.NET Core's default loopback trust is removed.
    /// <c>X-Forwarded-Host</c> is never trusted. Invalid addresses fail startup.
    /// </summary>
    public static IServiceCollection AddApiReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var proxy = configuration.GetSection(ReverseProxyOptions.SectionName).Get<ReverseProxyOptions>() ?? new ReverseProxyOptions();
        services.AddSingleton(proxy);
        var proxies = proxy.KnownProxies.Select(address => IPAddress.TryParse(address, out var ip)
            ? ip
            : throw new InvalidOperationException($"ReverseProxy:KnownProxies contains an invalid IP address '{address}'.")).ToList();
        var networks = proxy.KnownNetworks.Select(network => System.Net.IPNetwork.TryParse(network, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"ReverseProxy:KnownNetworks contains an invalid CIDR network '{network}'.")).ToList();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            proxies.ForEach(options.KnownProxies.Add);
            networks.ForEach(options.KnownIPNetworks.Add);
        });

        return services;
    }

    /// <summary>
    /// Applies forwarded headers when a proxy is configured; must run before anything that reads the scheme or client IP
    /// (HTTPS redirection, authentication, rate limiting). Without configuration forwarded headers are ignored.
    /// </summary>
    public static WebApplication UseApiForwardedHeaders(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Services.GetRequiredService<ReverseProxyOptions>().IsConfigured)
        {
            app.UseForwardedHeaders();
        }

        return app;
    }
}
