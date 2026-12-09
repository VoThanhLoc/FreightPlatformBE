# API Error Handling

All FreightPlatform API errors use **ProblemDetails** (RFC 9457, formerly RFC 7807) with content type `application/problem+json`.
Mobile, web and admin clients can rely on one error format.

## Response format

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Unprocessable Entity",
  "status": 422,
  "detail": "The shipment has already been delivered.",
  "instance": "/api/shipments/6f1c…/deliver",
  "traceId": "00-62b4bf411fea32ffa15c5720cae0980b-76996f9db3159569-00",
  "errorCode": "Shipment.AlreadyDelivered"
}
```

| Field | Always present | Meaning |
|---|---|---|
| `type` | yes | URI identifying the error category (standard RFC 9110 reference for the status code). |
| `title` | yes | Short standard description of the status code. |
| `status` | yes | HTTP status code. |
| `detail` | when available | Client-safe explanation. Never contains exception messages of unexpected errors. |
| `instance` | yes | Request path that produced the error. |
| `traceId` | yes | W3C trace id (or request id). Quote it to correlate with server logs. |
| `errorCode` | when available | Stable, machine-readable code (`Error.Code` / `DomainException.Code`). Clients should branch on this, not on `detail`. |
| `errors` | model validation only | Field → messages dictionary for invalid request bodies/parameters. |
| `exceptionType` | Development only, 500 only | Exception type name to speed up local debugging. Never the message or stack trace. |

## Exception → HTTP status

Implemented by `Freight.Api.Middleware.GlobalExceptionHandler` (`IExceptionHandler`).

| Exception | Status | `detail` | `errorCode` | Log level |
|---|---|---|---|---|
| `BuildingBlocks.Domain.DomainException` | 422 Unprocessable Entity | Exception message (client-safe by convention) | `Code` | Warning (no stack trace) |
| `Microsoft.AspNetCore.Http.BadHttpRequestException` (malformed request, body too large, …) | Its `StatusCode` (e.g. 400, 413) | Generic | – | Debug |
| Request aborted by the client | 499 (no body; client is gone) | – | – | Debug (built-in middleware) |
| Any other exception, including `OperationCanceledException` not caused by the client | 500 Internal Server Error | Generic, refers to `traceId` | – | Error, with exception, **exactly once** |

No other custom exception types exist. Do not introduce exception types for expected failures; return a `Result` instead.

## Application `Result` → HTTP status

Implemented once in `Freight.Api.Extensions.ResultHttpMapper`, used by `ResultExtensions.ToActionResult`.

| `ErrorType` | Status |
|---|---|
| `Validation` | 400 Bad Request |
| `Unauthorized` | 401 Unauthorized |
| `Forbidden` | 403 Forbidden |
| `NotFound` | 404 Not Found |
| `Conflict` | 409 Conflict |
| `Failure` | 422 Unprocessable Entity |
| undefined value | 500 Internal Server Error |

On success, the controller chooses the response explicitly:

```csharp
return result.ToActionResult(this, NoContent);                                    // 204
return result.ToActionResult(this, Ok);                                           // 200 + body
return result.ToActionResult(this, s => CreatedAtAction(nameof(Get), new { id = s.Id }, s)); // 201 + Location
```

## Other error sources

| Source | Status | Notes |
|---|---|---|
| Invalid model (`[ApiController]` automatic validation) | 400 | `ValidationProblemDetails` with `errors`. |
| Unknown route / method, and any other empty-body error status | 404, 405, … | Produced by `UseStatusCodePages`, same format. |

## Pipeline

`UseApiErrorHandling()` (exception handler + status code pages) is the **first** middleware in `Program.cs`, so exceptions from every later middleware are handled.
