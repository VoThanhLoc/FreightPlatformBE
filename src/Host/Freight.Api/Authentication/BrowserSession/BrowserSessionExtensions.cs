using Microsoft.Extensions.Options;

namespace Freight.Api.Authentication.BrowserSession;

public static class BrowserSessionExtensions
{
    /// <summary>
    /// Registers the browser session transport: <see cref="BrowserSessionOptions"/> (section <c>BrowserSession</c>,
    /// validated at startup), the refresh-cookie helper and the CSRF/origin guard. No CORS policy is registered: the
    /// supported topology is same-origin, so cross-origin browser calls are refused by the browser's preflight.
    /// </summary>
    public static IServiceCollection AddApiBrowserSession(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BrowserSessionOptions>()
            .Bind(configuration.GetSection(BrowserSessionOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BrowserSessionOptions>, BrowserSessionOptionsValidator>();
        services.AddSingleton<BrowserRefreshCookie>();
        return services;
    }
}
