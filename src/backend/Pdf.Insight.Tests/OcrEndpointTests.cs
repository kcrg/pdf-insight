using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using Pdf.Insight.Api;

namespace Pdf.Insight.Tests;

[TestFixture]
public sealed class OcrEndpointTests
{
    private const string MixedPdf = "ocr-mixed.pdf";
    private const string ScannedPdf = "ocr-scanned.pdf";
    private const string RecognizedText = "Syntetyczny skan. Zażółć gęślą jaźń. 125,50 zł.";
    private readonly ConcurrentQueue<JsonObject> ocrRequests = new();
    private readonly ConcurrentQueue<(int Status, string Body)> ocrResponses = new();
    private OpenRouterStub openRouter = null!;
    private WebApplication ollamaStub = null!;
    private TaskCompletionSource ocrStarted = null!;
    private TaskCompletionSource ocrCancelled = null!;
    private bool holdOcr;
    private string ocrContentType = null!;

    [OneTimeSetUp]
    public async Task StartProviders()
    {
        openRouter = await OpenRouterStub.StartAsync();
        ollamaStub = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:0"]).Build();
        ollamaStub.MapPost("/api/chat", RecognizeAsync);
        await ollamaStub.StartAsync();
    }

    [OneTimeTearDown]
    public async Task StopProviders()
    {
        await ollamaStub.DisposeAsync();
        await openRouter.DisposeAsync();
    }

    [SetUp]
    public void ResetProviders()
    {
        openRouter.Requests.Clear();
        ocrRequests.Clear();
        ocrResponses.Clear();
        ocrStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ocrCancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdOcr = false;
        ocrContentType = "application/json";
    }

    [Test]
    public async Task MixedPdf_ReplacesOnlyTheScanAndPreservesPageOrder()
    {
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);
        var result = await ReadSuccessAsync(response);

        var chat = ocrRequests.Single();
        var message = chat["messages"]!.AsArray().Single()!;
        var image = Convert.FromBase64String(message["images"]!.AsArray().Single()!.GetValue<string>());
        using var scope = Assert.EnterMultipleScope();
        Assert.That(result["document"]!["pages"]!.GetValue<int>(), Is.EqualTo(4));
        Assert.That(result.ContainsKey("warnings"), Is.False);
        Assert.That(chat["model"]!.GetValue<string>(), Is.EqualTo("glm-ocr:q8_0"));
        Assert.That(chat["stream"]!.GetValue<bool>(), Is.False);
        Assert.That(chat["keep_alive"]!.GetValue<string>(), Is.EqualTo("10m"));
        Assert.That(chat["options"]!["temperature"]!.GetValue<int>(), Is.Zero);
        Assert.That(chat["options"]!["num_predict"]!.GetValue<int>(), Is.EqualTo(4096));
        Assert.That(message["role"]!.GetValue<string>(), Is.EqualTo("user"));
        Assert.That(message["content"]!.GetValue<string>(), Is.EqualTo("Text Recognition:"));
        Assert.That(image[..8], Is.EqualTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(20, 4)), Is.EqualTo(2048));
        Assert.That(AnalysisText(), Is.EqualTo(
            $"[Page 1]\nOriginal text on page one stays.\n\n[Page 2]\n{RecognizedText}\n\n" +
            "[Page 3]\n\n\n[Page 4]\nOriginal text on page four stays.\n\n"));
    }

    [Test]
    public async Task ScannedPdf_RecognizesEachPageInOrder()
    {
        ocrResponses.Enqueue((200, Completion("Pierwszy skan.")));
        ocrResponses.Enqueue((200, Completion("Drugi skan.")));
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, ScannedPdf);
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(result["document"]!["pages"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(ocrRequests, Has.Count.EqualTo(2));
        Assert.That(AnalysisText(), Is.EqualTo("[Page 1]\nPierwszy skan.\n\n[Page 2]\nDrugi skan.\n\n"));
    }

    [Test]
    public async Task OllamaTagsUrl_UsesTheChatEndpoint()
    {
        await using var api = await StartApiAsync(true, "--Ocr:BaseUrl", ollamaStub.Urls.Single() + "/api/tags");
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);

        await ReadSuccessAsync(response);
        Assert.That(ocrRequests, Has.Count.EqualTo(1));
        Assert.That(AnalysisText(), Does.Contain(RecognizedText));
    }

    [Test]
    public async Task PrivateOllamaIp_StartsWithoutAnHttpOverride()
    {
        await using var api = await StartApiAsync(true, "--Ocr:BaseUrl", "http://192.168.2.125:11434/");
        using var client = CreateClient(api);
        using var response = await client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(ocrRequests, Is.Empty);
    }

    [Test]
    public async Task OcrDisabled_ReportsPartialMixedPdfWithOriginalPageCount()
    {
        await using var api = await StartApiAsync(false);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(result["document"]!["pages"]!.GetValue<int>(), Is.EqualTo(4));
        Assert.That(result["warnings"]!.AsArray().Single()!.GetValue<string>(), Is.EqualTo("partial_document"));
        Assert.That(ocrRequests, Is.Empty);
        Assert.That(AnalysisText(), Is.EqualTo(
            "[Page 1]\nOriginal text on page one stays.\n\n[Page 3]\n\n\n[Page 4]\nOriginal text on page four stays.\n\n"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ScannedBodyWithSelectableHeader_RecognizesOrWarns(bool enabled)
    {
        const string header = "Selectable header with a document reference.";
        ocrResponses.Enqueue((200, Completion($"{header}\n{RecognizedText}")));
        await using var api = await StartApiAsync(enabled);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, "ocr-header.pdf");
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(ocrRequests, Has.Count.EqualTo(enabled ? 1 : 0));
        Assert.That(result["warnings"]?.AsArray().Single()!.GetValue<string>(),
            Is.EqualTo(enabled ? null : "partial_document"));
        Assert.That(AnalysisText(), Is.EqualTo(
            enabled ? $"[Page 1]\n{header}\n{RecognizedText}\n\n" : $"[Page 1]\n{header}\n\n"));
    }

    [TestCase("ocr-tiled-scan.pdf", true)]
    [TestCase("ocr-tiled-scan.pdf", false)]
    [TestCase("ocr-rotated-tiles.pdf", true)]
    public async Task TiledScanWithSelectableFooter_RecognizesOrWarns(string fixture, bool enabled)
    {
        await using var api = await StartApiAsync(enabled);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, fixture);
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(ocrRequests, Has.Count.EqualTo(enabled ? 1 : 0));
        Assert.That(result["warnings"]?.AsArray().Single()!.GetValue<string>(),
            Is.EqualTo(enabled ? null : "partial_document"));
        Assert.That(AnalysisText(), Is.EqualTo(
            enabled ? $"[Page 1]\n{RecognizedText}\n\n" : "[Page 1]\nSelectable footer.\n\n"));
    }

    [Test]
    public async Task OverlappingImages_OnlyCountTheirSharedAreaOnce()
    {
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, "ocr-overlapping-images.pdf");
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(ocrRequests, Is.Empty);
        Assert.That(result.ContainsKey("warnings"), Is.False);
        Assert.That(AnalysisText(), Is.EqualTo("[Page 1]\nShort selectable note.\n\n"));
    }

    [Test]
    public async Task OcrDisabled_KeepsShortSelectableTextOverLargeRaster()
    {
        await using var api = await StartApiAsync(false);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, "ocr-short-text.pdf");
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(ocrRequests, Is.Empty);
        Assert.That(result["warnings"]?.AsArray().Single()!.GetValue<string>(), Is.EqualTo("partial_document"));
        Assert.That(AnalysisText(), Is.EqualTo("[Page 1]\nTotal 125 PLN\n\n"));
    }

    [Test]
    public async Task WhiteRaster_DoesNotCountAgainstTheOcrPageLimit()
    {
        ocrResponses.Enqueue((200, Completion("Pierwszy skan.")));
        ocrResponses.Enqueue((200, Completion("Drugi skan.")));
        await using var api = await StartApiAsync(true, "--Ocr:MaxPages", "2");
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, "ocr-with-blank.pdf");
        var result = await ReadSuccessAsync(response);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(result["document"]!["pages"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(result.ContainsKey("warnings"), Is.False);
        Assert.That(ocrRequests, Has.Count.EqualTo(2));
        Assert.That(AnalysisText(), Is.EqualTo(
            "[Page 1]\nPierwszy skan.\n\n[Page 2]\n\n\n[Page 3]\nDrugi skan.\n\n"));
    }

    [Test]
    public async Task InvalidOcrCharset_ReturnsOnlyOcrFailed()
    {
        ocrContentType = "application/json; charset=unsupported-ocr-test";
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);

        await AssertErrorAsync(response, HttpStatusCode.BadGateway, "ocr_failed");
        Assert.That(ocrRequests, Has.Count.EqualTo(1));
    }

    [TestCase(ScannedPdf, false)]
    [TestCase("ocr-blank-scan.pdf", true)]
    public async Task NoReadableText_SkipsProviders(string fixture, bool enabled)
    {
        await using var api = await StartApiAsync(enabled);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, fixture);

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "pdf_no_text");
        Assert.That(ocrRequests, Is.Empty);
    }

    [Test]
    public async Task TextPdf_DoesNotRequireTheRasterizerOrOllama()
    {
        await using var api = await StartApiAsync(true, "--Ocr:RasterizerPath", "missing-pdftoppm-test");
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, "ordered-text.pdf");

        await ReadSuccessAsync(response);
        Assert.That(ocrRequests, Is.Empty);
    }

    [TestCase(404, "{}", HttpStatusCode.BadGateway, "ocr_unavailable")]
    [TestCase(503, "{}", HttpStatusCode.BadGateway, "ocr_unavailable")]
    [TestCase(504, "{}", HttpStatusCode.GatewayTimeout, "analysis_timeout")]
    [TestCase(200, "{", HttpStatusCode.BadGateway, "ocr_failed")]
    [TestCase(200, "{\"done\":true,\"message\":{\"content\":\" \"}}", HttpStatusCode.BadGateway, "ocr_failed")]
    [TestCase(200, "{\"done\":true,\"done_reason\":\"length\",\"message\":{\"content\":\"truncated\"}}",
        HttpStatusCode.BadGateway, "ocr_failed")]
    public async Task OcrProviderFailure_StopsAnalysis(int status, string body, HttpStatusCode expected, string code)
    {
        ocrResponses.Enqueue((status, body));
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);

        await AssertErrorAsync(response, expected, code);
        Assert.That(ocrRequests, Has.Count.EqualTo(1));
    }

    [TestCase("--Ocr:MaxPages", "1")]
    [TestCase("--Ocr:MaxImageBytes", "24")]
    public async Task OcrLimit_StopsBeforeCallingOllama(string setting, string value)
    {
        await using var api = await StartApiAsync(true, setting, value);
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, ScannedPdf);

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "ocr_limit_exceeded");
        Assert.That(ocrRequests, Is.Empty);
    }

    [Test]
    public async Task PageTimeout_CancelsOcrAndStopsAnalysis()
    {
        holdOcr = true;
        await using var api = await StartApiAsync(true, "--Ocr:PageTimeoutSeconds", "5");
        using var client = CreateClient(api);
        using var response = await AnalyzeAsync(client, MixedPdf);

        await AssertErrorAsync(response, HttpStatusCode.GatewayTimeout, "analysis_timeout");
        await ocrCancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ClientCancellation_AbortsOcrAfterRejectingConcurrentRequest()
    {
        holdOcr = true;
        await using var api = await StartApiAsync();
        using var client = CreateClient(api);
        using var cancellation = new CancellationTokenSource();
        var request = AnalyzeAsync(client, MixedPdf, cancellation.Token);
        await ocrStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var concurrent = await AnalyzeAsync(client, MixedPdf);
        await AssertErrorAsync(concurrent, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");

        await cancellation.CancelAsync();
        Assert.That(async () => await request, Throws.InstanceOf<OperationCanceledException>());
        await ocrCancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(openRouter.Requests, Is.Empty);
    }

    private async Task<WebApplication> StartApiAsync(bool enabled = true, params string[] settings)
    {
        var rasterizer = Environment.GetEnvironmentVariable("PDF_INSIGHT_PDFTOPPM") ?? "pdftoppm";
        var api = ApiApplication.Build(openRouter.ApiArguments([
            "--urls", "http://127.0.0.1:0", "--Ocr:Enabled", enabled.ToString(),
            "--Ocr:BaseUrl", ollamaStub.Urls.Single(), "--Ocr:RasterizerPath", rasterizer, .. settings]));
        await api.StartAsync();
        return api;
    }

    private static HttpClient CreateClient(WebApplication api) => new() { BaseAddress = new Uri(api.Urls.Single()) };

    private static async Task<HttpResponseMessage> AnalyzeAsync(
        HttpClient client, string fixture, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fixture);
        using var form = new MultipartFormDataContent();
        using var file = new StreamContent(File.OpenRead(path));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fixture);
        return await client.PostAsync("/api/analyze", form, cancellationToken);
    }

    private static async Task<JsonObject> ReadSuccessAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return JsonNode.Parse(body)!.AsObject();
    }

    private async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var scope = Assert.EnterMultipleScope();
        Assert.That(response.StatusCode, Is.EqualTo(status), body);
        Assert.That(body, Is.EqualTo($"{{\"code\":\"{code}\"}}"));
        Assert.That(openRouter.Requests, Is.Empty);
    }

    private string AnalysisText() => openRouter.Requests.Single()["messages"]![1]!["content"]!
        .GetValue<string>().ReplaceLineEndings("\n");

    private async Task RecognizeAsync(HttpContext context)
    {
        var request = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        ocrRequests.Enqueue(request!.AsObject());
        ocrStarted.TrySetResult();
        if (holdOcr)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
            }
            catch (OperationCanceledException)
            {
                ocrCancelled.TrySetResult();
                return;
            }
        }

        var (status, body) = ocrResponses.TryDequeue(out var result) ? result : (200, Completion(RecognizedText));
        context.Response.StatusCode = status;
        context.Response.ContentType = ocrContentType;
        await context.Response.WriteAsync(body, context.RequestAborted);
    }

    private static string Completion(string text) => new JsonObject
    {
        ["done"] = true,
        ["done_reason"] = "stop",
        ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = text },
    }.ToJsonString();
}
