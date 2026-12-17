using System.Net;
using System.Text.RegularExpressions;

namespace Pdf.Insight.Api.Pdf;

internal sealed partial class OcrOptions
{
    public bool Enabled { get; set; }

    public string BaseUrl { get; set; } = "http://127.0.0.1:11434/";

    public bool? AllowPrivateHttp { get; set; }

    public string Model { get; set; } = "glm-ocr:q8_0";

    public string KeepAlive { get; set; } = "10m";

    public string RasterizerPath { get; set; } = "pdftoppm";

    public int Dpi { get; set; } = 180;

    public int MaxImageSide { get; set; } = 2048;

    public int MaxImageBytes { get; set; } = 8 * 1024 * 1024;

    public int MaxPages { get; set; } = 4;

    public int MaxConcurrentRequests { get; set; } = 1;

    public int PageTimeoutSeconds { get; set; } = 20;

    public int MaxOutputTokens { get; set; } = 4096;

    public Uri? Validate()
    {
        if (!Enabled)
        {
            return null;
        }

        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var address) ||
            (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) ||
            address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
        {
            throw new InvalidOperationException(
                "Ocr:BaseUrl must be an absolute HTTP or HTTPS URL without credentials, query parameters or a fragment.");
        }

        if (address.AbsolutePath.TrimEnd('/') is not ("" or "/api" or "/api/tags" or "/api/chat"))
        {
            throw new InvalidOperationException("Ocr:BaseUrl must point to the Ollama root, /api, /api/tags or /api/chat.");
        }

        IPAddress.TryParse(address.IdnHost.Trim('[', ']'), out var ip);
        if (ip is not null && !OllamaTransport.IsPrivate(ip))
        {
            throw new InvalidOperationException("Ocr:BaseUrl must target a private IP address or loopback.");
        }

        var isLoopback = ip is not null ? IPAddress.IsLoopback(ip) : address.IsLoopback;
        if (address.Scheme == Uri.UriSchemeHttp && !isLoopback && !(AllowPrivateHttp ?? (ip is not null)))
        {
            throw new InvalidOperationException(
                "Ocr:BaseUrl uses HTTP outside loopback. Use HTTPS, a private IP address with the default policy, " +
                "or set Ocr:AllowPrivateHttp=true for a hostname on a trusted private network.");
        }

        if (string.IsNullOrWhiteSpace(Model) || Model.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)) ||
            Model.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase) || Model.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(RasterizerPath) || KeepAlive.Length > 32 || !Duration().IsMatch(KeepAlive))
        {
            throw new InvalidOperationException("OCR requires a local model, a Poppler executable and a valid keep-alive duration.");
        }

        if (Dpi is < 72 or > 300 || MaxImageSide is < 128 or > 4096 || MaxImageBytes is < 24 or > 16 * 1024 * 1024 ||
            MaxPages is < 1 or > 100 || MaxConcurrentRequests <= 0 ||
            PageTimeoutSeconds is < 1 or > 600 || MaxOutputTokens is < 1 or > 16_384)
        {
            throw new InvalidOperationException("OCR limits are out of range.");
        }

        return new Uri(address.GetLeftPart(UriPartial.Authority) + "/", UriKind.Absolute);
    }

    [GeneratedRegex(@"\A(?:0|(?:[0-9]+(?:ms|s|m|h))+)\z")]
    private static partial Regex Duration();
}
