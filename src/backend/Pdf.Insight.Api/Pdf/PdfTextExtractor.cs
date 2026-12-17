using System.Globalization;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Geometry;

namespace Pdf.Insight.Api.Pdf;

internal static class PdfTextExtractor
{
    public static PdfPageText[] Extract(
        ArraySegment<byte> pdf, int maxPages, int maxTextCharacters)
    {
        try
        {
            using var input = new MemoryStream(pdf.Array!, pdf.Offset, pdf.Count, writable: false);
            using var document = PdfDocument.Open(input, new ParsingOptions { UseLenientParsing = false });
            if (document.NumberOfPages > maxPages)
            {
                throw DocumentTooLong();
            }

            var pages = new PdfPageText[document.NumberOfPages];
            var remainingCharacters = maxTextCharacters;
            for (var index = 0; index < pages.Length; index++)
            {
                var page = document.GetPage(index + 1);
                if (page.Letters.Count > remainingCharacters)
                {
                    throw DocumentTooLong();
                }

                var text = ContentOrderTextExtractor.GetText(page);
                if (text.Length > remainingCharacters)
                {
                    throw DocumentTooLong();
                }

                remainingCharacters -= text.Length;
                var scan = RequiresOcr(page, text);
                if (scan && IsMarginPageNumber(page, text))
                {
                    text = string.Empty;
                }

                pages[index] = new PdfPageText(page.Number, text, scan ? Math.Max(page.Width, page.Height) : null);
            }

            return pages;
        }
        catch (PdfDocumentEncryptedException)
        {
            throw new PdfExtractionException(PdfExtractionError.PasswordRequired);
        }
        catch (Exception exception) when (exception is
            PdfDocumentFormatException or IOException or InvalidDataException or NotSupportedException or
            ArgumentException or InvalidOperationException or IndexOutOfRangeException or OverflowException)
        {
            throw new PdfExtractionException(PdfExtractionError.InvalidPdf);
        }
    }

    private static bool RequiresOcr(Page page, string text)
    {
        if (page.NumberOfImages == 0)
        {
            return false;
        }

        if (!text.Any(char.IsLetterOrDigit))
        {
            return true;
        }

        var bounds = page.CropBox.Bounds.Normalise();
        const int minimumBodyCharacters = 24;
        const double minimumLineSeparation = 6;
        var bodyCharacters = 0;
        var firstBaseline = double.PositiveInfinity;
        var lastBaseline = double.NegativeInfinity;
        foreach (var letter in page.Letters)
        {
            if (!IsBodyLetter(letter, bounds))
            {
                continue;
            }

            var characters = letter.Value.Count(char.IsLetterOrDigit);
            if (characters == 0)
            {
                continue;
            }

            bodyCharacters += characters;
            firstBaseline = Math.Min(firstBaseline, letter.StartBaseLine.Y);
            lastBaseline = Math.Max(lastBaseline, letter.StartBaseLine.Y);
            if (bodyCharacters >= minimumBodyCharacters && lastBaseline - firstBaseline >= minimumLineSeparation)
            {
                return false;
            }
        }

        return HasSubstantialRaster(page, bounds);
    }

    private static bool HasSubstantialRaster(Page page, PdfRectangle bounds)
    {
        var requiredArea = bounds.Width * bounds.Height / 4;
        var images = page.GetImages()
            .Select(image => image.BoundingBox.Normalise())
            .Select(image => (
                Left: Math.Max(image.Left, bounds.Left),
                Right: Math.Min(image.Right, bounds.Right),
                Bottom: Math.Max(image.Bottom, bounds.Bottom),
                Top: Math.Min(image.Top, bounds.Top)))
            .Where(image => image.Left < image.Right && image.Bottom < image.Top)
            .OrderBy(image => image.Bottom)
            .ToArray();

        if (images.Any(image => (image.Right - image.Left) * (image.Top - image.Bottom) >= requiredArea))
        {
            return true;
        }

        if (images.Sum(image => (image.Right - image.Left) * (image.Top - image.Bottom)) < requiredArea)
        {
            return false;
        }

        // Count the union of the image bounds, with overlapping tiles counted once.
        var edges = images.Select(image => image.Left)
            .Concat(images.Select(image => image.Right)).Distinct().Order().ToArray();
        var area = 0d;
        for (var index = 1; index < edges.Length; index++)
        {
            var left = edges[index - 1];
            var right = edges[index];
            var coveredHeight = 0d;
            var coveredTop = double.NegativeInfinity;
            foreach (var image in images)
            {
                if (image.Left <= left && image.Right >= right && image.Top > coveredTop)
                {
                    coveredHeight += image.Top - Math.Max(image.Bottom, coveredTop);
                    coveredTop = image.Top;
                }
            }

            area += (right - left) * coveredHeight;
            if (area >= requiredArea)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMarginPageNumber(Page page, string text) =>
        text.AsSpan().Trim().SequenceEqual(page.Number.ToString(CultureInfo.InvariantCulture)) &&
        !page.Letters.Any(letter => IsBodyLetter(letter, page.CropBox.Bounds));

    private static bool IsBodyLetter(Letter letter, PdfRectangle bounds)
    {
        var margin = bounds.Height / 8;
        var baseline = letter.StartBaseLine.Y;
        return baseline >= bounds.Bottom + margin && baseline <= bounds.Top - margin;
    }

    private static PdfExtractionException DocumentTooLong() => new(PdfExtractionError.DocumentTooLong);
}
