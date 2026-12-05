using System.Text;
using System.Text.Json;
using DocVerify.Api.Documents;
using Microsoft.Extensions.AI;

namespace DocVerify.Api.Ai;

public class InvoiceExtractor(IChatClient chat, ILogger<InvoiceExtractor> logger)
{
    // the llm answers in snake_case, it's what the prompt shows
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private const string SystemPrompt = """
        You extract data from invoices. The user sends the text of an invoice, split into pages.
        The text may come from OCR and contain recognition errors.

        Reply with one JSON object only, no markdown, in exactly this shape:
        {
          "invoice_number": {"value": "...", "page": 1, "quote": "..."},
          "date": {"value": "YYYY-MM-DD", "page": 1, "quote": "..."},
          "vendor": {"value": "...", "page": 1, "quote": "..."},
          "currency": {"value": "EUR", "page": 1, "quote": "..."},
          "total": {"value": "1234.50", "page": 1, "quote": "..."},
          "tax": {"value": "197.10", "page": 1, "quote": "..."},
          "line_items": [
            {"description": "...", "quantity": "2", "unit_price": "10.00", "amount": "20.00", "page": 1, "quote": "..."}
          ],
          "summary": "..."
        }

        Rules:
        - "quote" is copied character by character from the page text, including any OCR errors.
          Use the shortest piece of one line that contains the value. Never fix or reformat the quote.
        - "page" is the page number the quote is from.
        - Amounts: plain decimal with a dot, no thousands separators, no currency sign.
        - "date" is the invoice date as YYYY-MM-DD.
        - "currency" is the ISO 4217 code (EUR, USD, GBP, ...).
        - "tax" is the total tax amount, "total" is the final amount to pay.
        - If a field is not in the text, use null for that field. Do not guess.
        - "summary": 2-3 sentences about what the invoice is for, who issued it, and the total.
        """;

    // returns null if the model didn't return valid json twice in a row
    public async Task<ExtractedInvoice?> ExtractAsync(IReadOnlyList<DocumentPage> pages, CancellationToken ct)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, FormatPages(pages)),
        ];
        var options = new ChatOptions { ResponseFormat = ChatResponseFormat.Json, Temperature = 0 };

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var response = await chat.GetResponseAsync(messages, options, ct);

            if (TryParse(response.Text, out var invoice, out var error))
                return invoice;

            logger.LogWarning("LLM returned invalid JSON (attempt {Attempt}): {Error}", attempt, error);
            messages.AddRange(response.Messages);
            messages.Add(new ChatMessage(ChatRole.User,
                $"That was not valid JSON ({error}). Reply again with only the JSON object."));
        }

        return null;
    }

    public static bool TryParse(string text, out ExtractedInvoice? invoice, out string? error)
    {
        invoice = null;
        error = null;
        try
        {
            invoice = JsonSerializer.Deserialize<ExtractedInvoice>(StripCodeFence(text), JsonOptions);
            if (invoice is null)
                error = "empty response";
        }
        catch (JsonException ex)
        {
            error = ex.Message;
        }
        return invoice is not null;
    }

    // even in json mode some models wrap the answer in ```json ... ```
    private static string StripCodeFence(string text)
    {
        var t = text.Trim();
        if (!t.StartsWith("```"))
            return t;

        var firstNewLine = t.IndexOf('\n');
        var lastFence = t.LastIndexOf("```", StringComparison.Ordinal);
        return firstNewLine > 0 && lastFence > firstNewLine ? t[(firstNewLine + 1)..lastFence] : t;
    }

    private static string FormatPages(IReadOnlyList<DocumentPage> pages)
    {
        var sb = new StringBuilder();
        foreach (var page in pages)
        {
            sb.AppendLine($"=== Page {page.PageNumber} ===");
            sb.AppendLine(page.Text);
        }
        return sb.ToString();
    }
}
