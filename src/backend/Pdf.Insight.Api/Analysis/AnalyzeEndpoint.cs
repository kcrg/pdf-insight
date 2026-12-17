using System.Buffers;
using System.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Pdf.Insight.Api.Ai;
using Pdf.Insight.Api.Contracts;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Api.Analysis;

internal static class AnalyzeEndpoint
{
    public const string Policy = "analyze";

    internal const int MaxFileBytes = 10_000_000;
    private const int MaxBodyBytes = MaxFileBytes + 64 * 1024;
    private const int MaxBoundaryLength = 70;
    private const int MaxFileNameLength = 255;

    public static string ClientKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        return (address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address)?.ToString() ?? "";
    }

    public static async Task<IResult> HandleAsync(
        HttpContext context,
        ExtractionOptions options,
        PdfOcr pdfOcr,
        OpenRouterClient ai,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var request = context.Request;
        if (request.ContentLength > MaxBodyBytes)
        {
            return FileTooLarge();
        }

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) ||
            !mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return InvalidRequest();
        }

        var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary);
        if (boundary.Length is 0 or > MaxBoundaryLength)
        {
            return InvalidRequest();
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } maxBodySize)
        {
            maxBodySize.MaxRequestBodySize = MaxBodyBytes;
        }

        using var pdf = new MemoryStream();
        string fileName;
        try
        {
            var reader = new MultipartReader(boundary.Value!, request.Body);
            var section = await reader.ReadNextSectionAsync(cancellationToken);
            if (section is null)
            {
                return FileRequired();
            }

            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                !disposition.IsFileDisposition() ||
                !HeaderUtilities.RemoveQuotes(disposition.Name).Equals("file", StringComparison.Ordinal))
            {
                return InvalidRequest();
            }

            var submittedName = new FileMultipartSection(section, disposition).FileName.AsSpan();
            var nameStart = submittedName.LastIndexOfAny('/', '\\') + 1;
            fileName = submittedName[nameStart..].Trim().ToString();
            if (fileName.Length is 0 or > MaxFileNameLength || fileName is "." or ".." || fileName.Any(char.IsControl))
            {
                return InvalidRequest();
            }

            if (!await CopyFileAsync(section.Body, pdf, cancellationToken))
            {
                return FileTooLarge();
            }

            if (await reader.ReadNextSectionAsync(cancellationToken) is not null)
            {
                return InvalidRequest();
            }
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return FileTooLarge();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return InvalidRequest();
        }

        if (pdf.Length == 0)
        {
            return FileRequired();
        }

        try
        {
            var document = await pdfOcr.ExtractAsync(
                new ArraySegment<byte>(pdf.GetBuffer(), 0, (int)pdf.Length),
                options.MaxPages, options.MaxTextCharacters, cancellationToken);
            var response = await ai.AnalyzeAsync(
                fileName, document.Pages, document.TotalPages, ClientKey(context), cancellationToken);
            if (document.IsPartial)
            {
                response = response with { Warnings = ["partial_document"] };
            }

            return TypedResults.Json(response, ApiJsonContext.Default.AnalysisResponse);
        }
        catch (OpenRouterException exception)
        {
            return exception.Failure switch
            {
                OpenRouterFailure.DocumentTooLong =>
                    ApiErrorResponse.Create("document_too_long", StatusCodes.Status422UnprocessableEntity),
                OpenRouterFailure.ApplicationRateLimitExceeded =>
                    ApiErrorResponse.Create("rate_limit_exceeded", StatusCodes.Status429TooManyRequests),
                OpenRouterFailure.ProviderBusy =>
                    ApiErrorResponse.Create("ai_provider_busy", StatusCodes.Status503ServiceUnavailable),
                OpenRouterFailure.Timeout =>
                    ApiErrorResponse.Create("analysis_timeout", StatusCodes.Status504GatewayTimeout),
                OpenRouterFailure.Unavailable =>
                    ApiErrorResponse.Create("ai_unavailable", StatusCodes.Status502BadGateway),
                OpenRouterFailure.InvalidResult =>
                    ApiErrorResponse.Create("invalid_ai_result", StatusCodes.Status502BadGateway),
                _ => throw new UnreachableException(),
            };
        }
        catch (PdfExtractionException exception)
        {
            return exception.Error switch
            {
                PdfExtractionError.InvalidPdf =>
                    ApiErrorResponse.Create("invalid_pdf", StatusCodes.Status400BadRequest),
                PdfExtractionError.PasswordRequired =>
                    ApiErrorResponse.Create("pdf_password_required", StatusCodes.Status422UnprocessableEntity),
                PdfExtractionError.NoText =>
                    ApiErrorResponse.Create("pdf_no_text", StatusCodes.Status422UnprocessableEntity),
                PdfExtractionError.DocumentTooLong =>
                    ApiErrorResponse.Create("document_too_long", StatusCodes.Status422UnprocessableEntity),
                PdfExtractionError.OcrUnavailable =>
                    ApiErrorResponse.Create("ocr_unavailable", StatusCodes.Status502BadGateway),
                PdfExtractionError.OcrFailed =>
                    ApiErrorResponse.Create("ocr_failed", StatusCodes.Status502BadGateway),
                PdfExtractionError.OcrLimitExceeded =>
                    ApiErrorResponse.Create("ocr_limit_exceeded", StatusCodes.Status422UnprocessableEntity),
                PdfExtractionError.OcrBusy =>
                    ApiErrorResponse.Create("rate_limit_exceeded", StatusCodes.Status429TooManyRequests),
                PdfExtractionError.OcrTimeout =>
                    ApiErrorResponse.Create("analysis_timeout", StatusCodes.Status504GatewayTimeout),
                _ => throw new UnreachableException(),
            };
        }
    }

    private static async Task<bool> CopyFileAsync(Stream source, MemoryStream target, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(32 * 1024);
        try
        {
            while (true)
            {
                var remainingBytes = MaxFileBytes - (int)target.Length;
                var bytesToRead = Math.Min(remainingBytes + 1, buffer.Length);
                var bytesRead = await source.ReadAsync(buffer.AsMemory(0, bytesToRead), cancellationToken);
                if (bytesRead == 0)
                {
                    return true;
                }

                if (bytesRead > remainingBytes)
                {
                    return false;
                }

                target.Write(buffer.AsSpan(0, bytesRead));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static IResult FileTooLarge() =>
        ApiErrorResponse.Create("file_too_large", StatusCodes.Status413PayloadTooLarge);

    private static IResult FileRequired() =>
        ApiErrorResponse.Create("file_required", StatusCodes.Status400BadRequest);

    private static IResult InvalidRequest() =>
        ApiErrorResponse.Create("invalid_request", StatusCodes.Status400BadRequest);
}
