namespace DocVerify.Api.Ai;

public class LlmOptions
{
    // any OpenAI compatible endpoint. default is Gemini's.
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string Model { get; set; } = "gemini-3.5-flash";
    // set with: dotnet user-secrets set "Llm:ApiKey" "..." --project src/DocVerify.Api
    public string? ApiKey { get; set; }
}
