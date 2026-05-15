using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace CleanUpService.Cleanup;

public sealed class CleanupRunner(
    ILogger<CleanupRunner> logger,
    IOptions<CleanupOptions> options) : ICleanupRunner
{
    private static readonly EnumerationOptions EnumerationOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    private static readonly string[] ProtectedPaths =
    [
        "/",
        "/bin",
        "/boot",
        "/dev",
        "/etc",
        "/home",
        "/lib",
        "/lib64",
        "/media",
        "/mnt",
        "/opt",
        "/proc",
        "/root",
        "/run",
        "/sbin",
        "/srv",
        "/sys",
        "/usr",
        "/var"
    ];

    public Task<CleanupSummary> RunAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var cleanupOptions = options.Value;
        var summary = new CleanupSummaryBuilder();

        if (!cleanupOptions.Enabled)
        {
            logger.LogInformation("Limpeza desabilitada pela configuracao.");
            return Task.FromResult(summary.Build(stopwatch.Elapsed));
        }

        logger.LogInformation(
            "Iniciando limpeza. PastaBase={BaseDirectory}; DryRun={DryRun}",
            AppContext.BaseDirectory,
            cleanupOptions.DryRun);

        foreach (var target in cleanupOptions.Targets.Where(static target => target.Enabled))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CleanTarget(target, cleanupOptions.DryRun, summary, cancellationToken);
        }

        CleanOldLogFiles(cleanupOptions, summary, cancellationToken);

        stopwatch.Stop();
        return Task.FromResult(summary.Build(stopwatch.Elapsed));
    }

    private void CleanTarget(
        CleanupTargetOptions target,
        bool dryRun,
        CleanupSummaryBuilder summary,
        CancellationToken cancellationToken)
    {
        var path = NormalizePath(target.Path);

        if (string.IsNullOrWhiteSpace(path))
        {
            logger.LogWarning("Alvo ignorado porque o caminho esta vazio.");
            summary.AddFailure();
            return;
        }

        if (IsProtectedPath(path))
        {
            logger.LogWarning("Alvo protegido ignorado: {Path}", path);
            summary.AddFailure();
            return;
        }

        if (!Directory.Exists(path))
        {
            logger.LogWarning("Alvo ignorado porque nao existe: {Path}", path);
            summary.AddFailure();
            return;
        }

        var cutoffUtc = DateTimeOffset.UtcNow.AddDays(-Math.Max(0, target.MinAgeDays));

        logger.LogInformation(
            "Limpando alvo {Path}; idadeMinimaDias={MinAgeDays}; recursivo={Recursive}",
            path,
            target.MinAgeDays,
            target.Recursive);

        summary.AddTarget();
        CleanDirectory(path, target, cutoffUtc, dryRun, summary, isRoot: true, cancellationToken);
    }

    private void CleanDirectory(
        string directoryPath,
        CleanupTargetOptions target,
        DateTimeOffset cutoffUtc,
        bool dryRun,
        CleanupSummaryBuilder summary,
        bool isRoot,
        CancellationToken cancellationToken)
    {
        IEnumerable<string> entries;

        try
        {
            entries = Directory.EnumerateFileSystemEntries(directoryPath, "*", EnumerationOptions);
        }
        catch (Exception exception) when (IsRecoverableIoException(exception))
        {
            logger.LogWarning(exception, "Nao foi possivel enumerar {Path}", directoryPath);
            summary.AddFailure();
            return;
        }

        foreach (var entryPath in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessEntry(entryPath, target, cutoffUtc, dryRun, summary, cancellationToken);
        }

        if (!isRoot && target.DeleteEmptyDirectories && IsOlderThan(directoryPath, cutoffUtc))
        {
            DeleteDirectoryIfEmpty(directoryPath, dryRun, summary);
        }
    }

    private void ProcessEntry(
        string entryPath,
        CleanupTargetOptions target,
        DateTimeOffset cutoffUtc,
        bool dryRun,
        CleanupSummaryBuilder summary,
        CancellationToken cancellationToken)
    {
        var name = System.IO.Path.GetFileName(entryPath);

        if (MatchesAny(name, target.ExcludedNames))
        {
            logger.LogDebug("Entrada ignorada por exclusao: {Path}", entryPath);
            return;
        }

        FileAttributes attributes;

        try
        {
            attributes = File.GetAttributes(entryPath);
        }
        catch (Exception exception) when (IsRecoverableIoException(exception))
        {
            logger.LogWarning(exception, "Nao foi possivel ler atributos de {Path}", entryPath);
            summary.AddFailure();
            return;
        }

        if (attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            logger.LogDebug("Link simbolico ignorado: {Path}", entryPath);
            return;
        }

        if (attributes.HasFlag(FileAttributes.Directory))
        {
            if (target.Recursive)
            {
                CleanDirectory(entryPath, target, cutoffUtc, dryRun, summary, isRoot: false, cancellationToken);
            }

            return;
        }

        if (IsOlderThan(entryPath, cutoffUtc))
        {
            DeleteFile(entryPath, dryRun, summary);
        }
    }

    private void DeleteFile(string path, bool dryRun, CleanupSummaryBuilder summary)
    {
        long fileSize = 0;

        try
        {
            var fileInfo = new FileInfo(path);
            fileSize = fileInfo.Exists ? fileInfo.Length : 0;

            if (!dryRun)
            {
                File.Delete(path);
            }

            summary.AddFile(fileSize);

            logger.LogInformation(
                "{Action} arquivo {Path}; bytes={Bytes}",
                dryRun ? "Simulado" : "Removido",
                path,
                fileSize);
        }
        catch (Exception exception) when (IsRecoverableIoException(exception))
        {
            logger.LogWarning(exception, "Nao foi possivel remover arquivo {Path}", path);
            summary.AddFailure();
        }
    }

    private void DeleteDirectoryIfEmpty(string path, bool dryRun, CleanupSummaryBuilder summary)
    {
        try
        {
            if (Directory.EnumerateFileSystemEntries(path, "*", EnumerationOptions).Any())
            {
                return;
            }

            if (!dryRun)
            {
                Directory.Delete(path, recursive: false);
            }

            summary.AddDirectory();

            logger.LogInformation(
                "{Action} diretorio vazio {Path}",
                dryRun ? "Simulado" : "Removido",
                path);
        }
        catch (Exception exception) when (IsRecoverableIoException(exception))
        {
            logger.LogWarning(exception, "Nao foi possivel remover diretorio {Path}", path);
            summary.AddFailure();
        }
    }

    private void CleanOldLogFiles(
        CleanupOptions cleanupOptions,
        CleanupSummaryBuilder summary,
        CancellationToken cancellationToken)
    {
        if (cleanupOptions.LogRetentionDays <= 0)
        {
            return;
        }

        var logsPath = System.IO.Path.Combine(AppContext.BaseDirectory, "logs");

        if (!Directory.Exists(logsPath))
        {
            return;
        }

        var logTarget = new CleanupTargetOptions
        {
            Path = logsPath,
            MinAgeDays = cleanupOptions.LogRetentionDays,
            Recursive = false,
            DeleteEmptyDirectories = false,
            ExcludedNames = ["cleanup-" + DateTimeOffset.Now.ToString("yyyyMMdd") + ".log"]
        };

        logger.LogInformation(
            "Limpando logs antigos em {Path}; retencaoDias={RetentionDays}",
            logsPath,
            cleanupOptions.LogRetentionDays);

        summary.AddTarget();

        IEnumerable<string> logFilePaths;

        try
        {
            logFilePaths = Directory.EnumerateFiles(logsPath, "*.log", EnumerationOptions);
        }
        catch (Exception exception) when (IsRecoverableIoException(exception))
        {
            logger.LogWarning(exception, "Nao foi possivel enumerar logs em {Path}", logsPath);
            summary.AddFailure();
            return;
        }

        foreach (var logFilePath in logFilePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (MatchesAny(System.IO.Path.GetFileName(logFilePath), logTarget.ExcludedNames))
            {
                continue;
            }

            if (IsOlderThan(logFilePath, DateTimeOffset.UtcNow.AddDays(-cleanupOptions.LogRetentionDays)))
            {
                DeleteFile(logFilePath, cleanupOptions.DryRun, summary);
            }
        }
    }

    private static string NormalizePath(string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return string.Empty;
        }

        var path = Environment.ExpandEnvironmentVariables(configuredPath.Trim());

        if (path == "~")
        {
            path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        else if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                path[2..]);
        }

        var fullPath = System.IO.Path.GetFullPath(path);
        var rootPath = System.IO.Path.GetPathRoot(fullPath);

        if (string.Equals(fullPath, rootPath, StringComparison.Ordinal))
        {
            return fullPath;
        }

        return fullPath.TrimEnd(
            System.IO.Path.DirectorySeparatorChar,
            System.IO.Path.AltDirectorySeparatorChar);
    }

    private static bool IsProtectedPath(string path) =>
        ProtectedPaths.Any(protectedPath => string.Equals(path, protectedPath, StringComparison.Ordinal));

    private static bool IsOlderThan(string path, DateTimeOffset cutoffUtc)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path) < cutoffUtc.UtcDateTime;
        }
        catch
        {
            return false;
        }
    }

    private static bool MatchesAny(string name, IEnumerable<string> patterns) =>
        patterns.Any(pattern => MatchesWildcard(name, pattern));

    private static bool MatchesWildcard(string value, string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        var valueIndex = 0;
        var patternIndex = 0;
        var starIndex = -1;
        var matchIndex = 0;

        while (valueIndex < value.Length)
        {
            if (patternIndex < pattern.Length
                && (pattern[patternIndex] == '?' || pattern[patternIndex] == value[valueIndex]))
            {
                valueIndex++;
                patternIndex++;
            }
            else if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                starIndex = patternIndex;
                matchIndex = valueIndex;
                patternIndex++;
            }
            else if (starIndex != -1)
            {
                patternIndex = starIndex + 1;
                matchIndex++;
                valueIndex = matchIndex;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }

    private static bool IsRecoverableIoException(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or DirectoryNotFoundException
            or FileNotFoundException
            or PathTooLongException;
}
