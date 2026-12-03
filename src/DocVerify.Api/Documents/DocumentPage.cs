namespace DocVerify.Api.Documents;

public class DocumentPage
{
    public long Id { get; set; }
    public Guid DocumentId { get; set; }
    public int PageNumber { get; set; }
    public string Text { get; set; } = "";
    public PageSource Source { get; set; }
    public float? OcrConfidence { get; set; }
}

public enum PageSource
{
    TextLayer,
    Ocr
}
