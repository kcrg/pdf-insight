namespace Pdf.Insight.Api.Pdf;

internal sealed class PdfExtractionException(PdfExtractionError error) : Exception(error.ToString())
{
    public PdfExtractionError Error { get; } = error;
}

internal enum PdfExtractionError
{
    InvalidPdf,
    PasswordRequired,
    NoText,
    DocumentTooLong,
    OcrUnavailable,
    OcrFailed,
    OcrLimitExceeded,
    OcrBusy,
    OcrTimeout,
}
