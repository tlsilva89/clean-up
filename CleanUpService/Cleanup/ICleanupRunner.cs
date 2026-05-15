namespace CleanUpService.Cleanup;

public interface ICleanupRunner
{
    Task<CleanupSummary> RunAsync(CancellationToken cancellationToken);
}
