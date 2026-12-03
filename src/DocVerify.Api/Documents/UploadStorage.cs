namespace DocVerify.Api.Documents;

public class UploadStorage(IConfiguration config, IWebHostEnvironment env)
{
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
    };

    private string Root => Path.Combine(env.ContentRootPath, config["Storage:UploadsPath"] ?? "uploads");

    // returns null if the file type is not supported. content type is taken from the extension,
    // the one sent by the client is not trusted.
    public static string? GetContentType(string fileName) =>
        AllowedTypes.GetValueOrDefault(Path.GetExtension(fileName));

    public async Task<string> SaveAsync(Guid id, string fileName, Stream content, CancellationToken ct)
    {
        Directory.CreateDirectory(Root);
        var relativePath = id + Path.GetExtension(fileName).ToLowerInvariant();

        await using var file = File.Create(Path.Combine(Root, relativePath));
        await content.CopyToAsync(file, ct);
        return relativePath;
    }

    public string GetFullPath(string relativePath) => Path.Combine(Root, relativePath);
}
