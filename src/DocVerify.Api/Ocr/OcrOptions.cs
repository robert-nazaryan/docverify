namespace DocVerify.Api.Ocr;

public class OcrOptions
{
    // relative paths are resolved against the content root in Program.cs
    public string TessdataPath { get; set; } = "tessdata";
    public string Language { get; set; } = "eng";

    // pdf pages with fewer letters/digits than this are treated as scans
    public int MinTextLayerChars { get; set; } = 20;
    public int RenderDpi { get; set; } = 300;

    // preprocessing switches, to compare results with and without.
    // binarize is off by default: on the samples it lost commas/dots in amounts (see README)
    public bool Grayscale { get; set; } = true;
    public bool Deskew { get; set; } = true;
    public bool Binarize { get; set; }
}
