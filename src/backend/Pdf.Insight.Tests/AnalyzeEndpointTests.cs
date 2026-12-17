using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using NUnit.Framework;
using Pdf.Insight.Api;
using Pdf.Insight.Api.Contracts;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Pdf.Insight.Tests;

[TestFixture]
public sealed class AnalyzeEndpointTests
{
    private const int FileLimit = 10_000_000;
    private const string AnalyzePath = "/api/analyze";
    private const string OrderedPdf = "ordered-text.pdf";
    private WebApplication app = null!;
    private HttpClient client = null!;
    private OpenRouterStub stub = null!;

    [OneTimeSetUp]
    public async Task StartOpenRouter() => stub = await OpenRouterStub.StartAsync();

    [OneTimeTearDown]
    public async Task StopOpenRouter() => await stub.DisposeAsync();

    [SetUp]
    public async Task StartApi()
    {
        stub.Requests.Clear();
        stub.Responses.Clear();
        stub.ContentTypes.Clear();
        app = ApiApplication.Build(stub.ApiArguments("--urls", "http://127.0.0.1:0"));
        await app.StartAsync();
        client = CreateClient(app);
    }

    [TearDown]
    public async Task StopApi()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    [TestCase("https://example.github.io", true)]
    [TestCase("https://example.github.io.other.test", false)]
    public async Task BrowserPreflight_AllowsOnlyTheConfiguredOrigin(string origin, bool allowed)
    {
        await using var corsApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Cors:AllowedOrigin", "https://example.github.io"));
        await corsApp.StartAsync();
        using var corsClient = CreateClient(corsApp);
        using var request = new HttpRequestMessage(HttpMethod.Options, AnalyzePath);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using var response = await corsClient.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        if (allowed)
        {
            Assert.That(response.Headers.GetValues("Access-Control-Allow-Origin").Single(), Is.EqualTo(origin));
            Assert.That(response.Headers.GetValues("Access-Control-Allow-Methods").Single(), Is.EqualTo("POST"));
        }
        else
        {
            Assert.That(response.Headers.Contains("Access-Control-Allow-Origin"), Is.False);
        }

        Assert.That(stub.Requests, Is.Empty);
    }

    [Test]
    public async Task ValidPdf_SendsOnlyPageTextAndReturnsValidatedAnalysisWithServerMetadata()
    {
        using var form = CreateUpload(ReadFixture(OrderedPdf), fileName: @"C:\folder\Łódź.bin");
        using var response = await client.PostAsync(AnalyzePath, form);

        var result = await ReadSuccessAsync(response);
        var providerRequest = stub.Requests.Single();
        var messages = providerRequest["messages"]!.AsArray();
        var system = messages[0]!["content"]!.GetValue<string>();
        var text = messages[1]!["content"]!.GetValue<string>().ReplaceLineEndings("\n");

        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(result.Document.FileName, Is.EqualTo("Łódź.bin"));
            Assert.That(result.Document.Pages, Is.EqualTo(3));
            Assert.That(result.Document.Type, Is.EqualTo(AnalysisDocumentType.Agreement));
            Assert.That(result.KeyPoints.Count, Is.EqualTo(3));
            Assert.That(providerRequest["model"]!.GetValue<string>(), Is.EqualTo("openrouter/free"));
            Assert.That(providerRequest["response_format"]!["type"]!.GetValue<string>(), Is.EqualTo("json_object"));
            Assert.That(providerRequest["max_completion_tokens"]!.GetValue<int>(), Is.EqualTo(8192));
            Assert.That(providerRequest.ContainsKey("reasoning"), Is.False);
            Assert.That(providerRequest.ContainsKey("stream"), Is.False);
            Assert.That(providerRequest["provider"]!["allow_fallbacks"]!.GetValue<bool>(), Is.False);
            Assert.That(providerRequest["provider"]!["require_parameters"]!.GetValue<bool>(), Is.True);
            Assert.That(providerRequest["provider"]!["max_price"]!["prompt"]!.GetValue<int>(), Is.Zero);
            Assert.That(providerRequest["provider"]!["max_price"]!["completion"]!.GetValue<int>(), Is.Zero);
            Assert.That(providerRequest["provider"]!["max_price"]!["request"]!.GetValue<int>(), Is.Zero);
            Assert.That(providerRequest.ContainsKey("models"), Is.False);
            Assert.That(messages[0]!["role"]!.GetValue<string>(), Is.EqualTo("system"));
            Assert.That(messages[1]!["role"]!.GetValue<string>(), Is.EqualTo("user"));
            Assert.That(system, Does.Contain("untrusted document text").And.Contain("\"additionalProperties\": false"));
            Assert.That(text, Is.EqualTo(
                "[Page 1]\nPierwsza strona: Zażółć gęślą jaźń.\nKwota 125,50 zł.\n\n[Page 2]\n\n\n[Page 3]\nTrzecia strona: Łódź i źródło.\n\n"));
            Assert.That(text, Does.Not.Contain("Łódź.bin"));
        });
    }

    [Test]
    public async Task TokenBudgetExhausted_IgnoresPartialResultAndAttemptsRepairOnce()
    {
        var exhausted = JsonNode.Parse(OpenRouterStub.Completion(OpenRouterStub.ValidModelOutput().ToJsonString()))!;
        var choice = exhausted["choices"]![0]!;
        choice["finish_reason"] = "length";
        choice["message"]!["reasoning"] = "Synthetic reasoning text.";
        stub.Responses.Enqueue((200, exhausted.ToJsonString()));
        stub.Responses.Enqueue((200, exhausted.ToJsonString()));

        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.BadGateway, "invalid_ai_result");
        Assert.That(stub.Requests.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task InvalidModelOutput_IsRepairedExactlyOnceBeforeReturningSuccess()
    {
        var invalid = OpenRouterStub.ValidModelOutput();
        invalid["document"]!["fileName"] = "untrusted.pdf";
        stub.Responses.Enqueue((200, OpenRouterStub.Completion(invalid.ToJsonString())));

        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);

        var result = await ReadSuccessAsync(response);
        var requests = stub.Requests.ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(result.Document.FileName, Is.EqualTo("document.pdf"));
            Assert.That(requests, Has.Length.EqualTo(2));
            Assert.That(requests[1]["messages"]![0]!["content"]!.GetValue<string>(), Does.Contain("Previous response rejected"));
            Assert.That(requests[1]["messages"]![0]!["content"]!.GetValue<string>(), Does.Not.Contain("untrusted.pdf"));
        });
    }

    [TestCase("missing-field")]
    [TestCase("duplicate-field")]
    [TestCase("null-list")]
    [TestCase("invalid-currency")]
    [TestCase("invalid-language")]
    [TestCase("invalid-date")]
    [TestCase("numeric-type")]
    [TestCase("one-sentence")]
    [TestCase("abbreviation-in-two-sentences")]
    [TestCase("short-key-points")]
    public async Task TwiceInvalidModelOutput_ReturnsOnlyErrorCode(string scenario)
    {
        var invalid = OpenRouterStub.ValidModelOutput();
        var document = invalid["document"]!;
        switch (scenario)
        {
            case "missing-field": invalid.Remove("keywords"); break;
            case "null-list": invalid["keywords"] = null; break;
            case "invalid-currency": invalid["amounts"]![0]!["currency"] = "XYZ"; break;
            case "invalid-language": document["language"] = "zz"; break;
            case "invalid-date": document["date"] = "2026-02-30"; break;
            case "numeric-type": document["type"] = 1; break;
            case "one-sentence": invalid["summary"] = "Umowa dotyczy serwisu."; break;
            case "abbreviation-in-two-sentences":
                invalid["summary"] = "W 2026 r. Jan Kowalski podpisał umowę. Wynagrodzenie wynosi 125 zł.";
                break;
            case "short-key-points": invalid["keyPoints"] = new JsonArray("Punkt pierwszy."); break;
        }

        var content = scenario == "duplicate-field"
            ? invalid.ToJsonString().Insert(1, "\"summary\":\"Duplicate property.\",")
            : invalid.ToJsonString();
        stub.Responses.Enqueue((200, OpenRouterStub.Completion(content)));
        stub.Responses.Enqueue((200, OpenRouterStub.Completion(content)));
        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.BadGateway, "invalid_ai_result");
        Assert.That(stub.Requests.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Summary_WithAnAbbreviationAndThreeCompleteSentences_IsAcceptedWithoutRepair()
    {
        const string summary = "W 2026 r. Jan Kowalski podpisał umowę. Wynagrodzenie wynosi 125 zł. Umowa obejmuje serwis.";
        var model = OpenRouterStub.ValidModelOutput();
        model["summary"] = summary;
        stub.Responses.Enqueue((200, OpenRouterStub.Completion(model.ToJsonString())));

        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);
        var result = await ReadSuccessAsync(response);

        Assert.That(result.Summary, Is.EqualTo(summary));
        Assert.That(stub.Requests, Has.Count.EqualTo(1));
    }

    [TestCase(429, HttpStatusCode.ServiceUnavailable, "ai_provider_busy")]
    [TestCase(529, HttpStatusCode.ServiceUnavailable, "ai_provider_busy")]
    [TestCase(503, HttpStatusCode.BadGateway, "ai_unavailable")]
    [TestCase(504, HttpStatusCode.GatewayTimeout, "analysis_timeout")]
    public async Task ProviderErrors_AreMappedWithoutRetryOrDetails(int upstream, HttpStatusCode status, string code)
    {
        stub.Responses.Enqueue((upstream, """{"error":{"message":"Private provider detail"}}"""));
        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, status, code);
        Assert.That(stub.Requests.Count, Is.EqualTo(1));
    }

    [TestCase("""{"error":{"code":429,"message":"Private provider detail"}}""")]
    [TestCase("""{"choices":[{"finish_reason":"error","error":{"code":529,"message":"Private provider detail"}}]}""")]
    public async Task ProviderCapacityErrorInSuccessfulHttpResponse_IsNotRetried(string body)
    {
        stub.Responses.Enqueue((200, body));
        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "ai_provider_busy");
        Assert.That(stub.Requests, Has.Count.EqualTo(1));
    }

    [TestCase("blank.pdf", HttpStatusCode.UnprocessableEntity, "pdf_no_text")]
    [TestCase("password-required.pdf", HttpStatusCode.UnprocessableEntity, "pdf_password_required")]
    public async Task PdfWithoutAnalyzableText_ReturnsStableError(string fixture, HttpStatusCode status, string code)
    {
        using var form = CreateUpload(ReadFixture(fixture));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, status, code);
    }

    [TestCase("", "file_required")]
    [TestCase("not a PDF", "invalid_pdf")]
    [TestCase("%PDF-1.4\n%%EOF\n", "invalid_pdf")]
    public async Task EmptyOrMalformedFile_IsRejected(string content, string code)
    {
        using var form = CreateUpload(System.Text.Encoding.ASCII.GetBytes(content));
        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, code);
    }

    [Test]
    public async Task MultipartWithNoParts_ReturnsFileRequired()
    {
        // The closing delimiter represents a multipart body without sections.
        using var request = new StringContent("--test-boundary--\r\n");
        request.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=test-boundary");
        using var response = await client.PostAsync(AnalyzePath, request);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "file_required");
    }

    [TestCase("second-file")]
    [TestCase("extra-field")]
    [TestCase("wrong-field")]
    public async Task UnexpectedMultipartParts_AreRejected(string scenario)
    {
        using var form = CreateUpload(ReadFixture(OrderedPdf), scenario == "wrong-field" ? "document" : "file");
        if (scenario == "second-file")
        {
            form.Add(new ByteArrayContent(ReadFixture(OrderedPdf)), "file", "other.pdf");
        }
        else if (scenario == "extra-field")
        {
            form.Add(new StringContent("extra"), "description");
        }

        using var response = await client.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "invalid_request");
    }

    [TestCase("application/pdf", "PDF")]
    [TestCase("multipart/form-data", "no boundary")]
    [TestCase("multipart/form-data; boundary=b", "--b\r\nmissing headers")]
    public async Task InvalidMultipart_ReturnsCodeWithoutDetails(string contentType, string content)
    {
        using var body = new StringContent(content);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        using var response = await client.PostAsync(AnalyzePath, body);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Test]
    public async Task ExactlyTenMillionBytes_AreAccepted()
    {
        using var form = CreateUpload(PadPdfToSize(ReadFixture(OrderedPdf), FileLimit));
        using var response = await client.PostAsync(AnalyzePath, form);

        var result = await ReadSuccessAsync(response);

        Assert.That(result.Document.Pages, Is.EqualTo(3));
    }

    [TestCase(1, false)]
    [TestCase(1, true)]
    [TestCase(64 * 1024 + 1, false)]
    public async Task OversizeRequests_ReturnOnlyTheSizeCode(int extraBytes, bool chunked)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AnalyzePath)
        {
            Content = CreateUpload(new byte[FileLimit + extraBytes]),
        };
        request.Headers.TransferEncodingChunked = chunked ? true : null;
        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "file_too_large");
    }

    [TestCase("MaxPages", "2")]
    [TestCase("MaxTextCharacters", "20")]
    public async Task ExtractionBeyondLimits_ReturnsDocumentTooLong(string option, string value)
    {
        await using var limitedApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", $"--Extraction:{option}", value));
        await limitedApp.StartAsync();
        using var limitedClient = CreateClient(limitedApp);
        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await limitedClient.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "document_too_long");
        Assert.That(stub.Requests, Is.Empty);
    }

    [Test]
    public async Task DocumentBeyondModelInputBudget_NeverCallsProvider()
    {
        await using var limitedApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Ai:MaxInputCharacters", "3000", "--Ai:MaxChunks", "1"));
        await limitedApp.StartAsync();
        using var limitedClient = CreateClient(limitedApp);
        using var form = CreateUpload(CreateLongPdf());
        using var response = await limitedClient.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "document_too_long");
        Assert.That(stub.Requests, Is.Empty);
    }

    [Test]
    public async Task LongPdf_SynthesizesAcrossAllChunksAndKeepsDistinctFactContexts()
    {
        var first = OpenRouterStub.ValidModelOutput();
        first["summary"] = "The first fragment describes service work.";
        first["keyPoints"] = new JsonArray("Service work is included.");
        var second = OpenRouterStub.ValidModelOutput();
        second["summary"] = "";
        second["keyPoints"] = new JsonArray();
        var otherAmount = second["amounts"]![0]!.DeepClone();
        otherAmount["context"] = "zaliczka";
        second["amounts"]!.AsArray().Add(otherAmount);
        var otherDate = second["dates"]![0]!.DeepClone();
        otherDate["context"] = "termin odbioru";
        second["dates"]!.AsArray().Add(otherDate);
        var synthesis = OpenRouterStub.ValidModelOutput();
        foreach (var field in new[] { "entities", "amounts", "dates", "keywords" })
        {
            synthesis.Remove(field);
        }

        foreach (var output in new[] { first, second, synthesis })
        {
            stub.Responses.Enqueue((200, OpenRouterStub.Completion(output.ToJsonString())));
        }

        await using var chunkApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Ai:MaxInputCharacters", "3000"));
        await chunkApp.StartAsync();
        using var chunkClient = CreateClient(chunkApp);
        using var form = CreateUpload(CreateLongPdf(), fileName: "long.pdf");
        using var response = await chunkClient.PostAsync(AnalyzePath, form);

        var result = await ReadSuccessAsync(response);
        var inputs = stub.Requests.Select(request => request["messages"]![1]!["content"]!.GetValue<string>()).ToArray();
        var schemas = stub.Requests.Select(request => request["messages"]![0]!["content"]!.GetValue<string>())
            .Select(prompt => JsonNode.Parse(prompt[(prompt.IndexOf("JSON Schema:\n", StringComparison.Ordinal) + "JSON Schema:\n".Length)..])!)
            .ToArray();
        Assert.That(inputs, Has.Length.EqualTo(3));
        var evidence = JsonNode.Parse(inputs[2])!.AsArray();
        Assert.Multiple(() =>
        {
            Assert.That(inputs[0], Does.StartWith("[Page 1]").And.Not.Contain("[Page 2]"));
            Assert.That(inputs[1], Does.StartWith("[Page 2]").And.Not.Contain("[Page 1]"));
            Assert.That(inputs.All(input => input.Length <= 3000), Is.True);
            Assert.That(schemas[0]["properties"]!["amounts"], Is.Not.Null);
            Assert.That(schemas[2]["properties"]!["amounts"], Is.Null);
            Assert.That(evidence, Has.Count.EqualTo(2));
            Assert.That(evidence[0]!["summary"]!.GetValue<string>(), Is.EqualTo("The first fragment describes service work."));
            Assert.That(evidence[1]!["amounts"]!.AsArray(), Has.Count.EqualTo(2));
            Assert.That(result.Document.FileName, Is.EqualTo("long.pdf"));
            Assert.That(result.Document.Pages, Is.EqualTo(2));
            Assert.That(result.Summary, Is.EqualTo(synthesis["summary"]!.GetValue<string>()));
            Assert.That(result.Amounts.Select(amount => amount.Context), Is.EqualTo(new[] { "wynagrodzenie", "zaliczka" }));
            Assert.That(result.Dates.Select(date => date.Context), Is.EqualTo(new[] { "termin płatności", "termin odbioru" }));
            Assert.That(result.Entities.Organizations, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task FailedLaterChunk_NeverReturnsEarlierPartialFacts()
    {
        stub.Responses.Enqueue((200, OpenRouterStub.Completion(OpenRouterStub.ValidModelOutput().ToJsonString())));
        stub.Responses.Enqueue((503, """{"error":{"code":503}}"""));
        await using var chunkApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Ai:MaxInputCharacters", "3000"));
        await chunkApp.StartAsync();
        using var chunkClient = CreateClient(chunkApp);
        using var form = CreateUpload(CreateLongPdf());
        using var response = await chunkClient.PostAsync(AnalyzePath, form);

        await AssertErrorAsync(response, HttpStatusCode.BadGateway, "ai_unavailable");
        Assert.That(stub.Requests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task RepairAttempt_ConsumesTheSameBudgetAsRegularRequests()
    {
        await using var budgetApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Extraction:TrustedProxy", "127.0.0.1"));
        await budgetApp.StartAsync();
        using var budgetClient = CreateClient(budgetApp);
        var pdf = ReadFixture(OrderedPdf);
        for (var index = 0; index < 19; index++)
        {
            using var success = await PostFromAsync(budgetClient, pdf, index % 2 == 0 ? "192.0.2.10" : "192.0.2.11");
            Assert.That(success.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        stub.Responses.Enqueue((200, OpenRouterStub.Completion("{}")));
        using var response = await PostFromAsync(budgetClient, pdf, "192.0.2.10");

        await AssertErrorAsync(response, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
        Assert.That(stub.Requests.Count, Is.EqualTo(20));
    }

    [TestCase(1)]
    [TestCase(2)]
    public async Task InvalidOpenRouterCharset_UsesTheSingleRepairAttempt(int invalidResponses)
    {
        for (var index = 0; index < invalidResponses; index++)
        {
            stub.ContentTypes.Enqueue("application/json; charset=unsupported-test-encoding");
        }

        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await client.PostAsync(AnalyzePath, form);
        if (invalidResponses == 1)
        {
            await ReadSuccessAsync(response);
        }
        else
        {
            await AssertErrorAsync(response, HttpStatusCode.BadGateway, "invalid_ai_result");
        }

        Assert.That(stub.Requests, Has.Count.EqualTo(2));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ActiveUpload_OnlyTrustsTheConfiguredProxyForTheClientLimit(bool trusted)
    {
        await using var limitedApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Extraction:TrustedProxy", trusted ? "127.0.0.1" : "192.0.2.20"));
        await limitedApp.StartAsync();
        using var limitedClient = CreateClient(limitedApp);
        using var connection = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await connection.ConnectAsync(limitedClient.BaseAddress!.Host, limitedClient.BaseAddress.Port, timeout.Token);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        await BeginUploadAsync(stream, reader, timeout.Token, "192.0.2.10");

        var pdf = ReadFixture(OrderedPdf);
        using var same = await PostFromAsync(limitedClient, pdf, "192.0.2.10", timeout.Token);
        await AssertErrorAsync(same, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
        using var other = await PostFromAsync(limitedClient, pdf, "192.0.2.11", timeout.Token);
        if (trusted)
        {
            await ReadSuccessAsync(other);
        }
        else
        {
            await AssertErrorAsync(other, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
        }
    }

    [Test]
    public async Task OpenRouterClientBudget_RejectsOneAddressAndAllowsAnother()
    {
        await using var budgetApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Extraction:TrustedProxy", "127.0.0.1"));
        await budgetApp.StartAsync();
        using var budgetClient = CreateClient(budgetApp);
        var pdf = ReadFixture(OrderedPdf);
        for (var index = 0; index < 15; index++)
        {
            using var success = await PostFromAsync(budgetClient, pdf, "192.0.2.10");
            Assert.That(success.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var exhausted = await PostFromAsync(budgetClient, pdf, "192.0.2.10");
        await AssertErrorAsync(exhausted, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
        using var other = await PostFromAsync(budgetClient, pdf, "192.0.2.11");
        await ReadSuccessAsync(other);
        Assert.That(stub.Requests, Has.Count.EqualTo(16));
    }

    [Test]
    public async Task ActiveUploadConsumesCapacity_AndNextUploadReceives429()
    {
        await using var limitedApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Extraction:MaxConcurrentRequests", "1"));
        await limitedApp.StartAsync();
        using var limitedClient = CreateClient(limitedApp);
        using var connection = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await connection.ConnectAsync(limitedClient.BaseAddress!.Host, limitedClient.BaseAddress.Port, timeout.Token);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        await BeginUploadAsync(stream, reader, timeout.Token);

        using var form = CreateUpload(ReadFixture(OrderedPdf));
        using var response = await limitedClient.PostAsync(AnalyzePath, form, timeout.Token);

        await AssertErrorAsync(response, HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
    }

    [Test]
    public async Task StalledUpload_ReturnsJsonTimeout()
    {
        await using var limitedApp = ApiApplication.Build(stub.ApiArguments(
            "--urls", "http://127.0.0.1:0", "--Extraction:RequestTimeoutSeconds", "1"));
        await limitedApp.StartAsync();
        var address = new Uri(limitedApp.Urls.Single());
        using var connection = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await connection.ConnectAsync(address.Host, address.Port, timeout.Token);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        await BeginUploadAsync(stream, reader, timeout.Token);

        var status = await reader.ReadLineAsync(timeout.Token);
        var headers = new List<string>();
        while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } header)
        {
            headers.Add(header);
        }

        var expected = """{"code":"analysis_timeout"}""";
        if (headers.Contains("Transfer-Encoding: chunked", StringComparer.OrdinalIgnoreCase))
        {
            Assert.That(await reader.ReadLineAsync(timeout.Token), Is.EqualTo(expected.Length.ToString("x")).IgnoreCase);
        }

        var characters = new char[expected.Length];
        var length = await reader.ReadBlockAsync(characters.AsMemory(), timeout.Token);
        Assert.Multiple(() =>
        {
            Assert.That(status, Does.StartWith("HTTP/1.1 504"));
            Assert.That(headers, Has.Some.StartWith("Content-Type: application/json"));
            Assert.That(new string(characters, 0, length), Is.EqualTo(expected));
        });
    }

    private static async Task BeginUploadAsync(
        Stream stream, StreamReader reader, CancellationToken cancellationToken, string? forwardedFor = null)
    {
        var headers = "POST /api/analyze HTTP/1.1\r\nHost: localhost\r\nExpect: 100-continue\r\n" +
            "Content-Type: multipart/form-data; boundary=b\r\nContent-Length: 1024\r\n";
        if (forwardedFor is not null)
        {
            headers += $"X-Forwarded-For: {forwardedFor}\r\n";
        }

        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(headers + "\r\n"), cancellationToken);
        Assert.That(await reader.ReadLineAsync(cancellationToken), Does.StartWith("HTTP/1.1 100"));
        Assert.That(await reader.ReadLineAsync(cancellationToken), Is.Empty);
    }

    private static async Task<HttpResponseMessage> PostFromAsync(
        HttpClient httpClient, byte[] pdf, string forwardedFor, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AnalyzePath) { Content = CreateUpload(pdf) };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private static HttpClient CreateClient(WebApplication application) =>
        new() { BaseAddress = new Uri(application.Urls.Single()), Timeout = TimeSpan.FromSeconds(15) };

    private static byte[] ReadFixture(string fileName) =>
        File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fileName));

    private static byte[] CreateLongPdf()
    {
        var document = new PdfDocumentBuilder();
        var font = document.AddStandard14Font(Standard14Font.Helvetica);
        for (var number = 1; number <= 2; number++)
        {
            var page = document.AddPage(PageSize.A4);
            for (var row = 1; row <= 22; row++)
            {
                var line = $"Page {number}, row {row}. The contract covers inspection, maintenance, transportation, equipment delivery and service dates.";
                page.AddText(line, 9, new PdfPoint(25, 800 - (row * 24)), font);
            }
        }

        return document.Build();
    }

    private static MultipartFormDataContent CreateUpload(byte[] bytes, string field = "file", string fileName = "document.pdf")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, field, fileName);
        return form;
    }

    private static byte[] PadPdfToSize(byte[] original, int size)
    {
        // Whitespace before startxref keeps the trailer and cross-reference offsets intact.
        var startXref = original.AsSpan().LastIndexOf("startxref"u8);
        var paddingLength = size - original.Length;
        var result = new byte[size];
        original.AsSpan(0, startXref).CopyTo(result);
        result.AsSpan(startXref, paddingLength).Fill((byte)' ');
        original.AsSpan(startXref).CopyTo(result.AsSpan(startXref + paddingLength));
        return result;
    }

    private static async Task<AnalysisResponse> ReadSuccessAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AnalysisResponse);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(status), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(body, Is.EqualTo($$"""{"code":"{{code}}"}"""));
        });
    }
}
