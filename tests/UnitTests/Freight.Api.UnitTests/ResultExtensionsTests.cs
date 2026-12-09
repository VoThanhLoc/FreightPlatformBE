using BuildingBlocks.Application.Results;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.UnitTests;

public sealed class ResultExtensionsTests
{
    private sealed record Dto(int Id);

    private sealed class TestController : ControllerBase;

    private static TestController CreateController()
    {
        var services = new ServiceCollection().AddLogging().AddApiErrorHandling();
        services.AddControllers();

        return new TestController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() },
            },
        };
    }

    [Fact]
    public void Successful_result_uses_the_success_response_chosen_by_the_controller()
    {
        var controller = CreateController();

        var response = Result.Success().ToActionResult(controller, controller.NoContent);

        Assert.IsType<NoContentResult>(response);
    }

    [Fact]
    public void Successful_typed_result_passes_the_value_to_the_success_response()
    {
        var controller = CreateController();

        var ok = Result.Success(new Dto(7)).ToActionResult(controller, controller.Ok);
        var created = Result.Success(new Dto(7)).ToActionResult(controller, dto => controller.Created($"/dtos/{dto.Id}", dto));

        Assert.Equal(new Dto(7), Assert.IsType<OkObjectResult>(ok).Value);
        var createdResult = Assert.IsType<CreatedResult>(created);
        Assert.Equal(201, createdResult.StatusCode);
        Assert.Equal("/dtos/7", createdResult.Location);
    }

    [Fact]
    public void Success_callback_is_not_invoked_for_a_failed_result()
    {
        var controller = CreateController();
        var invoked = false;

        Result.Failure<Dto>(Error.Conflict("C", "M")).ToActionResult(controller, dto =>
        {
            invoked = true;
            return controller.Ok(dto);
        });

        Assert.False(invoked);
    }

    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Failure, 422)]
    public void Failed_result_becomes_problem_details_with_error_code_and_message(ErrorType errorType, int expectedStatus)
    {
        var controller = CreateController();
        var error = new Error("Shipment.Code", "Safe message.", errorType);

        var response = Result.Failure(error).ToActionResult(controller, controller.NoContent);

        var objectResult = Assert.IsType<ObjectResult>(response);
        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(expectedStatus, objectResult.StatusCode);
        Assert.Equal(expectedStatus, problem.Status);
        Assert.Equal("Safe message.", problem.Detail);
        Assert.Equal("Shipment.Code", problem.Extensions[ProblemDetailsKeys.ErrorCode]);
        Assert.False(string.IsNullOrEmpty(problem.Title));
        Assert.False(string.IsNullOrEmpty(problem.Type));
        Assert.True(problem.Extensions.ContainsKey(ProblemDetailsKeys.TraceId));
    }

    [Fact]
    public void Failed_typed_result_becomes_problem_details()
    {
        var controller = CreateController();

        var response = Result.Failure<Dto>(Error.NotFound("Dto.NotFound", "Not found.")).ToActionResult(controller, controller.Ok);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(response).Value);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Dto.NotFound", problem.Extensions[ProblemDetailsKeys.ErrorCode]);
    }

    [Fact]
    public void Undefined_error_type_becomes_500()
    {
        var controller = CreateController();

        var response = controller.Problem(new Error("X.Unknown", "Message.", (ErrorType)999));

        Assert.Equal(500, response.StatusCode);
    }
}
