# DocVerify

Small service for extracting data from invoices (PDFs and scans) with OCR and an LLM.
The main idea: every extracted value should be checkable against the original document,
and anything the system is not sure about goes to manual review.

## Plan

- [x] Upload documents, store them, process in background
- [x] Text extraction from PDFs that have a text layer
- [x] OCR for scanned pages (Tesseract)
- [x] LLM extraction of fields + short summary
- [x] Check LLM output against the document text, flag for review

## Run

Needs the .NET 10 SDK, Docker and an API key for an OpenAI-compatible endpoint.
The default config uses Gemini (`gemini-3.5-flash`), a free key is at https://aistudio.google.com/apikey.

Put the key into `src/DocVerify.Api/appsettings.Local.json` (gitignored):

```json
{ "Llm": { "ApiKey": "..." } }
```

or into user-secrets: `dotnet user-secrets set "Llm:ApiKey" "..." --project src/DocVerify.Api`.
Endpoint and model are in `appsettings.json` under `Llm`.

```
docker compose up -d
powershell -ExecutionPolicy Bypass -File tools/get-tessdata.ps1
dotnet run --project src/DocVerify.Api
```

Without a key the app starts, but documents end as `Failed` with "Llm:ApiKey is not set".

In Development the app applies EF migrations on startup. Example requests are in
`src/DocVerify.Api/DocVerify.Api.http`.

Tests: `dotnet test` (the OCR test is skipped if `tessdata/` is missing).

## What works

- `POST /documents` (multipart, field `file`): pdf, png or jpg. The file goes to `uploads/`, the document gets status `Uploaded`.
- A background worker polls the db, claims one document at a time (`FOR UPDATE SKIP LOCKED`) and extracts text per page.
- PDF pages: text layer via PdfPig. If a page has fewer than 20 letters/digits it is treated as a scan:
  rendered to an image (PDFtoImage, 300 dpi) and OCRed. Images always go to OCR.
- OCR: Tesseract with `eng`, preprocessing with Leptonica (grayscale, deskew, optional binarization),
  switchable in `appsettings.json` under `Ocr`. Mean word confidence is saved per page.
- The page texts go to the LLM (Microsoft.Extensions.AI over the OpenAI SDK, JSON response, temperature 0).
  It returns invoice number, date, vendor, currency, total, tax and line items, each with page number and
  the exact quote from the text, plus a 2-3 sentence summary. Invalid JSON is asked for once more.
- Checks, each failed one is a review reason:
  - the quote is found on the given page (fuzzy match, similarity >= 0.85, so small OCR errors are ok);
  - the value matches its quote (amounts and dates are parsed, `1.446,00` and `1,446.00` both work);
    for line items the amount may also be elsewhere on the page, because OCR often reads the amount
    column separately from its row;
  - line items + tax = total (1 cent tolerance);
  - OCR confidence of the pages used is >= 0.75;
  - missing fields.
- No reasons: `Done`. Otherwise `NeedsReview`.
- On error the document goes back to `Uploaded` and is retried after a pause (20 s, 40 s), after 3 attempts
  it is `Failed` with the error message. The pause is there for LLM rate limits.
- `GET /documents/{id}` returns status, error and pages (text, source, OCR confidence). `GET /documents?status=...` lists documents.
- `GET /documents/{id}/result` returns the extracted fields, summary and review reasons.
- `POST /documents/{id}/review` (only for `NeedsReview`): optional corrections of the top-level fields,
  sets the status to `Done`. Corrected fields are marked `corrected: true`.

Nothing the LLM returns is trusted as is: every value is checked against the text the app extracted itself.
Logs contain ids, statuses and error messages, never document text or extracted values.

## Samples

`tools/make_samples.py` generates 10 fake invoices into `samples/`: a normal PDF, a "scanned" version
(rotated, blurred, noise; half as image-only PDF, half as JPG) and `expected.json` with the correct values.

```
pip install reportlab pillow
python tools/make_samples.py
```

## OCR preprocessing comparison

Uploaded all 10 scans and counted how many expected values (invoice number, date, vendor, tax, total,
line amounts; 87 in total) appear verbatim in the OCR text:

| Preprocessing | Found | Mean confidence |
|---|---|---|
| none | 80/87 | 0.837 |
| grayscale | 80/87 | 0.837 |
| grayscale + deskew | 85/87 | 0.854 |
| grayscale + binarize | 78/87 | 0.844 |
| grayscale + deskew + binarize | 77/87 | 0.851 |

The text-layer PDFs: 87/87. Deskew helps, binarization (Otsu) hurts: it loses commas and dots in amounts
after the blur, Tesseract's own thresholding works better here. Default is grayscale + deskew.
The two remaining misses are "Bürotechnik" (umlaut with the `eng` model).
Note that confidence was higher with binarization even though more values were wrong.

## Evaluation

`python tools/evaluate.py` (app must be running with a key) uploads all 20 samples and compares the
result with `expected.json`. 7 fields per invoice (line items count as one), model `gemini-3.5-flash`.

Run 1, all 20 files, before the line-item fix:

| | Field accuracy | Needs review | Wrong, not flagged | False alarms | Failed |
|---|---|---|---|---|---|
| pdf | 70/70 (100%) | 0/10 | 0 | 0 | 0 |
| scan | 68/70 (97%) | 4/10 | 1 | 3 | 0 |

The 3 false alarms were all "line item amount does not match the quote": Tesseract had put the amount
column below the table. That led to the fallback to the page text described above.

Run 2, after the fix: only 14 of 20 files were processed, the other 6 failed with 429. The free Gemini tier
allows 20 requests per day per model, and run 1 had used it up. On the 14 processed files (invoices 1-7,
pdf and scan): all 7 PDFs correct and `Done`; the scans that were false alarms in run 1 were `Done` with
correct values; 1 wrong value not flagged (vendor, see below). A full run after the fix has not been done yet.

Both "wrong, not flagged" cases are the vendor "Kessler Bürotechnik GmbH": OCR read it as "BRrotechnik",
the LLM copied it, and the quote matches the OCR text, so every check passes. The checks compare against the
extracted text, not the image, so an OCR error inside a word is not caught.

20 samples is very little and they are generated, these numbers only show that the pipeline works
end to end, not how good it is on real invoices.

## Known limitations

- If the app crashes (not a normal shutdown) while processing, the document stays in `Processing`. There is no timeout that picks it up again.
- File type is checked by extension only.
- Only the `eng` language model; non-English characters get misread.
- Tested on Windows only. Tesseract and PDFtoImage use native libraries; on Linux they need extra system packages.
- Processing needs the LLM: without a key or over quota, documents end as `Failed` (no partial result with only text).
- An OCR error that the LLM copies (wrong letters in a name) passes all checks, see Evaluation.
- Review corrections cover only the top-level fields, not line items.
- One worker, documents are processed one by one; a retry pause also pauses the queue.
- No auth.
