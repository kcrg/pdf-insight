using System.Text.Json.Serialization;
using Pdf.Insight.Api.Contracts;

namespace Pdf.Insight.Api.Ai;

internal sealed record OpenRouterRequest(
    string Model,
    IReadOnlyList<OpenRouterMessage> Messages,
    [property: JsonPropertyName("response_format")] OpenRouterResponseFormat ResponseFormat,
    [property: JsonPropertyName("max_completion_tokens")] int MaxCompletionTokens,
    OpenRouterProvider Provider,
    OpenRouterReasoning Reasoning,
    bool Stream = false);

internal sealed record OpenRouterMessage(string Role, string Content);

internal sealed record OpenRouterResponseFormat(string Type = "json_object");

internal sealed record OpenRouterProvider(
    [property: JsonPropertyName("allow_fallbacks")] bool AllowFallbacks,
    [property: JsonPropertyName("require_parameters")] bool RequireParameters,
    [property: JsonPropertyName("max_price")] OpenRouterMaxPrice MaxPrice);

internal sealed record OpenRouterMaxPrice(decimal Prompt = 0, decimal Completion = 0, decimal Request = 0);

internal sealed record OpenRouterReasoning(bool Enabled = false);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed record OpenRouterCompletion(OpenRouterChoice?[]? Choices = null, OpenRouterError? Error = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed record OpenRouterError(int? Code = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed record OpenRouterChoice(
    [property: JsonPropertyName("finish_reason")] string? FinishReason = null,
    OpenRouterOutput? Message = null,
    OpenRouterError? Error = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed record OpenRouterOutput(string? Content = null, string? Refusal = null);

internal sealed record ModelAnalysis(
    ModelDocument Document,
    string Summary,
    IReadOnlyList<string> KeyPoints,
    AnalysisEntities Entities,
    IReadOnlyList<AnalysisAmount> Amounts,
    IReadOnlyList<AnalysisDate> Dates,
    IReadOnlyList<string> Keywords);

internal sealed record ModelDocument(string? Language, string Type, string? Title, DateOnly? Date);

internal sealed record ModelNarrative(ModelDocument Document, string Summary, IReadOnlyList<string> KeyPoints);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(OpenRouterRequest))]
[JsonSerializable(typeof(OpenRouterCompletion))]
[JsonSerializable(typeof(ModelAnalysis))]
[JsonSerializable(typeof(ModelAnalysis[]))]
[JsonSerializable(typeof(ModelNarrative))]
internal sealed partial class OpenRouterJsonContext : JsonSerializerContext;
