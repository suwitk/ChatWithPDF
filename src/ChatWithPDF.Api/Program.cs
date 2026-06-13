using ChatWithPDF.Application.Chat;
using ChatWithPDF.Application.Documents;
using ChatWithPDF.Domain.Documents;
using ChatWithPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.MapGet("/healthz", () => Results.Ok(new
{
    status = "ok",
    service = "ChatWithPDF.Api",
    timestamp = DateTimeOffset.UtcNow
}));

var documents = app.MapGroup("/api/documents");

documents.MapPost("/", async (
    HttpRequest httpRequest,
    IDocumentService documentService,
    CancellationToken cancellationToken) =>
{
    if (!httpRequest.HasFormContentType)
    {
        return Results.BadRequest(Error("invalid_content_type", "multipart/form-data is required."));
    }

    var form = await httpRequest.ReadFormAsync(cancellationToken);
    var file = form.Files["file"];
    if (file is null)
    {
        return Results.BadRequest(Error("file_required", "PDF file is required."));
    }

    await using var stream = file.OpenReadStream();
    var request = new CreateDocumentRequest(
        file.FileName,
        string.IsNullOrWhiteSpace(file.ContentType) ? "application/pdf" : file.ContentType,
        file.Length,
        form["title"].FirstOrDefault(),
        form["tags"].Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToArray(),
        stream);

    try
    {
        var result = await documentService.CreateAsync(request, cancellationToken);
        return Results.Accepted($"/api/documents/{result.DocumentId}", result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(Error("invalid_document", ex.Message));
    }
});

documents.MapGet("/", async (
    IDocumentService documentService,
    string? status,
    string? keyword,
    int? page,
    int? pageSize,
    CancellationToken cancellationToken) =>
{
    DocumentStatus? parsedStatus = null;
    var documentStatus = default(DocumentStatus);
    if (!string.IsNullOrWhiteSpace(status) &&
        !Enum.TryParse<DocumentStatus>(status, ignoreCase: true, out documentStatus))
    {
        return Results.BadRequest(Error("invalid_status", "Unknown document status."));
    }

    if (!string.IsNullOrWhiteSpace(status))
    {
        parsedStatus = documentStatus;
    }

    var result = await documentService.ListAsync(
        parsedStatus,
        keyword,
        page ?? 1,
        pageSize ?? 20,
        cancellationToken);

    return Results.Ok(result);
});

documents.MapGet("/{documentId:guid}", async (
    Guid documentId,
    IDocumentService documentService,
    CancellationToken cancellationToken) =>
{
    var document = await documentService.GetAsync(documentId, cancellationToken);
    return document is null
        ? Results.NotFound(Error("document_not_found", "Document not found."))
        : Results.Ok(document);
});

documents.MapDelete("/{documentId:guid}", async (
    Guid documentId,
    IDocumentService documentService,
    CancellationToken cancellationToken) =>
{
    var deleted = await documentService.DeleteAsync(documentId, cancellationToken);
    return deleted
        ? Results.Ok(new { success = true, message = "Document deleted." })
        : Results.NotFound(Error("document_not_found", "Document not found."));
});

documents.MapPost("/{documentId:guid}/retry-processing", async (
    Guid documentId,
    IDocumentService documentService,
    CancellationToken cancellationToken) =>
{
    try
    {
        var result = await documentService.RetryProcessingAsync(documentId, cancellationToken);
        return Results.Accepted($"/api/documents/{documentId}", result);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(Error("document_not_found", ex.Message));
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(Error("document_not_failed", ex.Message));
    }
});

var chatSessions = app.MapGroup("/api/chat/sessions");

chatSessions.MapPost("/", async (
    CreateChatSessionRequest request,
    IChatSessionService chatSessionService,
    CancellationToken cancellationToken) =>
{
    var result = await chatSessionService.CreateSessionAsync(request, cancellationToken);
    return Results.Created($"/api/chat/sessions/{result.Id}", result);
});

chatSessions.MapGet("/{sessionId:guid}", async (
    Guid sessionId,
    IChatSessionService chatSessionService,
    CancellationToken cancellationToken) =>
{
    var result = await chatSessionService.GetSessionAsync(sessionId, cancellationToken);
    return result is null
        ? Results.NotFound(Error("session_not_found", "Chat session not found."))
        : Results.Ok(result);
});

chatSessions.MapPost("/{sessionId:guid}/messages", async (
    Guid sessionId,
    CreateChatMessageRequest request,
    IChatSessionService chatSessionService,
    CancellationToken cancellationToken) =>
{
    try
    {
        var result = await chatSessionService.AddMessageAsync(sessionId, request, cancellationToken);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(Error("session_not_found", ex.Message));
    }
});

app.Run();

static object Error(string code, string message) => new
{
    traceId = Guid.NewGuid().ToString("N"),
    code,
    message,
    details = Array.Empty<string>()
};
