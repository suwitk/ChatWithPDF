using ChatWithPDF.Domain.Documents;
using ChatWithPDF.Domain.Outbox;

namespace ChatWithPDF.Tests;

public static class ArchitectureSmokeTests
{
    public static bool DocumentStatusStartsWithPending()
    {
        return (int)DocumentStatus.Pending == 0;
    }

    public static bool OutboxProcessDocumentMessageTypeIsStable()
    {
        return OutboxMessageTypes.ProcessDocument == "ProcessDocument";
    }
}
