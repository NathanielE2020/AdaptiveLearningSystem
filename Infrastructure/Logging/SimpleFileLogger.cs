using Microsoft.Extensions.Logging;

namespace AdaptiveLearningSystem.Infrastructure.Logging
{
    public class SimpleFileLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly string _logDirectory;
        private readonly object _lock;

        public SimpleFileLogger(string categoryName, string logDirectory, object lockObject)
        {
            _categoryName = categoryName;
            _logDirectory = logDirectory;
            _lock = lockObject;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= LogLevel.Information;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            Directory.CreateDirectory(_logDirectory);
            var message = formatter(state, exception);
            var logLine = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} [{logLevel}] {_categoryName}: {message}";

            if (exception != null)
            {
                logLine += $"{Environment.NewLine}{exception}";
            }

            var logFile = Path.Combine(_logDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");
            lock (_lock)
            {
                File.AppendAllText(logFile, logLine + Environment.NewLine);
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
