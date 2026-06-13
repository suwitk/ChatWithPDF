namespace ChatWithPDF.Application.Processing;

public interface IOutboxPollingService
{
    Task<int> PollOnceAsync(CancellationToken cancellationToken);
}
