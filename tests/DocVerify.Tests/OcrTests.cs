using System.Text.Json;
using DocVerify.Api.Ocr;
using DocVerify.Api.Processing;
using Microsoft.Extensions.Options;
using Tesseract;

namespace DocVerify.Tests;

public class OcrTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string Samples = Path.Combine(RepoRoot, "samples");
    private static readonly string Tessdata = Path.Combine(RepoRoot, "tessdata");

    [Theory]
    [InlineData("", true)]
    [InlineData("  \n 3 ", true)]
    [InlineData("Page 1 of 2", true)]
    [InlineData("Invoice No: INV-2026-001 Total 120.50", false)]
    public void NeedsOcr_WhenTextLayerIsAlmostEmpty(string text, bool expected)
    {
        Assert.Equal(expected, DocumentProcessor.NeedsOcr(text, minChars: 20));
    }

    [Fact]
    public void RenderPage_ReturnsPng()
    {
        var pdf = File.ReadAllBytes(Path.Combine(Samples, "invoice-01.pdf"));

        var png = new PdfPageRenderer().RenderPage(pdf, 0, dpi: 100);

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
    }

    [Theory]
    [InlineData(false, false, false, 8)]
    [InlineData(true, false, false, 8)]
    [InlineData(true, true, true, 1)]
    [InlineData(false, false, true, 1)]
    public void Prepare_ProducesExpectedBitDepth(bool grayscale, bool deskew, bool binarize, int expectedDepth)
    {
        // the jpg scans are already 8 bit gray
        using var input = Pix.LoadFromFile(Path.Combine(Samples, "invoice-02-scan.jpg"));
        var options = new OcrOptions { Grayscale = grayscale, Deskew = deskew, Binarize = binarize };

        using var result = ImagePreprocessor.Prepare(input, options);

        Assert.Equal(expectedDepth, result.Depth);
    }

    [Fact]
    public void Recognize_ReadsScannedInvoice()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(Tessdata, "eng.traineddata")),
            "tessdata missing, run tools/get-tessdata.ps1");

        var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(Samples, "expected.json")))
            .RootElement.EnumerateArray().First(e => e.GetProperty("id").GetString() == "invoice-02");
        using var ocr = new TesseractOcr(Options.Create(new OcrOptions { TessdataPath = Tessdata }));

        var result = ocr.Recognize(File.ReadAllBytes(Path.Combine(Samples, "invoice-02-scan.jpg")));

        Assert.Contains(expected.GetProperty("invoice_number").GetString()!, result.Text);
        Assert.InRange(result.MeanConfidence, 0.7f, 1f);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DocVerify.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
