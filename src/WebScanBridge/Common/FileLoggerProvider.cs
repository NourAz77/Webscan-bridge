using Microsoft.Extensions.Logging;

namespace WebScanBridge.Common;

internal sealed class FileLoggerProvider : ILoggerProvider
{
    private static readonly TimeSpan KeepLogsFor = TimeSpan.FromDays(14);

    private readonly string _folder;
    private readonly object _sync = new();

    public FileLoggerProvider(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        DeleteOldLogs();
    }

    public ILogger CreateLogger(string categoryName)
    {
        var dot = categoryName.LastIndexOf('.');
        return new FileLogger(this, dot < 0 ? categoryName : categoryName[(dot + 1)..]);
    }

    public void Dispose()
    {
    }

    private void Write(string line)
    {
        var path = Path.Combine(_folder, $"bridge-{DateTime.Now:yyyyMMdd}.log");
        lock (_sync)
        {
            try
            {
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (IOException)
            {
            }
        }
    }

    private void DeleteOldLogs()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, "bridge-*.log"))
        {
            try
            {
                if (DateTime.Now - File.GetLastWriteTime(file) > KeepLogsFor)
                    File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var line = $"{DateTime.Now:HH:mm:ss.fff} {Label(logLevel),-5} {category}: {formatter(state, exception)}";
            if (exception is not null)
                line += Environment.NewLine + exception;

            owner.Write(line);
        }

        private static string Label(LogLevel level) => level switch
        {
            LogLevel.Trace => "TRACE",
            LogLevel.Debug => "DEBUG",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            LogLevel.Critical => "FATAL",
            _ => "INFO",
        };
    }
}
