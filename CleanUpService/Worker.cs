namespace CleanUpService;

using CleanUpService.Cleanup;

public sealed class Worker(
    ILogger<Worker> logger,
    ICleanupRunner cleanupRunner,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var summary = await cleanupRunner.RunAsync(stoppingToken);

            logger.LogInformation(
                "Limpeza finalizada. Alvos={TargetsScanned}; arquivos={FilesDeleted}; diretorios={DirectoriesDeleted}; bytesLiberados={BytesFreed}; falhas={Failures}; duracao={Duration}",
                summary.TargetsScanned,
                summary.FilesDeleted,
                summary.DirectoriesDeleted,
                summary.BytesFreed,
                summary.Failures,
                summary.Duration);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning("Limpeza cancelada pelo host.");
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "Falha inesperada durante a limpeza.");
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }
}
