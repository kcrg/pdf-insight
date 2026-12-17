using NUnit.Framework;
using Pdf.Insight.Api.Ai;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Tests;

public sealed class DocumentChunksTests
{
    [Test]
    public void WholePagesStayTogetherInTheirOriginalOrder()
    {
        PdfPageText[] pages = [new(1, "First page"), new(2, "Second page"), new(3, "")];

        var chunks = DocumentChunks.Split(pages, 36, 3, CancellationToken.None);

        Assert.That(chunks, Is.EqualTo(new[] { "[Page 1]\nFirst page\n\n", "[Page 2]\nSecond page\n\n[Page 3]\n\n\n" }));
    }

    [Test]
    public void OversizePagePrefersParagraphsAndPreservesUnicodeAndWhitespace()
    {
        const string page = "First paragraph.\r\n\r\nIndividual exceptionallylong🧾tokenwithoutspaces.\nLast note.";
        const string heading = "[Page 1]\n";

        var chunks = DocumentChunks.Split([new(1, page)], 37, 6, CancellationToken.None);
        var slices = chunks.Select(chunk => chunk[heading.Length..^2]).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(slices[0], Is.EqualTo("First paragraph.\r\n\r\n"));
            Assert.That(string.Concat(slices), Is.EqualTo(page));
            Assert.That(chunks.All(chunk => chunk.Length <= 37), Is.True);
            Assert.That(slices.All(slice => !char.IsLowSurrogate(slice[0]) && !char.IsHighSurrogate(slice[^1])), Is.True);
        });
    }
}
