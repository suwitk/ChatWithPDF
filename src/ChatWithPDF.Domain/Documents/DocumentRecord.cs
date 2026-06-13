namespace ChatWithPDF.Domain.Documents;

public sealed record DocumentRecord(
    Guid Id,
    string FileName,
    string? Title,
    long FileSizeBytes,
    string ContentType,
    DocumentStatus Status,
    int TotalPages,
    int TotalChunks,
    DateTimeOffset UploadedAt,
    DateTimeOffset? ProcessedAt,
    string? ErrorMessage);
