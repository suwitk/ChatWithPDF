namespace ChatWithPDF.Infrastructure.Processing;

public sealed class OutboxPollingOptions
{
    public const string SectionName = "OutboxPolling";

    public int IntervalSeconds { get; init; } = 5;
}
