using BuildingBlocks.Application.Results;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Extensions;

/// <summary>
/// Converts application results into controller responses. The success response is always chosen by the controller
/// (for example <c>Ok</c>, <c>NoContent</c> or <c>CreatedAtAction</c>); failures always become ProblemDetails.
/// </summary>
/// <example>
/// <code>
/// return result.ToActionResult(this, NoContent);
/// return result.ToActionResult(this, Ok);
/// return result.ToActionResult(this, shipment => CreatedAtAction(nameof(Get), new { id = shipment.Id }, shipment));
/// </code>
/// </example>
public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result, ControllerBase controller, Func<IActionResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result.IsSuccess ? onSuccess() : controller.Problem(result.Error);
    }

    public static IActionResult ToActionResult<TValue>(this Result<TValue> result, ControllerBase controller, Func<TValue, IActionResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result.IsSuccess ? onSuccess(result.Value) : controller.Problem(result.Error);
    }

    /// <summary>
    /// Creates a ProblemDetails response for an application error: status from <see cref="ResultHttpMapper"/>,
    /// <c>detail</c> from <see cref="Error.Message"/> (which must be client-safe) and <c>errorCode</c> from <see cref="Error.Code"/>.
    /// </summary>
    public static ObjectResult Problem(this ControllerBase controller, Error error)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(error);

        var result = controller.Problem(detail: error.Message, statusCode: ResultHttpMapper.GetStatusCode(error.Type));

        if (result.Value is ProblemDetails problemDetails)
        {
            problemDetails.Extensions[ProblemDetailsKeys.ErrorCode] = error.Code;
        }

        return result;
    }
}
