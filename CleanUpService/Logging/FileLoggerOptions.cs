namespace CleanUpService.Logging;

public sealed class FileLoggerOptions
{
    public string DirectoryPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "logs");

    public string FileNamePrefix { get; set; } = "cleanup";

    public LogLevel MinimumLevel { get; set; } = LogLevel.Information;
}
