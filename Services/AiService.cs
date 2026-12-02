using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AdaptiveLearningSystem.Services.Dtos;

namespace AdaptiveLearningSystem.Services
{
    public class AiService : IAiService
    {
        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AiService> _logger;

        public AiService(HttpClient httpClient, IConfiguration configuration, ILogger<AiService> logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;
        }

        public Task<PdfExtractionResponse> ExtractTextAsync(
            byte[] pdfBytes,
            string fileName,
            CancellationToken cancellationToken = default)
        {
            var endpoint = GetEndpoint("ExtractTextEndpoint", "/extract-pdf");
            return SendAsync<PdfExtractionResponse>(
                () =>
                {
                    var form = new MultipartFormDataContent();
                    var fileContent = new ByteArrayContent(pdfBytes);
                    fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/pdf");
                    form.Add(fileContent, "file", fileName);
                    return new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = form };
                },
                "PDF text extraction",
                GetStandardTimeoutSeconds(),
                GetMaxRetries(),
                cancellationToken);
        }

        public Task<QuizGenerationResponse> GenerateQuizAsync(
            string title,
            string extractedText,
            string difficulty,
            CancellationToken cancellationToken = default)
        {
            var request = new QuizGenerationRequest
            {
                Title = title,
                Text = extractedText,
                Difficulty = difficulty
            };
            return PostJsonAsync<QuizGenerationResponse>(
                GetEndpoint("GenerateQuizEndpoint", "/generate-quiz"),
                request,
                "Quiz generation",
                GetConfiguredInt("QuizTimeoutSeconds", 150, 30, 300),
                maxRetries: 0,
                cancellationToken);
        }

        public Task<TextSummaryResponse> SummarizeTextAsync(
            string text,
            int sentenceCount = 3,
            CancellationToken cancellationToken = default)
        {
            var request = new TextSummaryRequest { Text = text, SentenceCount = sentenceCount };
            return PostJsonAsync<TextSummaryResponse>(
                GetEndpoint("SummarizeTextEndpoint", "/summarize"),
                request,
                "Text summarization",
                GetStandardTimeoutSeconds(),
                GetMaxRetries(),
                cancellationToken);
        }

        public Task<LessonScriptResponse> GenerateScriptAsync(
            LessonScriptRequest request,
            CancellationToken cancellationToken = default)
        {
            return PostJsonAsync<LessonScriptResponse>(
                GetEndpoint("GenerateScriptEndpoint", "/generate-script"),
                request,
                "Lesson script generation",
                GetStandardTimeoutSeconds(),
                GetMaxRetries(),
                cancellationToken);
        }

        public Task<VideoGenerationResponse> GenerateVideoAsync(
            VideoGenerationRequest request,
            CancellationToken cancellationToken = default)
        {
            return PostJsonAsync<VideoGenerationResponse>(
                GetEndpoint("GenerateVideoEndpoint", "/generate-video"),
                request,
                "Video generation",
                GetConfiguredInt("VideoTimeoutSeconds", 1800, 30, 3600),
                maxRetries: 0,
                cancellationToken);
        }

        public async Task DeleteVideoAsync(
            string fileName,
            CancellationToken cancellationToken = default)
        {
            await SendAsync<VideoDeleteResponse>(
                () => new HttpRequestMessage(
                    HttpMethod.Delete,
                    $"/videos/{Uri.EscapeDataString(fileName)}"),
                "Video media deletion",
                GetStandardTimeoutSeconds(),
                maxRetries: 0,
                cancellationToken);
        }

        private Task<TResponse> PostJsonAsync<TResponse>(
            string endpoint,
            object payload,
            string operationName,
            int timeoutSeconds,
            int maxRetries,
            CancellationToken cancellationToken)
        {
            var json = JsonSerializer.Serialize(payload, SerializerOptions);
            return SendAsync<TResponse>(
                () => new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                },
                operationName,
                timeoutSeconds,
                maxRetries,
                cancellationToken);
        }

        private async Task<TResponse> SendAsync<TResponse>(
            Func<HttpRequestMessage> createRequest,
            string operationName,
            int timeoutSeconds,
            int maxRetries,
            CancellationToken cancellationToken)
        {
            var correlationId = Guid.NewGuid().ToString("N");
            var startedAt = Stopwatch.GetTimestamp();

            for (var attempt = 1; attempt <= maxRetries + 1; attempt++)
            {
                try
                {
                    using var request = createRequest();
                    request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
                    using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutSource.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

                    _logger.LogInformation(
                        "Calling Python AI service. Operation={OperationName}, Attempt={Attempt}, CorrelationId={CorrelationId}",
                        operationName,
                        attempt,
                        correlationId);

                    using var response = await _httpClient.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeoutSource.Token);
                    var responseBody = await response.Content.ReadAsStringAsync(timeoutSource.Token);

                    if (IsTransient(response.StatusCode) && attempt <= maxRetries)
                    {
                        var delay = GetRetryDelay(attempt, response);
                        _logger.LogWarning(
                            "Transient Python AI response. Operation={OperationName}, StatusCode={StatusCode}, Attempt={Attempt}, RetryDelayMs={RetryDelayMs}, CorrelationId={CorrelationId}",
                            operationName,
                            (int)response.StatusCode,
                            attempt,
                            delay.TotalMilliseconds,
                            correlationId);
                        await Task.Delay(delay, cancellationToken);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogWarning(
                            "Python AI service returned an error. Operation={OperationName}, StatusCode={StatusCode}, CorrelationId={CorrelationId}",
                            operationName,
                            (int)response.StatusCode,
                            correlationId);
                        throw new AiServiceException(
                            $"{operationName} failed with HTTP {(int)response.StatusCode}.",
                            response.StatusCode);
                    }

                    var result = JsonSerializer.Deserialize<TResponse>(responseBody, SerializerOptions);
                    if (result == null)
                    {
                        throw new AiServiceException($"{operationName} failed: the AI service returned an empty response.");
                    }
                    if (IsExplicitFailure(responseBody))
                    {
                        throw new AiServiceException(
                            $"{operationName} failed because the AI service rejected the request.",
                            response.StatusCode);
                    }

                    _logger.LogInformation(
                        "Python AI call completed. Operation={OperationName}, StatusCode={StatusCode}, Attempts={Attempts}, ElapsedMs={ElapsedMs:F0}, CorrelationId={CorrelationId}",
                        operationName,
                        (int)response.StatusCode,
                        attempt,
                        Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
                        correlationId);
                    return result;
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    if (attempt <= maxRetries)
                    {
                        await DelayBeforeRetryAsync(operationName, attempt, correlationId, "timeout", cancellationToken);
                        continue;
                    }

                    _logger.LogWarning(ex, "Python AI call timed out. Operation={OperationName}, CorrelationId={CorrelationId}", operationName, correlationId);
                    throw new AiServiceException($"{operationName} timed out while calling the Python AI service.", innerException: ex);
                }
                catch (HttpRequestException ex)
                {
                    if (attempt <= maxRetries)
                    {
                        await DelayBeforeRetryAsync(operationName, attempt, correlationId, "connection failure", cancellationToken);
                        continue;
                    }

                    _logger.LogWarning(ex, "Python AI service could not be reached. Operation={OperationName}, CorrelationId={CorrelationId}", operationName, correlationId);
                    throw new AiServiceException(
                        $"{operationName} could not reach the Python AI service. Make sure Flask is running on the configured URL.",
                        innerException: ex);
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "Python AI service returned invalid JSON. Operation={OperationName}, CorrelationId={CorrelationId}", operationName, correlationId);
                    throw new AiServiceException($"{operationName} failed because the AI service returned invalid JSON.", innerException: ex);
                }
            }

            throw new AiServiceException($"{operationName} failed after all retry attempts.");
        }

        private async Task DelayBeforeRetryAsync(
            string operationName,
            int attempt,
            string correlationId,
            string reason,
            CancellationToken cancellationToken)
        {
            var delay = GetRetryDelay(attempt);
            _logger.LogWarning(
                "Retrying Python AI call after {Reason}. Operation={OperationName}, Attempt={Attempt}, RetryDelayMs={RetryDelayMs}, CorrelationId={CorrelationId}",
                reason,
                operationName,
                attempt,
                delay.TotalMilliseconds,
                correlationId);
            await Task.Delay(delay, cancellationToken);
        }

        private TimeSpan GetRetryDelay(int attempt, HttpResponseMessage? response = null)
        {
            if (response?.Headers.RetryAfter?.Delta is { } serverDelay && serverDelay > TimeSpan.Zero)
            {
                return serverDelay > TimeSpan.FromSeconds(10) ? TimeSpan.FromSeconds(10) : serverDelay;
            }

            var baseMilliseconds = GetConfiguredInt("RetryDelayMilliseconds", 500, 100, 5000);
            return TimeSpan.FromMilliseconds(Math.Min(baseMilliseconds * Math.Pow(2, attempt - 1), 10_000));
        }

        private static bool IsTransient(HttpStatusCode statusCode)
        {
            return statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or
                   HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or
                   HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
        }

        private static bool IsExplicitFailure(string responseBody)
        {
            try
            {
                using var document = JsonDocument.Parse(responseBody);
                return document.RootElement.TryGetProperty("success", out var success) &&
                       success.ValueKind == JsonValueKind.False;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private string GetEndpoint(string key, string defaultValue)
        {
            return _configuration[$"AiService:{key}"] ?? defaultValue;
        }

        private int GetStandardTimeoutSeconds()
        {
            return GetConfiguredInt("TimeoutSeconds", 60, 5, 600);
        }

        private int GetMaxRetries()
        {
            return GetConfiguredInt("MaxRetries", 2, 0, 5);
        }

        private int GetConfiguredInt(string key, int defaultValue, int minimum, int maximum)
        {
            var value = _configuration.GetValue($"AiService:{key}", defaultValue);
            return Math.Clamp(value, minimum, maximum);
        }
    }
}
