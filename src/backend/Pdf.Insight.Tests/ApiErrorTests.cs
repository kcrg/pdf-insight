using System.Text.Json;
using NUnit.Framework;
using Pdf.Insight.Api.Contracts;

namespace Pdf.Insight.Tests;

public sealed class ApiErrorTests
{
    [Test]
    public void Serialization_EmitsOnlyTheStableErrorCode()
    {
        var error = new ApiError("internal_error");

        var json = JsonSerializer.Serialize(error, ApiJsonContext.Default.ApiError);

        Assert.That(json, Is.EqualTo("""{"code":"internal_error"}"""));
    }
}
