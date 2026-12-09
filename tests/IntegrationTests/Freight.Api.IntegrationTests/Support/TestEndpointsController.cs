using System.ComponentModel.DataAnnotations;
using BuildingBlocks.Application.Results;
using BuildingBlocks.Domain;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.IntegrationTests.Support;

/// <summary>Test-only endpoints exercising the API's error handling. Registered only by <see cref="FreightApiFactory"/>.</summary>
[ApiController]
[AllowAnonymous]
[Route("_test")]
public sealed class TestEndpointsController : ControllerBase
{
    /// <summary>Simulates sensitive data that an exception message might carry; it must never reach a response.</summary>
    public const string SensitiveText = "Server=prod-sql;User Id=sa;Password=Sup3rS3cret!";

    public sealed record ItemDto(Guid Id, string Name);

    public sealed record CreateItemRequest([Required] string? Name);

    [HttpGet("domain-exception")]
    public IActionResult ThrowDomainException() =>
        throw new DomainException("Shipment.AlreadyDelivered", "The shipment has already been delivered.");

    [HttpGet("unexpected/{marker}")]
    public IActionResult ThrowUnexpected(string marker) =>
        throw new InvalidOperationException($"Connection failed: {SensitiveText} [{marker}]");

    [HttpGet("operation-canceled")]
    public IActionResult ThrowOperationCanceled() => throw new OperationCanceledException("Internal timeout.");

    [HttpGet("result/no-content")]
    public IActionResult SuccessNoContent() => Result.Success().ToActionResult(this, NoContent);

    [HttpGet("result/items/{id:guid}")]
    public IActionResult GetItem(Guid id) => Result.Success(new ItemDto(id, "Pallet")).ToActionResult(this, Ok);

    [HttpPost("result/items")]
    public IActionResult CreateItem(CreateItemRequest request) =>
        Result.Success(new ItemDto(Guid.NewGuid(), request.Name!))
            .ToActionResult(this, item => CreatedAtAction(nameof(GetItem), new { id = item.Id }, item));

    [HttpGet("result/failure/{errorType}")]
    public IActionResult Failure(int errorType) =>
        Result.Failure(new Error("Test.Failure", "A safe, client-facing message.", (ErrorType)errorType)).ToActionResult(this, NoContent);

    [HttpGet("result/typed-failure")]
    public IActionResult TypedFailure() =>
        Result.Failure<ItemDto>(Error.NotFound("Item.NotFound", "The item was not found.")).ToActionResult(this, Ok);
}
