namespace Pdf.Insight.Api.Analysis;

internal sealed class ExtractionOptions
{
    public int MaxPages { get; set; } = 100;

    public int MaxTextCharacters { get; set; } = 1_000_000;

    public int MaxConcurrentRequests { get; set; } = 2;

    public int MaxConcurrentRequestsPerClient { get; set; } = 1;

    public string? TrustedProxy { get; set; }

    public int RequestTimeoutSeconds { get; set; } = 30;

    public void Validate()
    {
        if (MaxPages <= 0 || MaxTextCharacters <= 0 || MaxConcurrentRequests <= 0 ||
            MaxConcurrentRequestsPerClient <= 0 || RequestTimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Extraction limits must be positive.");
        }
    }
}
