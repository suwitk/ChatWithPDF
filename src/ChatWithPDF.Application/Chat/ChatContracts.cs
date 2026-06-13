namespace ChatWithPDF.Application.Chat;

public sealed record CreateChatSessionRequest(Guid DocumentId, string? Title);

public sealed record ChatSessionResult(
    Guid Id,
    Guid DocumentId,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyCollection<ChatMessageResult> Messages);

public sealed record CreateChatMessageRequest(string Question, int TopK = 5);

public sealed record ChatMessageResult(
    Guid Id,
    Guid SessionId,
    string Role,
    string Content,
    DateTimeOffset CreatedAt);

public sealed record CitationResult(
    Guid DocumentId,
    int PageNumber,
    Guid ChunkId,
    string ContentPreview,
    float SimilarityScore,
    int RankNo);

public sealed record TokenUsageResult(
    int PromptTokens,
    int CompletionTokens,
    int TotalTokens,
    decimal EstimatedCostUsd);

public sealed record CreateChatMessageResult(
    ChatMessageResult UserMessage,
    ChatMessageResult AssistantMessage,
    IReadOnlyCollection<CitationResult> Citations,
    TokenUsageResult Usage);
