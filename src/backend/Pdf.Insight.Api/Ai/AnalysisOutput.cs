using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Pdf.Insight.Api.Contracts;

namespace Pdf.Insight.Api.Ai;

internal static partial class AnalysisOutput
{
    private const string AnalysisHeader = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["document", "summary", "keyPoints", "entities", "amounts", "dates", "keywords"],
          "properties": {
        """;

    private const string SynthesisHeader = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["document", "summary", "keyPoints"],
          "properties": {
        """;

    private const string DocumentFields = """
            "document": {
              "type": "object",
              "additionalProperties": false,
              "required": ["language", "type", "title", "date"],
              "properties": {
                "language": {"type": ["string", "null"], "pattern": "^[a-z]{2}$"},
                "type": {"enum": ["faktura", "umowa", "oferta", "raport", "inne"]},
                "title": {"type": ["string", "null"], "minLength": 1},
                "date": {"type": ["string", "null"], "format": "date"}
              }
            },
        """;

    private const string NarrativeFields = """
            "summary": {"type": "string", "minLength": 1},
            "keyPoints": {
              "type": "array", "minItems": 3, "maxItems": 7,
              "items": {"type": "string", "minLength": 1}
            }
        """;

    private const string FragmentNarrativeFields = """
            "summary": {"type": "string"},
            "keyPoints": {
              "type": "array", "maxItems": 7,
              "items": {"type": "string", "minLength": 1}
            }
        """;

    private const string FactFields = """
            "entities": {
              "type": "object",
              "additionalProperties": false,
              "required": ["organizations", "people"],
              "properties": {
                "organizations": {"type": "array", "items": {"type": "string", "minLength": 1}},
                "people": {"type": "array", "items": {"type": "string", "minLength": 1}}
              }
            },
            "amounts": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["value", "currency", "context"],
                "properties": {
                  "value": {"type": "number"},
                  "currency": {"type": "string", "pattern": "^[A-Z]{3}$"},
                  "context": {"type": "string", "minLength": 1}
                }
              }
            },
            "dates": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["date", "context"],
                "properties": {
                  "date": {"type": "string", "format": "date"},
                  "context": {"type": "string", "minLength": 1}
                }
              }
            },
            "keywords": {"type": "array", "items": {"type": "string", "minLength": 1}}
        """;

    public const string Schema = AnalysisHeader + DocumentFields + NarrativeFields + "," + FactFields + "}}";

    public const string FragmentSchema =
        AnalysisHeader + DocumentFields + FragmentNarrativeFields + "," + FactFields + "}}";

    public const string SynthesisSchema = SynthesisHeader + DocumentFields + NarrativeFields + "}}";

    public static (ModelAnalysis? Result, string? Issue) Read(string? content, bool fragment)
    {
        var (model, issue) = ReadJson(content, OpenRouterJsonContext.Default.ModelAnalysis);
        if (model is null)
        {
            return (null, issue);
        }

        var (narrative, narrativeIssue) = ValidateNarrative(model.Document, model.Summary, model.KeyPoints, fragment);
        if (narrative is null)
        {
            return (null, narrativeIssue);
        }

        var organizations = Clean(model.Entities.Organizations);
        var people = Clean(model.Entities.People);
        var keywords = Clean(model.Keywords);
        if (organizations is null || people is null || keywords is null)
        {
            return (null, "Every organization, person and keyword must be a non-empty string.");
        }

        if (model.Amounts.Any(amount => amount is null || !IsoCodes.Currencies.Contains(amount.Currency) ||
                string.IsNullOrWhiteSpace(amount.Context)) ||
            model.Dates.Any(date => date is null || string.IsNullOrWhiteSpace(date.Context)))
        {
            return (null, "Amounts require an ISO 4217 currency and context, and dates require a complete ISO date and context.");
        }

        return (model with
        {
            Document = narrative.Document,
            Summary = narrative.Summary,
            KeyPoints = narrative.KeyPoints,
            Entities = new AnalysisEntities(organizations, people),
            Amounts = model.Amounts.Select(amount => amount with { Context = amount.Context.Trim() }).ToArray(),
            Dates = model.Dates.Select(date => date with { Context = date.Context.Trim() }).ToArray(),
            Keywords = keywords,
        }, null);
    }

    public static (ModelNarrative? Result, string? Issue) ReadSynthesis(string? content)
    {
        var (model, issue) = ReadJson(content, OpenRouterJsonContext.Default.ModelNarrative);
        return model is null
            ? (null, issue)
            : ValidateNarrative(model.Document, model.Summary, model.KeyPoints, fragment: false);
    }

    public static AnalysisResponse ToResponse(string fileName, int pages, ModelAnalysis model)
    {
        var document = new AnalysisDocument(fileName, pages, model.Document.Language,
            ParseType(model.Document.Type)!.Value, model.Document.Title, model.Document.Date);
        return new AnalysisResponse(document, model.Summary, model.KeyPoints, model.Entities,
            model.Amounts, model.Dates, model.Keywords);
    }

    public static AnalysisResponse Merge(
        string fileName,
        int pages,
        ModelAnalysis[] fragments,
        ModelNarrative narrative)
    {
        var entities = new AnalysisEntities(
            fragments.SelectMany(fragment => fragment.Entities.Organizations).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            fragments.SelectMany(fragment => fragment.Entities.People).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var model = new ModelAnalysis(narrative.Document, narrative.Summary, narrative.KeyPoints, entities,
            fragments.SelectMany(fragment => fragment.Amounts).Distinct().ToArray(),
            fragments.SelectMany(fragment => fragment.Dates).Distinct().ToArray(),
            fragments.SelectMany(fragment => fragment.Keywords).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        return ToResponse(fileName, pages, model);
    }

    private static (T? Result, string? Issue) ReadJson<T>(string? content, JsonTypeInfo<T> typeInfo) where T : class
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return (null, "The completion had no usable JSON object.");
        }

        try
        {
            var model = JsonSerializer.Deserialize(content, typeInfo);
            return model is null ? (null, "A JSON object is required.") : (model, null);
        }
        catch (JsonException)
        {
            return (null, "The JSON was malformed or had missing, repeated, unknown or incorrectly typed fields.");
        }
    }

    private static (ModelNarrative? Result, string? Issue) ValidateNarrative(
        ModelDocument document,
        string summary,
        IReadOnlyList<string> keyPoints,
        bool fragment)
    {
        if (ParseType(document.Type) is null ||
            (document.Language is { } language && !IsoCodes.Languages.Contains(language)) ||
            (document.Title is { } title && string.IsNullOrWhiteSpace(title)))
        {
            return (null, "Document metadata must use the exact type enum, a valid ISO 639-1 code or null, and a title or null.");
        }

        summary = summary.Trim();
        if (!fragment && !HasValidSummary(summary))
        {
            return (null, "The summary must have three to five complete sentences with terminal punctuation. " +
                "Spell out abbreviations that make sentence boundaries ambiguous.");
        }

        var cleaned = Clean(keyPoints);
        if (keyPoints.Count > 7 || cleaned is null || (!fragment && cleaned.Length < 3))
        {
            return (null, fragment
                ? "Provide up to seven non-empty key points, or an empty array when the fragment contains none."
                : "Provide three to seven distinct, non-empty key points.");
        }

        return (new ModelNarrative(document with { Title = document.Title?.Trim() }, summary, cleaned), null);
    }

    private static AnalysisDocumentType? ParseType(string type) => type switch
    {
        "faktura" => AnalysisDocumentType.Invoice,
        "umowa" => AnalysisDocumentType.Agreement,
        "oferta" => AnalysisDocumentType.Offer,
        "raport" => AnalysisDocumentType.Report,
        "inne" => AnalysisDocumentType.Other,
        _ => null,
    };

    private static string[]? Clean(IReadOnlyList<string> values) =>
        values.Any(string.IsNullOrWhiteSpace)
            ? null
            : values.Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static bool HasValidSummary(string summary)
    {
        var start = 0;
        var definiteSentences = 0;
        var possibleSentences = 0;
        foreach (Match end in SentenceEnd().Matches(summary))
        {
            if (summary[start..end.Index].Any(char.IsLetterOrDigit))
            {
                possibleSentences++;
                var ambiguousPeriod = end.ValueSpan.SequenceEqual(".") &&
                    AbbreviationBeforePeriod().IsMatch(summary.AsSpan(0, end.Index)) &&
                    summary[(end.Index + end.Length)..].Any(char.IsLetterOrDigit);
                if (!ambiguousPeriod)
                {
                    definiteSentences++;
                }
            }

            start = end.Index + end.Length;
        }

        // A period can complete both a sentence and an abbreviation. Require the range to be valid either way.
        return definiteSentences >= 3 && possibleSentences <= 5 && !summary[start..].Any(char.IsLetterOrDigit);
    }

    [GeneratedRegex("""[!?。！？؟।॥]+|\.+(?=["'”’»)\]]*(?:$|\s+["'“‘«(\[]*[\p{Lu}\p{Lt}\p{Lo}\p{Nd}]))""")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex("""\b(?:\p{Lu}|(?i:r|nr|np|tj|tzn|art|ust|pkt|poz|im|godz|ul|św|sp|o\.o|m\.in|itd|itp|ww|ok|dr|prof|mgr|inż|mr|mrs|ms|st|inc|ltd|corp|co|no|vs|etc|e\.g|i\.e))\z""",
        RegexOptions.CultureInvariant)]
    private static partial Regex AbbreviationBeforePeriod();
}
