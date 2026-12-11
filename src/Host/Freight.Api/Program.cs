using BuildingBlocks.Infrastructure;
using BuildingBlocks.Infrastructure.Persistence;
using Drivers.Infrastructure;
using Freight.Api.Authentication;
using Freight.Api.Authentication.BrowserSession;
using Freight.Api.Authorization;
using Freight.Api.Extensions;
using Identity.Infrastructure;
using Organizations.Infrastructure;
using Vehicles.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Fails fast when the database connection string is not configured.
var databaseConnectionString = builder.Configuration.GetRequiredConnectionString(ConnectionStrings.FreightPlatformDb);

// Composition root: building blocks, then modules (each registers its own DbContext, schema and services).
builder.Services.AddBuildingBlocksInfrastructure();
builder.Services.AddIdentityModule(builder.Configuration, databaseConnectionString);
builder.Services.AddOrganizationsModule(builder.Configuration, databaseConnectionString);
builder.Services.AddVehiclesModule(databaseConnectionString);
builder.Services.AddDriversModule(databaseConnectionString);

builder.Services.AddApiErrorHandling();
builder.Services.AddApiAuthentication();
builder.Services.AddApiBrowserSession(builder.Configuration);
builder.Services.AddApiReverseProxy(builder.Configuration);
builder.Services.AddApiAuthorization();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddApiHealthChecks(databaseConnectionString);

var app = builder.Build();

// Forwarded headers first (only from configured proxies): everything after sees the real scheme and client IP.
app.UseApiForwardedHeaders();

// Error handling next, so exceptions from every later middleware produce ProblemDetails.
app.UseApiErrorHandling();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapSecuredControllers();
app.MapApiHealthChecks();

app.Run();
