using System.ClientModel;
using System.Text.Json.Serialization;
using DocVerify.Api.Ai;
using DocVerify.Api.Data;
using DocVerify.Api.Documents;
using DocVerify.Api.Ocr;
using DocVerify.Api.Processing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;

var builder = WebApplication.CreateBuilder(args);
// optional local overrides (e.g. Llm:ApiKey), gitignored. user-secrets work too.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.Configure<OcrOptions>(builder.Configuration.GetSection("Ocr"));
builder.Services.PostConfigure<OcrOptions>(o =>
    o.TessdataPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, o.TessdataPath)));

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.Configure<ValidationOptions>(builder.Configuration.GetSection("Validation"));

// created on first use, so the app starts without a key. documents then fail with this message.
builder.Services.AddSingleton<IChatClient>(sp =>
{
    var llm = sp.GetRequiredService<IOptions<LlmOptions>>().Value;
    if (string.IsNullOrWhiteSpace(llm.ApiKey))
        throw new InvalidOperationException("Llm:ApiKey is not set, see README (dotnet user-secrets)");

    var client = new ChatClient(llm.Model, new ApiKeyCredential(llm.ApiKey),
        new OpenAIClientOptions { Endpoint = new Uri(llm.Endpoint) });
    return client.AsIChatClient();
});
builder.Services.AddScoped<InvoiceExtractor>();
builder.Services.AddSingleton<InvoiceValidator>();

builder.Services.AddSingleton<UploadStorage>();
builder.Services.AddSingleton<PdfTextExtractor>();
builder.Services.AddSingleton<PdfPageRenderer>();
builder.Services.AddSingleton<TesseractOcr>();
builder.Services.AddScoped<DocumentProcessor>();
builder.Services.AddHostedService<ProcessingWorker>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // fine for a local project, in a real deployment migrations would be a separate step
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.MapGet("/health", () => Results.Ok("ok"));
app.MapDocumentEndpoints();

app.Run();
