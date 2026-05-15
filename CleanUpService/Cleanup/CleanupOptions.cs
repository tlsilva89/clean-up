namespace CleanUpService.Cleanup;

public sealed class CleanupOptions
{
    public const string SectionName = "Cleanup";

    public bool Enabled { get; set; } = true;

    public bool DryRun { get; set; }

    public int LogRetentionDays { get; set; } = 30;

    public List<CleanupTargetOptions> Targets { get; set; } = [];
}

public sealed class CleanupTargetOptions
{
    public bool Enabled { get; set; } = true;

    public string Path { get; set; } = string.Empty;

    public int MinAgeDays { get; set; } = 7;

    public bool Recursive { get; set; } = true;

    public bool DeleteEmptyDirectories { get; set; } = true;

    public List<string> ExcludedNames { get; set; } = [];
}
