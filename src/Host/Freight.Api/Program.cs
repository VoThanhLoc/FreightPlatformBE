using BuildingBlocks.Infrastructure;
using Freight.Api.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Composition root: module and building-block registrations are added here as they are implemented.
builder.Services.AddBuildingBlocksInfrastructure();

builder.Services.AddApiErrorHandling();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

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
app.MapHealthChecks("/health");

app.Run();
