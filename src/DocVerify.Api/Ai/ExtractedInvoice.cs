using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocVerify.Api.Ai;

public class ExtractedInvoice
{
    public ExtractedField? InvoiceNumber { get; set; }
    public ExtractedField? Date { get; set; }
    public ExtractedField? Vendor { get; set; }
    public ExtractedField? Currency { get; set; }
    public ExtractedField? Total { get; set; }
    public ExtractedField? Tax { get; set; }
    public List<ExtractedLineItem> LineItems { get; set; } = [];
    public string? Summary { get; set; }

    // names as they appear in the api (camelCase), used for review reasons and corrections
    public static readonly string[] FieldNames = ["invoiceNumber", "date", "vendor", "currency", "total", "tax"];

    public ExtractedField? GetField(string name) => name switch
    {
        "invoiceNumber" => InvoiceNumber,
        "date" => Date,
        "vendor" => Vendor,
        "currency" => Currency,
        "total" => Total,
        "tax" => Tax,
        _ => throw new ArgumentException($"unknown field {name}"),
    };

    public void SetField(string name, ExtractedField field)
    {
        switch (name)
        {
            case "invoiceNumber": InvoiceNumber = field; break;
            case "date": Date = field; break;
            case "vendor": Vendor = field; break;
            case "currency": Currency = field; break;
            case "total": Total = field; break;
            case "tax": Tax = field; break;
            default: throw new ArgumentException($"unknown field {name}");
        }
    }
}

public class ExtractedField
{
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? Value { get; set; }
    public int Page { get; set; }
    public string? Quote { get; set; }
    // set when a reviewer changed the value
    public bool Corrected { get; set; }
}

public class ExtractedLineItem
{
    public string? Description { get; set; }
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? Quantity { get; set; }
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? UnitPrice { get; set; }
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? Amount { get; set; }
    public int Page { get; set; }
    public string? Quote { get; set; }
}

// the prompt asks for strings, but models sometimes return 120.5 instead of "120.50".
// keep the raw number text instead of failing the whole response.
public class StringOrNumberConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new JsonException($"expected string or number, got {reader.TokenType}"),
        };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
