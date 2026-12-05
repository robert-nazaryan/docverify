using PDFtoImage;

namespace DocVerify.Api.Ocr;

public class PdfPageRenderer
{
    // renders one page (0-based) to png bytes
    public byte[] RenderPage(byte[] pdf, int pageIndex, int dpi)
    {
        using var output = new MemoryStream();
        // PDFtoImage is marked windows/linux/macos only (native pdfium + skia). that's all we run on,
        // and the analyzer can't follow a guard that checks three platforms.
#pragma warning disable CA1416
        Conversion.SavePng(output, pdf, pageIndex, options: new RenderOptions(Dpi: dpi));
#pragma warning restore CA1416
        return output.ToArray();
    }
}
