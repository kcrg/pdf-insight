namespace Pdf.Insight.Api.Pdf;

internal sealed record PdfPageText(int Number, string Text, double? OcrLongSidePoints = null);
