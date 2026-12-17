using System.Buffers.Binary;
using System.ComponentModel;
using System.Globalization;
using StbImageNext;
using StbImageNext.Decoders;

namespace Pdf.Insight.Api.Pdf;

internal static class PopplerRasterizer
{
    public static async Task<ReadOnlyMemory<byte>> RenderAsync(
        ReadOnlyMemory<byte> pdf,
        PdfPageText page,
        OcrOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var side = page.OcrLongSidePoints.GetValueOrDefault();
        if (!double.IsFinite(side) || side <= 0)
        {
            throw new PdfExtractionException(PdfExtractionError.OcrFailed);
        }

        var scale = Math.Clamp(Math.Ceiling(side * options.Dpi / 72), 1, options.MaxImageSide);
        var pageNumber = page.Number.ToString(CultureInfo.InvariantCulture);
        var startInfo = PdfProcess.CreateStartInfo(options.RasterizerPath);
        foreach (var argument in new[]
        {
            "-f", pageNumber, "-l", pageNumber, "-singlefile", "-cropbox",
            "-scale-to", ((int)scale).ToString(CultureInfo.InvariantCulture), "-png", "-",
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            var (exitCode, image) = await PdfProcess.RunAsync(
                startInfo, pdf, options.MaxImageBytes, PdfExtractionError.OcrLimitExceeded, cancellationToken);
            if (exitCode != 0)
            {
                throw new PdfExtractionException(PdfExtractionError.OcrFailed);
            }

            ValidatePng(image.AsSpan(), options.MaxImageSide);
            using var png = new MemoryStream(image.Array!, image.Offset, image.Count, writable: false);
            var pixels = PngDecoder.Decode(png, ColorComponents.Grey);
            cancellationToken.ThrowIfCancellationRequested();
            return pixels.Data.AsSpan().ContainsAnyExcept(byte.MaxValue) ? image.AsMemory() : default;
        }
        catch (Win32Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new PdfExtractionException(PdfExtractionError.OcrUnavailable);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new PdfExtractionException(PdfExtractionError.OcrFailed);
        }
    }

    private static void ValidatePng(ReadOnlySpan<byte> image, int maxSide)
    {
        ReadOnlySpan<byte> pngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (image.Length < 24 || !image.StartsWith(pngSignature) || !image[12..16].SequenceEqual("IHDR"u8))
        {
            throw new PdfExtractionException(PdfExtractionError.OcrFailed);
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(image[16..20]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(image[20..24]);
        if (width == 0 || height == 0 || width > maxSide || height > maxSide)
        {
            throw new PdfExtractionException(PdfExtractionError.OcrLimitExceeded);
        }
    }
}
