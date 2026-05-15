using Microsoft.Extensions.Options;

namespace CleanUpService.Logging;

public static class FileLoggerExtensions
{
    public static ILoggingBuilder AddPublishFolderFileLogger(this ILoggingBuilder builder)
    {
        builder.Services.Configure<FileLoggerOptions>(options =>
        {
            options.DirectoryPath = Path.Combine(AppContext.BaseDirectory, "logs");
            options.FileNamePrefix = "cleanup";
            options.MinimumLevel = LogLevel.Information;
        });

        builder.Services.AddSingleton<ILoggerProvider, FileLoggerProvider>();
        return builder;
    }
}

internal sealed class FileLoggerProvider(IOptions<FileLoggerOptions> options) : ILoggerProvider
{
    private readonly object syncRoot = new();

    public ILogger CreateLogger(string categoryName) =>
        new FileLogger(categoryName, options, syncRoot);

    public void Dispose()
    {
    }
}

internal sealed class FileLogger(
    string categoryName,
    IOptions<FileLoggerOptions> options,
    object syncRoot) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull =>
        NullScope.Instance;

    public bool IsEnabled(LogLevel logLevel) =>
        logLevel != LogLevel.None && logLevel >= options.Value.MinimumLevel;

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

        var message = formatter(state, exception);

        if (string.IsNullOrWhiteSpace(message) && exception is null)
        {
            return;
        }

        var optionsValue = options.Value;
        var logFilePath = Path.Combine(
            optionsValue.DirectoryPath,
            $"{optionsValue.FileNamePrefix}-{DateTimeOffset.Now:yyyyMMdd}.log");

        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{logLevel}] {categoryName}: {message}";

        if (exception is not null)
        {
            line += Environment.NewLine + exception;
        }

        try
        {
            lock (syncRoot)
            {
                Directory.CreateDirectory(optionsValue.DirectoryPath);
                File.AppendAllText(logFilePath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Logging must never crash the cleanup service.
        }
    }
}

internal sealed class NullScope : IDisposable
{
    public static readonly NullScope Instance = new();

    private NullScope()
    {
    }

    public void Dispose()
    {
    }
}
