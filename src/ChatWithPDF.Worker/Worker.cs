using ChatWithPDF.Application.Processing;
using ChatWithPDF.Infrastructure.Processing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ChatWithPDF.Worker;

public sealed class Worker(
    IOutboxPollingService outboxPollingService,
    IOptions<OutboxPollingOptions> options,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.IntervalSeconds));
        logger.LogInformation("Outbox polling worker started with interval {IntervalSeconds}s", interval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await outboxPollingService.PollOnceAsync(stoppingToken);
                if (processed == 0)
                {
                    logger.LogDebug("No pending outbox messages found.");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox polling iteration failed.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
