using Microsoft.Extensions.Options;
using Tesseract;

namespace DocVerify.Api.Ocr;

public record OcrResult(string Text, float MeanConfidence);

// singleton. creating the engine loads the traineddata (~20 MB), so it is created once.
// TesseractEngine is not thread safe, hence the lock.
public class TesseractOcr(IOptions<OcrOptions> options) : IDisposable
{
    private readonly OcrOptions _options = options.Value;
    private readonly Lock _lock = new();
    private TesseractEngine? _engine;

    // dpi: pass it when known (rendered pdf pages). png from the renderer has no resolution set,
    // then tesseract guesses it from the text height and guessed ~450 for 300 dpi pages.
    public OcrResult Recognize(byte[] image, int? dpi = null)
    {
        using var original = Pix.LoadFromMemory(image);
        using var prepared = ImagePreprocessor.Prepare(original, _options);
        if (dpi is not null)
        {
            prepared.XRes = dpi.Value;
            prepared.YRes = dpi.Value;
        }

        lock (_lock)
        {
            _engine ??= CreateEngine();
            using var page = _engine.Process(prepared);
            // mean of the word confidences, 0..1
            return new OcrResult(page.GetText().Trim(), page.GetMeanConfidence());
        }
    }

    private TesseractEngine CreateEngine()
    {
        var path = _options.TessdataPath;
        if (!File.Exists(Path.Combine(path, _options.Language + ".traineddata")))
            throw new InvalidOperationException($"{_options.Language}.traineddata not found in {path}, run tools/get-tessdata.ps1");

        return new TesseractEngine(path, _options.Language, EngineMode.Default);
    }

    public void Dispose() => _engine?.Dispose();
}
