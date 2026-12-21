using Microsoft.Extensions.Logging;

namespace OrderFlow.IntegrationTests;

public sealed class FileLoggerProvider : ILoggerProvider
{
    private static readonly string Path = "/tmp/opencode/outbox-integration.log";

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);

    public void Dispose() { }

    private sealed class FileLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var line = $"{DateTime.Now:HH:mm:ss.fff} [{logLevel}] {category}: {formatter(state, exception)}";
            if (exception is not null)
                line += Environment.NewLine + exception;

            lock (Path)
                System.IO.File.AppendAllText(Path, line + Environment.NewLine);
        }
    }
}
