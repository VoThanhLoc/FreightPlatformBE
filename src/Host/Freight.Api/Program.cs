using BuildingBlocks.Infrastructure;
using BuildingBlocks.Infrastructure.Persistence;
using Freight.Api.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Fails fast when the database connection string is not configured.
var databaseConnectionString = builder.Configuration.GetRequiredConnectionString(ConnectionStrings.FreightPlatformDb);

// Composition root: module and building-block registrations are added here as they are implemented.
// Each module registers its own DbContext via AddSqlServerModuleDbContext<TContext>(databaseConnectionString, "<schema>").
builder.Services.AddBuildingBlocksInfrastructure();

builder.Services.AddApiErrorHandling();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddApiHealthChecks(databaseConnectionString);

var app = builder.Build();

// Error handling first, so exceptions from every later middleware produce ProblemDetails.
app.UseApiErrorHandling();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapApiHealthChecks();

app.Run();
