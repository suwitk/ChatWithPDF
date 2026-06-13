using ChatWithPDF.Application.Chat;
using ChatWithPDF.Application.Documents;
using ChatWithPDF.Application.Processing;
using ChatWithPDF.Application.Storage;
using ChatWithPDF.Infrastructure.Chat;
using ChatWithPDF.Infrastructure.Documents;
using ChatWithPDF.Infrastructure.Processing;
using ChatWithPDF.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ChatWithPDF.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<LocalFileStorageOptions>(
            configuration.GetSection(LocalFileStorageOptions.SectionName));
        services.Configure<OutboxPollingOptions>(
            configuration.GetSection(OutboxPollingOptions.SectionName));

        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<InMemoryDocumentStore>();
        services.AddSingleton<IDocumentService, DocumentService>();
        services.AddSingleton<IChatSessionService, ChatSessionService>();
        services.AddSingleton<IOutboxPollingService, OutboxPollingService>();

        return services;
    }
}
