namespace Freight.Api.Configuration;

/// <summary>
/// The TLS-terminating reverse proxy in front of the API (configuration section <c>ReverseProxy</c>). Forwarded headers
/// are honoured only from these addresses; with both lists empty they are ignored entirely (the default).
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>IP addresses of the proxy, for example <c>10.0.0.5</c>.</summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>Networks the proxy connects from, in CIDR notation, for example <c>10.0.0.0/24</c>.</summary>
    public string[] KnownNetworks { get; set; } = [];

    public bool IsConfigured => KnownProxies.Length > 0 || KnownNetworks.Length > 0;
}
