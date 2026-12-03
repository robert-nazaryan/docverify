using System.Text.Json.Serialization;
using DocVerify.Api.Data;
using DocVerify.Api.Documents;
using DocVerify.Api.Processing;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<UploadStorage>();
builder.Services.AddSingleton<PdfTextExtractor>();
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
