using System.Net;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Pdf.Insight.Api.Ai;

namespace Pdf.Insight.Tests;

[TestFixture]
public sealed class OpenRouterClientTests
{
    private const string Model = "z-ai/glm-5.3:free";
    private const string ApiKey = "test-secret-key";
    private const string PageText = "Private document content";

    [Test]
    public void HttpError_LogsGenerationIdAndSelectedMetadataWithoutSensitiveData()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""
                {"id":"gen-body","error":{"code":400,"message":"Private document content",
                "metadata":{"provider_name":"Decart","error_type":"invalid_request","limit_source":"test-secret-key",
                "raw":{"prompt":"Private document content","Authorization":"Bearer test-secret-key"}}}}
                """),
        };
        response.Headers.Add("X-Generation-Id", "gen-123-test");
        response.Headers.Add("X-Request-Id", "test-secret-key");
        var entry = AssertFailure(response, OpenRouterFailure.Unavailable);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Properties["StatusCode"], Is.EqualTo(400));
            Assert.That(entry.Properties["Model"], Is.EqualTo(Model));
            Assert.That(entry.Properties["RequestId"], Is.EqualTo("gen-123-test"));
            Assert.That(entry.Properties["ProviderName"], Is.EqualTo("Decart"));
            Assert.That(entry.Properties["ProviderErrorCode"], Is.EqualTo(400));
            Assert.That(entry.Properties["ProviderErrorType"], Is.EqualTo("invalid_request"));
            Assert.That(entry.Properties["LimitSource"], Is.Null);
        });
    }

    [Test]
    public void InvalidErrorBody_StillLogsHttpStatusAndReturnsProviderBusy()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("<html>Private document content</html>"),
        };
        var entry = AssertFailure(response, OpenRouterFailure.ProviderBusy);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Properties["StatusCode"], Is.EqualTo(429));
            Assert.That(entry.Properties["RequestId"], Is.TypeOf<string>().And.Not.Empty);
            Assert.That(entry.Properties["ProviderName"], Is.Null);
        });
    }

    [Test]
    public void ErrorInSuccessfulHttpResponse_LogsBodyIdAndProviderCode()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                {"id":"gen-body","error":{"code":529,"metadata":{"provider_name":"Decart","error_type":"provider_overloaded"}}}
                """),
        };
        var entry = AssertFailure(response, OpenRouterFailure.ProviderBusy);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Properties["StatusCode"], Is.EqualTo(200));
            Assert.That(entry.Properties["RequestId"], Is.EqualTo("gen-body"));
            Assert.That(entry.Properties["ProviderErrorCode"], Is.EqualTo(529));
            Assert.That(entry.Properties["ProviderErrorType"], Is.EqualTo("provider_overloaded"));
        });
    }

    private static LogEntry AssertFailure(HttpResponseMessage response, OpenRouterFailure expected)
    {
        using var handler = new StubHandler(response);
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://example.test/") };
        var logger = new RecordingLogger();
        var router = new OpenRouterClient(client, new AiOptions { ApiKey = ApiKey, Model = Model },
            new OpenRouterBudget(TimeProvider.System), logger);

        var error = Assert.ThrowsAsync<OpenRouterException>(async () => await router.AnalyzeAsync(
            "private.pdf", [new(1, PageText)], 1, "client", CancellationToken.None));

        Assert.That(error!.Failure, Is.EqualTo(expected));
        Assert.That(handler.Calls, Is.EqualTo(1));
        var entry = logger.Entries.Single();
        Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(entry.Message, Does.Not.Contain(ApiKey).And.Not.Contain(PageText).And.Not.Contain("private.pdf"));
        return entry;
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(response);
        }
    }

    private sealed record LogEntry(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Properties);

    private sealed class RecordingLogger : ILogger<OpenRouterClient>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var properties = (IEnumerable<KeyValuePair<string, object?>>)state!;
            Entries.Add(new(logLevel, formatter(state, exception), properties.ToDictionary()));
        }
    }
}
