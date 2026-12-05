namespace DocVerify.Api.Documents;

public class Document
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string StoragePath { get; set; } = "";
    public DocumentStatus Status { get; set; }
    public string? Error { get; set; }
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<DocumentPage> Pages { get; set; } = [];

    // ExtractedInvoice as json, null if the llm gave no usable answer
    public string? ExtractionJson { get; set; }
    public List<string> ReviewReasons { get; set; } = [];
    public DateTime? ReviewedAt { get; set; }

    // called after a failed processing attempt. Attempts is already incremented when the document is claimed.
    public void RegisterFailure(string error, int maxAttempts, DateTime now)
    {
        Error = error;
        Status = Attempts >= maxAttempts ? DocumentStatus.Failed : DocumentStatus.Uploaded;
        UpdatedAt = now;
    }
}
