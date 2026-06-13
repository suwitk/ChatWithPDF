using ChatWithPDF.Domain.Documents;

namespace ChatWithPDF.Application.Documents;

public sealed record CreateDocumentRequest(
    string FileName,
    string ContentType,
    long FileSizeBytes,
    string? Title,
    IReadOnlyCollection<string> Tags,
    Stream Content);

public sealed record DocumentUploadResult(
    Guid DocumentId,
    DocumentStatus Status,
    string Message);

public sealed record DocumentProcessingResult(
    Guid DocumentId,
    DocumentStatus Status,
    Guid OutboxMessageId,
    string Message);

public sealed record PagedResult<T>(
    IReadOnlyCollection<T> Items,
    int Page,
    int PageSize,
    int TotalItems);
