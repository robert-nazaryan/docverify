using DocVerify.Api.Ai;
using DocVerify.Api.Documents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocVerify.Tests;

public class InvoiceExtractorTests
{
    private const string ValidJson = """
        {"invoice_number": {"value": "INV-1", "page": 1, "quote": "Invoice No: INV-1"},
         "total": {"value": 120.5, "page": 1, "quote": "Total: 120.50 EUR"},
         "line_items": [], "summary": "Test."}
        """;

    private static readonly List<DocumentPage> Pages = [new() { PageNumber = 1, Text = "Invoice No: INV-1" }];

    [Fact]
    public async Task ParsesJson_AndAcceptsNumbersAsValues()
    {
        var chat = new FakeChatClient(ValidJson);

        var invoice = await new InvoiceExtractor(chat, NullLogger<InvoiceExtractor>.Instance)
            .ExtractAsync(Pages, CancellationToken.None);

        Assert.Equal("INV-1", invoice!.InvoiceNumber!.Value);
        Assert.Equal("120.5", invoice.Total!.Value);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task InvalidJson_IsRetriedOnce()
    {
        var chat = new FakeChatClient("Sure! Here is the data: {invoice", "```json\n" + ValidJson + "\n```");

        var invoice = await new InvoiceExtractor(chat, NullLogger<InvoiceExtractor>.Instance)
            .ExtractAsync(Pages, CancellationToken.None);

        Assert.NotNull(invoice);
        Assert.Equal(2, chat.Calls);
        // the second request contains the bad answer and the complaint
        Assert.Contains(chat.LastMessages, m => m.Role == ChatRole.User && m.Text.Contains("not valid JSON"));
    }

    [Fact]
    public async Task InvalidJsonTwice_ReturnsNull()
    {
        var chat = new FakeChatClient("nope", "still nope");

        var invoice = await new InvoiceExtractor(chat, NullLogger<InvoiceExtractor>.Instance)
            .ExtractAsync(Pages, CancellationToken.None);

        Assert.Null(invoice);
        Assert.Equal(2, chat.Calls);
    }

    // returns the given answers in order
    private class FakeChatClient(params string[] answers) : IChatClient
    {
        public int Calls { get; private set; }
        public List<ChatMessage> LastMessages { get; private set; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            var answer = answers[Calls++];
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
