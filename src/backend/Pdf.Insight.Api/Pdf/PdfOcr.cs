using System.Threading.RateLimiting;

namespace Pdf.Insight.Api.Pdf;

internal sealed class PdfOcr(OcrOptions options, OllamaPageReader reader, ConcurrencyLimiter limiter)
{
    public async Task<ExtractedPdf> ExtractAsync(
        ArraySegment<byte> pdf,
        int maxPages,
        int maxTextCharacters,
        CancellationToken cancellationToken)
    {
        var pages = await PdfTextWorker.ExtractAsync(pdf.AsMemory(), maxPages, maxTextCharacters, cancellationToken);
        var scannedPages = pages.Count(page => page.OcrLongSidePoints is not null);
        if (options.Enabled && scannedPages > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var lease = limiter.AttemptAcquire();
            if (!lease.IsAcquired)
            {
                throw new PdfExtractionException(PdfExtractionError.OcrBusy);
            }

            if (scannedPages > options.MaxPages)
            {
                await CheckPageLimitAsync(pdf.AsMemory(), pages, cancellationToken);
            }

            var remainingCharacters = maxTextCharacters - pages
                .Where(page => page.OcrLongSidePoints is null)
                .Sum(page => page.Text.Length);
            if (remainingCharacters < 0)
            {
                throw new PdfExtractionException(PdfExtractionError.DocumentTooLong);
            }

            for (var index = 0; index < pages.Length; index++)
            {
                var page = pages[index];
                if (page.OcrLongSidePoints is null)
                {
                    continue;
                }

                var recognized = await ProcessPageAsync(pdf.AsMemory(), page, recognizeText: true, cancellationToken);
                if (recognized.Text.Length > remainingCharacters)
                {
                    throw new PdfExtractionException(PdfExtractionError.DocumentTooLong);
                }

                remainingCharacters -= recognized.Text.Length;
                pages[index] = recognized;
            }
        }

        var partial = !options.Enabled && scannedPages > 0;
        var usablePages = partial
            ? pages.Where(page => page.OcrLongSidePoints is null || !string.IsNullOrWhiteSpace(page.Text)).ToArray()
            : pages;
        if (usablePages.All(page => string.IsNullOrWhiteSpace(page.Text)))
        {
            throw new PdfExtractionException(PdfExtractionError.NoText);
        }

        return new ExtractedPdf(usablePages, pages.Length, partial);
    }

    private async Task CheckPageLimitAsync(
        ReadOnlyMemory<byte> pdf, PdfPageText[] pages, CancellationToken cancellationToken)
    {
        // Check the limit before inference, without retaining rasterized pages in memory.
        var remainingPages = options.MaxPages;
        for (var index = 0; index < pages.Length; index++)
        {
            var page = pages[index];
            if (page.OcrLongSidePoints is null)
            {
                continue;
            }

            var inspected = await ProcessPageAsync(pdf, page, recognizeText: false, cancellationToken);
            if (inspected.OcrLongSidePoints is not null && --remainingPages < 0)
            {
                throw new PdfExtractionException(PdfExtractionError.OcrLimitExceeded);
            }

            pages[index] = inspected;
        }
    }

    private async Task<PdfPageText> ProcessPageAsync(
        ReadOnlyMemory<byte> pdf,
        PdfPageText page,
        bool recognizeText,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.PageTimeoutSeconds));
        try
        {
            var png = await PopplerRasterizer.RenderAsync(pdf, page, options, timeout.Token);
            if (png.IsEmpty)
            {
                return page with { OcrLongSidePoints = null };
            }

            if (!recognizeText)
            {
                return page;
            }

            var text = await reader.ReadAsync(png, timeout.Token);
            return new PdfPageText(page.Number, text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PdfExtractionException(PdfExtractionError.OcrTimeout);
        }
    }
}

internal sealed record ExtractedPdf(PdfPageText[] Pages, int TotalPages, bool IsPartial);
