using System.Text.Json.Serialization;

namespace Pdf.Insight.Api.Contracts;

public sealed record AnalysisResponse(
    AnalysisDocument Document,
    string Summary,
    IReadOnlyList<string> KeyPoints,
    AnalysisEntities Entities,
    IReadOnlyList<AnalysisAmount> Amounts,
    IReadOnlyList<AnalysisDate> Dates,
    IReadOnlyList<string> Keywords)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Warnings { get; init; }
}

public sealed record AnalysisDocument(
    string FileName,
    int Pages,
    string? Language,
    AnalysisDocumentType Type,
    string? Title,
    DateOnly? Date);

[JsonConverter(typeof(JsonStringEnumConverter<AnalysisDocumentType>))]
public enum AnalysisDocumentType
{
    [JsonStringEnumMemberName("faktura")]
    Invoice,

    [JsonStringEnumMemberName("umowa")]
    Agreement,

    [JsonStringEnumMemberName("oferta")]
    Offer,

    [JsonStringEnumMemberName("raport")]
    Report,

    [JsonStringEnumMemberName("inne")]
    Other,
}

public sealed record AnalysisEntities(IReadOnlyList<string> Organizations, IReadOnlyList<string> People);

public sealed record AnalysisAmount(decimal Value, string Currency, string Context);

public sealed record AnalysisDate(DateOnly Date, string Context);
