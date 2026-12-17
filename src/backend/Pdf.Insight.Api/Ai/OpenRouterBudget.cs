namespace Pdf.Insight.Api.Ai;

internal sealed class OpenRouterBudget(TimeProvider timeProvider)
{
    private readonly Lock sync = new();
    private const int GlobalPerMinute = 20;
    private const int GlobalPerDay = 50;
    private const int ClientPerMinute = 15;
    private const int ClientPerDay = 35;
    private readonly Queue<(long Timestamp, string Client)> attempts = new();

    public bool TryAcquire(string client, int requiredAttempts = 1)
    {
        lock (sync)
        {
            var now = timeProvider.GetTimestamp();
            while (attempts.TryPeek(out var oldest) && timeProvider.GetElapsedTime(oldest.Timestamp, now) >= TimeSpan.FromDays(1))
            {
                attempts.Dequeue();
            }

            var minuteStart = TimeSpan.FromMinutes(1);
            if (attempts.Count + requiredAttempts > GlobalPerDay ||
                attempts.Count(attempt => timeProvider.GetElapsedTime(attempt.Timestamp, now) < minuteStart)
                    + requiredAttempts > GlobalPerMinute ||
                attempts.Count(attempt => attempt.Client == client) + requiredAttempts > ClientPerDay ||
                attempts.Count(attempt => attempt.Client == client &&
                    timeProvider.GetElapsedTime(attempt.Timestamp, now) < minuteStart) + requiredAttempts > ClientPerMinute)
            {
                return false;
            }

            attempts.Enqueue((now, client));
            return true;
        }
    }
}
