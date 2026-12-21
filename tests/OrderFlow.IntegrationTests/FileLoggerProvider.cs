using Microsoft.Extensions.Logging;

namespace OrderFlow.IntegrationTests;


public sealed class FileLoggerProvider : ILoggerProvider
{
    private static readonly object Lock = new();

    private static readonly string LogPath = GetLogPath();

    public FileLoggerProvider()
    {
        var directory = System.IO.Path.GetDirectoryName(LogPath)!;
        Directory.CreateDirectory(directory);
    }

    public ILogger CreateLogger(string categoryName)
        => new FileLogger(categoryName);

    public void Dispose() { }

    private static string GetLogPath()
    {
        var directory =
            Environment.GetEnvironmentVariable("TEST_DATA_PATH")
            ?? System.IO.Path.Combine(
                AppContext.BaseDirectory,
                "data",
                "test-results"
            );

        return System.IO.Path.Combine(
            directory,
            "outbox-integration.log"
        );
    }

    private sealed class FileLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var line =
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} " +
                $"[{logLevel}] {category}: {formatter(state, exception)}";

            if (exception is not null)
                line += Environment.NewLine + exception;

            lock (Lock)
            {
                File.AppendAllText(
                    LogPath,
                    line + Environment.NewLine
                );
            }
        }
    }
}

