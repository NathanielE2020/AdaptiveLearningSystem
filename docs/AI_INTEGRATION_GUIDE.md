# ASP.NET Core and Python AI Integration

The ASP.NET Core MVC application communicates with the Python Flask service through a typed `HttpClient` implementation named `AiService`.

## Request flow

1. An MVC controller or application service calls `IAiService`.
2. `AiService` serializes the request DTO as JSON, or as multipart form data for PDF extraction.
3. The configured `HttpClient` sends the request to the Flask service.
4. The Flask service returns JSON.
5. `AiService` validates the HTTP status and the JSON `success` value, then deserializes the response into a typed C# model.
6. Failures are logged and raised as `AiServiceException`; caller cancellation remains a normal `OperationCanceledException`.

## Files

- `Services/IAiService.cs` defines the application-facing contract.
- `Services/AiService.cs` implements HTTP calls, retries, timeouts, logging, and error handling.
- `Services/AiServiceException.cs` represents errors returned by or encountered while calling Flask.
- `Services/Dtos/AiRequestModels.cs` contains JSON request models.
- `Services/Dtos/AiQuizResponse.cs` and `Services/Dtos/PdfExtractionResponse.cs` contain existing response models.
- `Services/Dtos/VideoGenerationResponse.cs` contains lesson-script, video, and error response models.
- `Program.cs` registers the typed client through dependency injection.
- `appsettings.json` contains endpoints and resilience settings.

## Flask endpoint mapping

| C# method | HTTP request | Flask endpoint | Response model |
|---|---|---|---|
| `ExtractTextAsync` | Multipart PDF upload | `/extract-pdf` | `PdfExtractionResponse` |
| `SummarizeTextAsync` | JSON POST | `/summarize` | `TextSummaryResponse` |
| `GenerateQuizAsync` | JSON POST | `/generate-quiz` | `AiQuizResponse` |
| `GenerateScriptAsync` | JSON POST | `/generate-script` | `LessonScriptResponse` |
| `GenerateVideoAsync` | JSON POST | `/generate-video` | `VideoGenerationResponse` |

## Configuration

The `AiService` section in `appsettings.json` supports:

```json
{
  "AiService": {
    "BaseUrl": "http://localhost:5000",
    "ExtractPdfEndpoint": "/extract-pdf",
    "SummarizeEndpoint": "/summarize",
    "GenerateQuizEndpoint": "/generate-quiz",
    "GenerateScriptEndpoint": "/generate-script",
    "GenerateVideoEndpoint": "/generate-video",
    "TimeoutSeconds": 60,
    "VideoTimeoutSeconds": 300,
    "MaxRetries": 2,
    "RetryDelayMilliseconds": 500
  }
}
```

Environment-specific values can be supplied through `appsettings.Development.json`, user secrets, or environment variables such as `AiService__BaseUrl`.

## Retry behavior

Extraction, summarization, quiz generation, and script generation retry transient failures up to `MaxRetries`. A new HTTP request and new multipart content are created for every attempt.

Retries apply to connection failures and these HTTP status codes:

- `408 Request Timeout`
- `429 Too Many Requests`
- `500 Internal Server Error`
- `502 Bad Gateway`
- `503 Service Unavailable`
- `504 Gateway Timeout`

The delay uses exponential backoff from `RetryDelayMilliseconds`. A server-provided `Retry-After` delay is honored when present. Caller-requested cancellation is never retried.

`GenerateVideoAsync` is not automatically retried. Video generation creates an MP4 and is not guaranteed to be idempotent, so retrying it could create duplicate output files. A future job-ID/idempotency-key design can safely enable video retries.

## Timeouts

The shared `HttpClient` has no global timeout. Each operation uses a linked cancellation token:

- Normal AI operations: `TimeoutSeconds` (default 60 seconds)
- Video generation: `VideoTimeoutSeconds` (default 300 seconds)

The caller can cancel sooner by passing its own `CancellationToken`.

## Logging and correlation

Every logical AI call receives an `X-Correlation-ID`. The same ID is sent on every retry. Structured logs include:

- Operation name
- Correlation ID
- Attempt number
- HTTP status
- Retry delay
- Elapsed time
- Final error details

The response body is retained on `AiServiceException` for diagnostics. User-facing controllers should display a safe message rather than raw internal details.

## Error handling

`AiService` handles:

- Non-success HTTP responses
- Flask responses containing `"success": false`
- Empty response bodies
- Invalid JSON
- Connection failures
- Per-attempt timeouts
- Caller cancellation

The error includes the operation name, endpoint, correlation ID, optional HTTP status code, and optional response body.

## Dependency injection example

Controllers and application services depend on the interface:

```csharp
public sealed class LearningController : Controller
{
    private readonly IAiService _aiService;

    public LearningController(IAiService aiService)
    {
        _aiService = aiService;
    }
}
```

The typed client is registered once in `Program.cs`; consumers should not create `HttpClient` manually.

## Database note

This integration does not create migrations, call `Database.Migrate()`, or create the SQL Server database. It connects to the existing local database configured by the project.
