using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using OllamaSharp.Models;
using OllamaSharp.Models.Chat;

namespace Pdf.Insight.Api.Pdf;

internal sealed class OllamaPageReader(HttpClient httpClient, OcrOptions options)
{
    public async Task<string> ReadAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken)
    {
        var request = new ChatRequest
        {
            Model = options.Model,
            Messages = [new Message(ChatRole.User, "Text Recognition:", [Convert.ToBase64String(png.Span)])],
            Stream = false,
            KeepAlive = options.KeepAlive,
            Options = new RequestOptions { Temperature = 0, NumPredict = options.MaxOutputTokens },
        };

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "api/chat", request, OllamaJsonContext.Default.ChatRequest, cancellationToken);
            if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
            {
                throw new PdfExtractionException(PdfExtractionError.OcrTimeout);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new PdfExtractionException(PdfExtractionError.OcrUnavailable);
            }

            var completed = await response.Content.ReadFromJsonAsync(
                OllamaJsonContext.Default.ChatDoneResponseStream, cancellationToken);
            if (completed is not { Done: true } || completed.DoneReason is not (null or "stop") ||
                string.IsNullOrWhiteSpace(completed.Message?.Content))
            {
                throw new PdfExtractionException(PdfExtractionError.OcrFailed);
            }

            return completed.Message.Content;
        }
        catch (HttpRequestException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new PdfExtractionException(PdfExtractionError.OcrUnavailable);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException { InnerException: ArgumentException })
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new PdfExtractionException(PdfExtractionError.OcrFailed);
        }
    }
}

[JsonSerializable(typeof(ChatRequest))]
[JsonSerializable(typeof(ChatDoneResponseStream))]
internal sealed partial class OllamaJsonContext : JsonSerializerContext;
