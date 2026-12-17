using System.Text.Json;
using System.Text.Json.Nodes;
using NUnit.Framework;
using Pdf.Insight.Api.Contracts;

namespace Pdf.Insight.Tests;

public sealed class AnalysisResponseTests
{
    [Test]
    public void ContractExample_RoundTripsIncludingNullsAndEmptyCollections()
    {
        var fixture = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "analysis-response.json");
        var json = File.ReadAllText(fixture);

        var result = JsonSerializer.Deserialize(json, ApiJsonContext.Default.AnalysisResponse);
        var actual = JsonSerializer.SerializeToNode(result, ApiJsonContext.Default.AnalysisResponse);

        Assert.That(JsonNode.DeepEquals(actual, JsonNode.Parse(json)), Is.True, actual?.ToJsonString());
    }
}
