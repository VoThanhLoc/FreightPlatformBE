using System.Collections.Concurrent;
using System.Security.Cryptography;
using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Freight.Api.IntegrationTests.Support;

/// <summary>
/// Hosts the real Freight.Api pipeline in memory, adds the test-only controllers from this assembly and captures logs.
/// The database connection string is always set explicitly, so tests never depend on a developer's local configuration.
/// </summary>
public class FreightApiFactory(string environment, string databaseConnectionString) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Points at TCP port 1 on loopback, which refuses connections immediately: a deterministic "database down".
    /// </summary>
    public const string UnreachableDatabase =
        "Server=tcp:127.0.0.1,1;Database=FreightPlatformDb;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=2;Connect Retry Count=0";

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Random HMAC key used by this factory; tests use it to forge expired or tampered tokens.</summary>
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    /// <summary>Auth rate limit; high by default so functional tests are not throttled.</summary>
    protected virtual int RateLimitPermits => 10_000;

    /// <summary>Lookup rate limit (per user); high by default so functional tests are not throttled.</summary>
    protected virtual int LookupRateLimitPermits => 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting($"ConnectionStrings:{ConnectionStrings.FreightPlatformDb}", databaseConnectionString);

        // A fresh random signing key per factory: tests never rely on a configured or committed secret.
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Identity:PasswordHashing:WorkFactor", "10");
        builder.UseSetting("RateLimiting:Auth:PermitLimit", RateLimitPermits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Lookup:PermitLimit", LookupRateLimitPermits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureServices(services =>
            services.AddControllers().AddApplicationPart(typeof(FreightApiFactory).Assembly));
    }
}

public sealed class ProductionApiFactory() : FreightApiFactory("Production", UnreachableDatabase);

public sealed class DevelopmentApiFactory() : FreightApiFactory("Development", UnreachableDatabase);

public sealed record LogEntry(string Category, LogLevel Level, string Message, Exception? Exception);

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyCollection<LogEntry> Entries => _entries;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), exception));
    }
}
