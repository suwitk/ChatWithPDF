namespace ChatWithPDF.Application.Chat;

public interface IChatSessionService
{
    Task<ChatSessionResult> CreateSessionAsync(CreateChatSessionRequest request, CancellationToken cancellationToken);

    Task<ChatSessionResult?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<CreateChatMessageResult> AddMessageAsync(
        Guid sessionId,
        CreateChatMessageRequest request,
        CancellationToken cancellationToken);
}
