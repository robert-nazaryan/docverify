# DocVerify

A small service that extracts data from invoices (PDFs and scans) with OCR and an LLM.

The LLM is not trusted. Every value it returns comes with the page and the exact quote it was taken from,
and the app checks that against the text it extracted itself. Anything that does not check out
goes to manual review.

Stack: .NET 10, ASP.NET Core minimal API, EF Core + PostgreSQL, PdfPig, PDFtoImage, Tesseract,
Microsoft.Extensions.AI with the OpenAI SDK (Gemini through its OpenAI-compatible endpoint).

## How it works

1. `POST /documents` saves the file to `uploads/` and creates a document with status `Uploaded`.
2. A background worker claims one document at a time (`FOR UPDATE SKIP LOCKED`) and sets `Processing`.
3. Text per page:
   - PDF with a text layer: read directly (PdfPig);
   - PDF page with almost no text (scan): rendered at 300 dpi and OCRed with Tesseract
     (grayscale + deskew), the mean word confidence is saved;
   - PNG/JPG: always OCR.
4. The page texts go to the LLM (JSON response, temperature 0). It returns invoice number, date, vendor,
   currency, total, tax and line items, each with page and quote, plus a 2-3 sentence summary.
   Invalid JSON is asked for once more.
5. Checks, each failure is a review reason:
   - the quote is on the given page (fuzzy match >= 0.85, small OCR errors are ok);
   - the value matches its quote (amounts and dates are parsed);
   - line items + tax = total;
   - OCR confidence >= 0.75;
   - no missing fields.
6. No reasons: `Done`, otherwise `NeedsReview`. A person checks the result and approves or corrects it
   through `POST /documents/{id}/review`.
7. If processing throws (network, LLM rate limit), the document is retried after a growing pause,
   after 3 attempts it is `Failed` with the error.

The LLM only reads text and fills in fields. OCR, the checks and the status are plain code.
Logs contain ids and statuses, never document text or extracted values.

## Project layout

```
src/DocVerify.Api/
  Documents/   entity, statuses, upload storage, HTTP endpoints
  Processing/  background worker, per-document pipeline, PDF text layer
  Ocr/         Tesseract, page rendering, image preprocessing
  Ai/          LLM extraction, validation, fuzzy match, value parsing
  Data/        DbContext and migrations
tests/DocVerify.Tests/   unit tests (xUnit)
tools/                   sample generator, evaluation script, tessdata download
samples/                 10 generated invoices as PDF and scan, expected.json
```

## Run

Needs the .NET 10 SDK, Docker, and an API key for an OpenAI-compatible endpoint.
The default is Gemini `gemini-3.5-flash`, a free key is at https://aistudio.google.com/apikey.

Put the key into `src/DocVerify.Api/appsettings.Local.json` (gitignored):

```json
{ "Llm": { "ApiKey": "..." } }
```

or `dotnet user-secrets set "Llm:ApiKey" "..." --project src/DocVerify.Api`.

```
docker compose up -d
powershell -ExecutionPolicy Bypass -File tools/get-tessdata.ps1
dotnet run --project src/DocVerify.Api
```

The API listens on http://localhost:5080. In Development the migrations are applied on startup.
Example requests are in `src/DocVerify.Api/DocVerify.Api.http`.

Tests: `dotnet test` (the OCR test is skipped if `tessdata/` is missing).

## API

| Method | Path | |
|---|---|---|
| POST | `/documents` | upload (multipart, field `file`; pdf, png, jpg) |
| GET | `/documents?status=...` | list |
| GET | `/documents/{id}` | status, error, pages with text, source and OCR confidence |
| GET | `/documents/{id}/result` | extracted fields with page and quote, summary, review reasons |
| POST | `/documents/{id}/review` | for `NeedsReview`: optional corrections of the top-level fields, sets `Done` |

## Known limitations

- An OCR error that the LLM copies passes all checks: they compare against the OCR text, not the image.
- Processing needs the LLM: without a key or over quota the document ends as `Failed`.
- One worker, documents are processed one by one; a retry pause also pauses the queue.
- A document stays in `Processing` if the app crashes mid-processing.
- Only the `eng` OCR model; file type is checked by extension; review corrects top-level fields only.
- Tested on Windows only (Tesseract and PDFtoImage use native libraries).
- No auth.
