using System.Diagnostics;

namespace AdaptiveLearningSystem.Infrastructure.Services
{
    public sealed class PythonAiServiceHostedService : IHostedService, IDisposable
    {
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<PythonAiServiceHostedService> _logger;
        private Process? _process;

        public PythonAiServiceHostedService(
            IConfiguration configuration,
            IWebHostEnvironment environment,
            ILogger<PythonAiServiceHostedService> logger)
        {
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (!_configuration.GetValue("AiService:AutoStart", true))
            {
                return;
            }

            var baseUrl = _configuration["AiService:BaseUrl"] ?? "http://127.0.0.1:5000";
            var endpointLabel = GetEndpointLabel(baseUrl);
            if (await IsServiceRunningAsync(baseUrl, cancellationToken))
            {
                _logger.LogInformation("Python AI service is already running at {Endpoint}", endpointLabel);
                return;
            }

            var serviceDirectory = ResolveServiceDirectory();
            var appScript = Path.Combine(serviceDirectory, "app.py");
            if (!File.Exists(appScript))
            {
                var message = $"Python AI service app.py was not found at {appScript}.";
                if (IsRequired())
                {
                    throw new InvalidOperationException(message);
                }

                _logger.LogWarning("{Message}", message);
                return;
            }

            var pythonExecutable = ResolvePythonExecutable(serviceDirectory);
            var processStartInfo = new ProcessStartInfo
            {
                FileName = pythonExecutable,
                WorkingDirectory = serviceDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            processStartInfo.ArgumentList.Add("-u");
            processStartInfo.ArgumentList.Add("app.py");
            processStartInfo.Environment["PYTHONUNBUFFERED"] = "1";
            processStartInfo.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
            processStartInfo.Environment["ADAPTIVE_PARENT_PROCESS_ID"] =
                Environment.ProcessId.ToString();

            if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            {
                processStartInfo.Environment["FLASK_RUN_HOST"] =
                    uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                        ? "127.0.0.1"
                        : uri.Host;
                processStartInfo.Environment["FLASK_RUN_PORT"] = uri.Port.ToString();
            }

            try
            {
                _process = Process.Start(processStartInfo);
                if (_process == null)
                {
                    _logger.LogWarning("Python AI service process could not be started.");
                    return;
                }

                _ = Task.Run(() => LogOutputAsync(_process.StandardOutput, LogLevel.Information), CancellationToken.None);
                _ = Task.Run(() => LogOutputAsync(_process.StandardError, LogLevel.Warning), CancellationToken.None);

                var startupTimeoutSeconds = Math.Clamp(
                    _configuration.GetValue("AiService:StartupTimeoutSeconds", 30),
                    5,
                    120);
                var ready = await WaitUntilReadyAsync(
                    baseUrl,
                    TimeSpan.FromSeconds(startupTimeoutSeconds),
                    cancellationToken);

                if (!ready)
                {
                    var message = _process.HasExited
                        ? $"Python AI service exited during startup with code {_process.ExitCode}. Run scripts\\setup.ps1 to install its dependencies."
                        : $"Python AI service did not become healthy at {endpointLabel} within {startupTimeoutSeconds} seconds.";

                    if (_process is { HasExited: false })
                    {
                        _process.Kill(entireProcessTree: true);
                    }

                    if (IsRequired())
                    {
                        throw new InvalidOperationException(message);
                    }

                    _logger.LogWarning("{Message}", message);
                    return;
                }

                _logger.LogInformation(
                    "Python AI service started with {PythonExecutable} and is healthy at {Endpoint}",
                    pythonExecutable,
                    endpointLabel);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Python AI service could not be started automatically.");
                if (IsRequired())
                {
                    throw;
                }
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            if (_process is { HasExited: false })
            {
                try
                {
                    _process.Kill(entireProcessTree: true);
                    _logger.LogInformation("Python AI service stopped.");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Python AI service process could not be stopped cleanly.");
                }
            }

            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _process?.Dispose();
        }

        private string ResolveServiceDirectory()
        {
            var configuredDirectory = _configuration["AiService:ServiceDirectory"] ?? "python_ai_service";
            return Path.IsPathRooted(configuredDirectory)
                ? configuredDirectory
                : Path.Combine(_environment.ContentRootPath, configuredDirectory);
        }

        private string ResolvePythonExecutable(string serviceDirectory)
        {
            var configuredPython = _configuration["AiService:PythonExecutable"];
            if (!string.IsNullOrWhiteSpace(configuredPython))
            {
                return configuredPython;
            }

            var virtualEnvironmentPython = Path.Combine(serviceDirectory, ".venv", "Scripts", "python.exe");
            return File.Exists(virtualEnvironmentPython) ? virtualEnvironmentPython : "python";
        }

        private static async Task<bool> IsServiceRunningAsync(string baseUrl, CancellationToken cancellationToken)
        {
            try
            {
                using var httpClient = new HttpClient
                {
                    BaseAddress = new Uri(baseUrl),
                    Timeout = TimeSpan.FromSeconds(2)
                };
                using var response = await httpClient.GetAsync("/health", cancellationToken);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        private async Task<bool> WaitUntilReadyAsync(
            string baseUrl,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.Add(timeout);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_process?.HasExited == true)
                {
                    return false;
                }

                if (await IsServiceRunningAsync(baseUrl, cancellationToken))
                {
                    return true;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }

            return false;
        }

        private bool IsRequired()
        {
            return _configuration.GetValue("AiService:Required", true);
        }

        private static string GetEndpointLabel(string baseUrl)
        {
            return Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
                ? $"{uri.Scheme}://{uri.Host}:{uri.Port}"
                : "configured endpoint";
        }

        private async Task LogOutputAsync(StreamReader reader, LogLevel logLevel)
        {
            while (!reader.EndOfStream)
            {
                var line = await reader.ReadLineAsync();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    _logger.Log(logLevel, "Python AI service: {Message}", line);
                }
            }
        }
    }
}
