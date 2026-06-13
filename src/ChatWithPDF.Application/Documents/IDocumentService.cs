using ChatWithPDF.Domain.Documents;

namespace ChatWithPDF.Application.Documents;

public interface IDocumentService
{
    Task<DocumentUploadResult> CreateAsync(CreateDocumentRequest request, CancellationToken cancellationToken);

    Task<PagedResult<DocumentRecord>> ListAsync(
        DocumentStatus? status,
        string? keyword,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<DocumentRecord?> GetAsync(Guid documentId, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid documentId, CancellationToken cancellationToken);

    Task<DocumentProcessingResult> RetryProcessingAsync(Guid documentId, CancellationToken cancellationToken);
}
