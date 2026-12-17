namespace Pdf.Insight.Api.Ai;

internal sealed class AiOptions
{
    private const string FreeRouterModel = "openrouter/free";

    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1/";

    public string Model { get; set; } = FreeRouterModel;

    public string ApiKey { get; set; } = "";

    public int TimeoutSeconds { get; set; } = 25;

    public int MaxInputCharacters { get; set; } = 60_000;

    public int MaxChunks { get; set; } = 4;

    public int MaxCompletionTokens { get; set; } = 8_192;

    public Uri Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var address) ||
            (address.Scheme != Uri.UriSchemeHttps && (address.Scheme != Uri.UriSchemeHttp || !address.IsLoopback)) ||
            address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
        {
            throw new InvalidOperationException("Ai:BaseUrl must be an HTTPS API base URL or a loopback HTTP URL.");
        }

        if (Model != FreeRouterModel &&
            (string.IsNullOrEmpty(Model) || !Model.EndsWith(":free", StringComparison.Ordinal) || !Model.Contains('/') ||
             Model.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('/' or '-' or '_' or '.' or ':')) ||
             Model.AsSpan().Count(':') != 1))
        {
            throw new InvalidOperationException("Ai:Model must be openrouter/free or an OpenRouter model with the :free suffix.");
        }

        if (string.IsNullOrWhiteSpace(ApiKey) || ApiKey.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw new InvalidOperationException("Set Ai:ApiKey in the backend environment.");
        }

        if (TimeoutSeconds is < 1 or > 600 || MaxInputCharacters <= 0 || MaxCompletionTokens <= 0)
        {
            throw new InvalidOperationException("Ai limits must be positive, with the timeout between 1 and 600 seconds.");
        }

        if (MaxChunks is < 1 or > 9)
        {
            throw new InvalidOperationException("Ai:MaxChunks must be between 1 and 9.");
        }

        return new Uri(address.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
    }
}
