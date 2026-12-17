using System.Text.Json.Serialization;

namespace Pdf.Insight.Api.Contracts;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(AnalysisResponse))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
