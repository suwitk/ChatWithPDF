using ChatWithPDF.Application.Processing;
using ChatWithPDF.Domain.Documents;
using ChatWithPDF.Infrastructure.Documents;
using Microsoft.Extensions.Logging;

namespace ChatWithPDF.Infrastructure.Processing;

public sealed class OutboxPollingService(
    InMemoryDocumentStore store,
    ILogger<OutboxPollingService> logger) : IOutboxPollingService
{
    public Task<int> PollOnceAsync(CancellationToken cancellationToken)
    {
        var message = store.ClaimPendingOutboxMessage();
        if (message is null)
        {
            return Task.FromResult(0);
        }

        var document = store.GetDocument(message.DocumentId);
        if (document is null)
        {
            store.FailOutboxMessage(message.Id, "Document not found.");
            return Task.FromResult(1);
        }

        logger.LogInformation("Processing document {DocumentId} from outbox message {OutboxMessageId}", document.Id, message.Id);

        store.UpsertDocument(document with { Status = DocumentStatus.Processing });

        // Phase 1 foundation: the actual PDF extraction, chunking, embedding, and pgvector persistence
        // will replace this simulated transition in the ingestion phase.
        store.UpsertDocument(document with
        {
            Status = DocumentStatus.Completed,
            TotalPages = 0,
            TotalChunks = 0,
            ProcessedAt = DateTimeOffset.UtcNow
        });
        store.CompleteOutboxMessage(message.Id);

        return Task.FromResult(1);
    }
}
