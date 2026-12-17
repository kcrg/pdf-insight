namespace Pdf.Insight.Api.Ai;

internal sealed class OpenRouterException(OpenRouterFailure failure) : Exception(failure.ToString())
{
    public OpenRouterFailure Failure { get; } = failure;
}

internal enum OpenRouterFailure
{
    DocumentTooLong,
    ApplicationRateLimitExceeded,
    ProviderBusy,
    Timeout,
    Unavailable,
    InvalidResult,
}
