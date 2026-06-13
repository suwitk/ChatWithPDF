using ChatWithPDF.Application.Documents;
using ChatWithPDF.Application.Storage;
using ChatWithPDF.Domain.Documents;

namespace ChatWithPDF.Infrastructure.Documents;

public sealed class DocumentService(InMemoryDocumentStore store, IFileStorage fileStorage) : IDocumentService
{
    public async Task<DocumentUploadResult> CreateAsync(CreateDocumentRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase) &&
            !request.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only PDF files are supported.");
        }

        const long maxFileSizeBytes = 50L * 1024 * 1024;
        if (request.FileSizeBytes > maxFileSizeBytes)
        {
            throw new InvalidOperationException("Maximum file size is 50 MB.");
        }

        _ = await fileStorage.SaveAsync(request.FileName, request.Content, cancellationToken);

        var document = new DocumentRecord(
            Guid.NewGuid(),
            request.FileName,
            request.Title,
            request.FileSizeBytes,
            string.IsNullOrWhiteSpace(request.ContentType) ? "application/pdf" : request.ContentType,
            DocumentStatus.Pending,
            0,
            0,
            DateTimeOffset.UtcNow,
            null,
            null);

        store.AddDocument(document);
        store.AddOutboxMessage(document.Id);

        return new DocumentUploadResult(document.Id, document.Status, "Document accepted for processing.");
    }

    public Task<PagedResult<DocumentRecord>> ListAsync(
        DocumentStatus? status,
        string? keyword,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = store.ListDocuments()
            .Where(x => x.Status != DocumentStatus.Deleted);

        if (status is not null)
        {
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            query = query.Where(x =>
                x.FileName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (x.Title?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var totalItems = query.Count();
        var items = query
            .OrderByDescending(x => x.UploadedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToArray();

        return Task.FromResult(new PagedResult<DocumentRecord>(items, page, pageSize, totalItems));
    }

    public Task<DocumentRecord?> GetAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = store.GetDocument(documentId);
        return Task.FromResult(document?.Status == DocumentStatus.Deleted ? null : document);
    }

    public Task<bool> DeleteAsync(Guid documentId, CancellationToken cancellationToken)
    {
        return Task.FromResult(store.MarkDeleted(documentId));
    }

    public Task<DocumentProcessingResult> RetryProcessingAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = store.GetDocument(documentId);
        if (document is null)
        {
            throw new KeyNotFoundException("Document not found.");
        }

        if (document.Status != DocumentStatus.Failed)
        {
            throw new InvalidOperationException("Only failed documents can be retried.");
        }

        var pending = document with
        {
            Status = DocumentStatus.Pending,
            ErrorMessage = null,
            ProcessedAt = null
        };
        store.UpsertDocument(pending);
        var outbox = store.AddOutboxMessage(documentId);

        return Task.FromResult(new DocumentProcessingResult(
            documentId,
            pending.Status,
            outbox.Id,
            "Document processing retry accepted."));
    }
}
