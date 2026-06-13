using ChatWithPDF.Domain.Documents;
using ChatWithPDF.Domain.Outbox;

namespace ChatWithPDF.Infrastructure.Documents;

public sealed class InMemoryDocumentStore
{
    private readonly object _gate = new();
    private readonly List<DocumentRecord> _documents = [];
    private readonly List<OutboxMessageRecord> _outboxMessages = [];

    public DocumentRecord AddDocument(DocumentRecord document)
    {
        lock (_gate)
        {
            _documents.Add(document);
            return document;
        }
    }

    public IReadOnlyCollection<DocumentRecord> ListDocuments()
    {
        lock (_gate)
        {
            return _documents.ToArray();
        }
    }

    public DocumentRecord? GetDocument(Guid documentId)
    {
        lock (_gate)
        {
            return _documents.FirstOrDefault(x => x.Id == documentId);
        }
    }

    public void UpsertDocument(DocumentRecord document)
    {
        lock (_gate)
        {
            var index = _documents.FindIndex(x => x.Id == document.Id);
            if (index >= 0)
            {
                _documents[index] = document;
            }
        }
    }

    public bool MarkDeleted(Guid documentId)
    {
        lock (_gate)
        {
            var document = _documents.FirstOrDefault(x => x.Id == documentId);
            if (document is null)
            {
                return false;
            }

            UpsertDocument(document with { Status = DocumentStatus.Deleted });
            return true;
        }
    }

    public OutboxMessageRecord AddOutboxMessage(Guid documentId)
    {
        var message = new OutboxMessageRecord(
            Guid.NewGuid(),
            OutboxMessageTypes.ProcessDocument,
            documentId,
            OutboxMessageStatus.Pending,
            0,
            DateTimeOffset.UtcNow,
            null,
            null);

        lock (_gate)
        {
            _outboxMessages.Add(message);
            return message;
        }
    }

    public OutboxMessageRecord? ClaimPendingOutboxMessage()
    {
        lock (_gate)
        {
            var index = _outboxMessages.FindIndex(x => x.Status == OutboxMessageStatus.Pending);
            if (index < 0)
            {
                return null;
            }

            var message = _outboxMessages[index] with { Status = OutboxMessageStatus.Processing };
            _outboxMessages[index] = message;
            return message;
        }
    }

    public void CompleteOutboxMessage(Guid messageId)
    {
        UpdateOutboxMessage(messageId, OutboxMessageStatus.Completed, null);
    }

    public void FailOutboxMessage(Guid messageId, string errorMessage)
    {
        UpdateOutboxMessage(messageId, OutboxMessageStatus.Failed, errorMessage);
    }

    private void UpdateOutboxMessage(Guid messageId, OutboxMessageStatus status, string? errorMessage)
    {
        lock (_gate)
        {
            var index = _outboxMessages.FindIndex(x => x.Id == messageId);
            if (index >= 0)
            {
                _outboxMessages[index] = _outboxMessages[index] with
                {
                    Status = status,
                    ProcessedAt = DateTimeOffset.UtcNow,
                    ErrorMessage = errorMessage
                };
            }
        }
    }
}

public sealed record OutboxMessageRecord(
    Guid Id,
    string Type,
    Guid DocumentId,
    OutboxMessageStatus Status,
    int RetryCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt,
    string? ErrorMessage);
