# DocVerify

Small service for extracting data from invoices (PDFs and scans) with OCR and an LLM.
The main idea: every extracted value should be checkable against the original document,
and anything the system is not sure about goes to manual review.

Work in progress.

## Plan

- [x] Upload documents, store them, process in background
- [x] Text extraction from PDFs that have a text layer
- [ ] OCR for scanned pages (Tesseract)
- [ ] LLM extraction of fields + short summary
- [ ] Check LLM output against the document text, flag for review

## Run

Needs the .NET 10 SDK and Docker.

```
docker compose up -d
dotnet run --project src/DocVerify.Api
```

In Development the app applies EF migrations on startup. Example requests are in
`src/DocVerify.Api/DocVerify.Api.http`.

Tests: `dotnet test`

## What works

- `POST /documents` (multipart, field `file`): pdf, png or jpg. The file goes to `uploads/`, the document gets status `Uploaded`.
- A background worker polls the db, claims one document at a time (`FOR UPDATE SKIP LOCKED`), extracts text per page with PdfPig and saves the pages.
- On error the document goes back to `Uploaded` and is retried, after 3 attempts it is `Failed` with the error message.
- `GET /documents/{id}` returns status, error and pages. `GET /documents?status=...` lists documents.

## Known limitations

- Images (png/jpg) fail for now, OCR is not implemented yet.
- If the app crashes (not a normal shutdown) while processing, the document stays in `Processing`. There is no timeout that picks it up again.
- File type is checked by extension only.
- No auth.
