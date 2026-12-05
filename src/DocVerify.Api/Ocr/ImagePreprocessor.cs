using Tesseract;

namespace DocVerify.Api.Ocr;

// uses leptonica (comes with the Tesseract package) for the image work
public static class ImagePreprocessor
{
    // returns a new Pix, the input is not disposed
    public static Pix Prepare(Pix input, OcrOptions options)
    {
        var pix = input.Clone();

        // binarization needs an 8 bit gray image, so it implies grayscale
        if ((options.Grayscale || options.Binarize) && pix.Depth != 8)
            pix = Replace(pix, pix.Depth == 32 ? pix.ConvertRGBToGray() : pix.ConvertTo8(0));

        // deskew before binarizing, rotating a black/white image makes jagged letters
        if (options.Deskew)
            pix = Replace(pix, pix.Deskew());

        if (options.Binarize)
        {
            // otsu threshold per 300x300 tile, so uneven background (shadows, gray paper) is handled.
            // values are the ones leptonica's docs suggest.
            pix = Replace(pix, pix.BinarizeOtsuAdaptiveThreshold(300, 300, 10, 10, 0.1f));
        }

        return pix;
    }

    private static Pix Replace(Pix old, Pix result)
    {
        old.Dispose();
        return result;
    }
}
