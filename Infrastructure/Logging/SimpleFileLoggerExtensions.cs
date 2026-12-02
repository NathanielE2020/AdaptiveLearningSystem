using Microsoft.Extensions.Logging;

namespace AdaptiveLearningSystem.Infrastructure.Logging
{
    public static class SimpleFileLoggerExtensions
    {
        public static ILoggingBuilder AddSimpleFile(this ILoggingBuilder builder, string logDirectory)
        {
            builder.AddProvider(new SimpleFileLoggerProvider(logDirectory));
            return builder;
        }
    }
}
