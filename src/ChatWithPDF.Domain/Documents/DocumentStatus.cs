namespace ChatWithPDF.Domain.Documents;

public enum DocumentStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Deleted = 4
}
