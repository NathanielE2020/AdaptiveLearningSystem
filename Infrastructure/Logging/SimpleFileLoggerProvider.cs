using Microsoft.Extensions.Logging;

namespace AdaptiveLearningSystem.Infrastructure.Logging
{
    public class SimpleFileLoggerProvider : ILoggerProvider
    {
        private readonly string _logDirectory;
        private readonly object _lock = new();

        public SimpleFileLoggerProvider(string logDirectory)
        {
            _logDirectory = logDirectory;
        }

        public ILogger CreateLogger(string categoryName)
        {
            return new SimpleFileLogger(categoryName, _logDirectory, _lock);
        }

        public void Dispose()
        {
        }
    }
}
