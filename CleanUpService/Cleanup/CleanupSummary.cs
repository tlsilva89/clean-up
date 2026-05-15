namespace CleanUpService.Cleanup;

public sealed record CleanupSummary(
    int TargetsScanned,
    int FilesDeleted,
    int DirectoriesDeleted,
    long BytesFreed,
    int Failures,
    TimeSpan Duration);

internal sealed class CleanupSummaryBuilder
{
    public int TargetsScanned { get; private set; }

    public int FilesDeleted { get; private set; }

    public int DirectoriesDeleted { get; private set; }

    public long BytesFreed { get; private set; }

    public int Failures { get; private set; }

    public void AddTarget() => TargetsScanned++;

    public void AddFile(long bytes)
    {
        FilesDeleted++;
        BytesFreed += Math.Max(0, bytes);
    }

    public void AddDirectory() => DirectoriesDeleted++;

    public void AddFailure() => Failures++;

    public CleanupSummary Build(TimeSpan duration) =>
        new(TargetsScanned, FilesDeleted, DirectoriesDeleted, BytesFreed, Failures, duration);
}
