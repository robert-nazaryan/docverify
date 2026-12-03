using DocVerify.Api.Documents;

namespace DocVerify.Tests;

public class DocumentTests
{
    [Theory]
    [InlineData(1, DocumentStatus.Uploaded)]
    [InlineData(2, DocumentStatus.Uploaded)]
    [InlineData(3, DocumentStatus.Failed)]
    public void RegisterFailure_RetriesUntilMaxAttempts(int attempts, DocumentStatus expected)
    {
        var document = new Document { Status = DocumentStatus.Processing, Attempts = attempts };

        document.RegisterFailure("broken pdf", maxAttempts: 3, DateTime.UtcNow);

        Assert.Equal(expected, document.Status);
        Assert.Equal("broken pdf", document.Error);
    }

    [Theory]
    [InlineData("invoice.pdf", "application/pdf")]
    [InlineData("SCAN.PNG", "image/png")]
    [InlineData("photo.jpeg", "image/jpeg")]
    [InlineData("photo.jpg", "image/jpeg")]
    [InlineData("notes.txt", null)]
    [InlineData("noextension", null)]
    public void GetContentType_UsesExtension(string fileName, string? expected)
    {
        Assert.Equal(expected, UploadStorage.GetContentType(fileName));
    }
}
