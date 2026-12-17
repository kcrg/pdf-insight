using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace Pdf.Insight.Tests;

internal sealed class OpenRouterStub : IAsyncDisposable
{
    private readonly WebApplication app;

    private OpenRouterStub(WebApplication app)
    {
        this.app = app;
    }

    public ConcurrentQueue<JsonObject> Requests { get; } = new();

    public ConcurrentQueue<(int Status, string Body)> Responses { get; } = new();
    public ConcurrentQueue<string> ContentTypes { get; } = new();

    public static async Task<OpenRouterStub> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:0"]);
        var app = builder.Build();
        var stub = new OpenRouterStub(app);
        app.MapPost("/api/v1/chat/completions", stub.CompleteAsync);
        await app.StartAsync();
        return stub;
    }

    public string[] ApiArguments(params string[] settings) =>
        ["--Ai:ApiKey", "test-token", "--Ai:BaseUrl", app.Urls.Single() + "/api/v1", .. settings];

    public static JsonObject ValidModelOutput()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "analysis-response.json");
        var result = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var document = result["document"]!.AsObject();
        document.Remove("fileName");
        document.Remove("pages");
        return result;
    }

    public static string Completion(string content) => new JsonObject
    {
        ["id"] = "mock-id",
        ["choices"] = new JsonArray(new JsonObject
        {
            ["index"] = 0,
            ["finish_reason"] = "stop",
            ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content },
        }),
    }.ToJsonString();

    public ValueTask DisposeAsync() => app.DisposeAsync();

    private async Task CompleteAsync(HttpContext context)
    {
        Assert.That(context.Request.Headers.Authorization.ToString(), Is.EqualTo("Bearer test-token"));
        var request = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        Requests.Enqueue(request!.AsObject());
        var (status, body) = Responses.TryDequeue(out var result)
            ? result
            : (StatusCodes.Status200OK, Completion(ValidModelOutput().ToJsonString()));
        context.Response.StatusCode = status;
        context.Response.ContentType = ContentTypes.TryDequeue(out var contentType) ? contentType : "application/json";
        await context.Response.WriteAsync(body, context.RequestAborted);
    }
}
