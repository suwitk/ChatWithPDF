using ChatWithPDF.Application.Chat;

namespace ChatWithPDF.Infrastructure.Chat;

public sealed class ChatSessionService : IChatSessionService
{
    private readonly object _gate = new();
    private readonly List<ChatSessionResult> _sessions = [];

    public Task<ChatSessionResult> CreateSessionAsync(CreateChatSessionRequest request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var session = new ChatSessionResult(
            Guid.NewGuid(),
            request.DocumentId,
            string.IsNullOrWhiteSpace(request.Title) ? "New Chat" : request.Title,
            now,
            now,
            []);

        lock (_gate)
        {
            _sessions.Add(session);
        }

        return Task.FromResult(session);
    }

    public Task<ChatSessionResult?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_sessions.FirstOrDefault(x => x.Id == sessionId));
        }
    }

    public Task<CreateChatMessageResult> AddMessageAsync(
        Guid sessionId,
        CreateChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        ChatSessionResult? session;
        lock (_gate)
        {
            session = _sessions.FirstOrDefault(x => x.Id == sessionId);
        }

        if (session is null)
        {
            throw new KeyNotFoundException("Chat session not found.");
        }

        var now = DateTimeOffset.UtcNow;
        var userMessage = new ChatMessageResult(Guid.NewGuid(), sessionId, "user", request.Question, now);
        var assistantMessage = new ChatMessageResult(
            Guid.NewGuid(),
            sessionId,
            "assistant",
            "Chat RAG implementation will be connected in the next phase.",
            now);

        var result = new CreateChatMessageResult(
            userMessage,
            assistantMessage,
            [],
            new TokenUsageResult(0, 0, 0, 0));

        lock (_gate)
        {
            var index = _sessions.FindIndex(x => x.Id == sessionId);
            if (index >= 0)
            {
                var messages = _sessions[index].Messages.Concat([userMessage, assistantMessage]).ToArray();
                _sessions[index] = _sessions[index] with { Messages = messages, UpdatedAt = now };
            }
        }

        return Task.FromResult(result);
    }
}
