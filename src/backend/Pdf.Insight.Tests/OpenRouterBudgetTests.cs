using NUnit.Framework;
using Pdf.Insight.Api.Ai;

namespace Pdf.Insight.Tests;

public sealed class OpenRouterBudgetTests
{
    [Test]
    public void Budget_AdmitsAtMostTwentyInAMinuteAndFiftyInTwentyFourHours()
    {
        var clock = new TestClock();
        var budget = new OpenRouterBudget(clock);

        Acquire(20);
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.That(budget.TryAcquire("client-a"), Is.False);
        clock.Advance(TimeSpan.FromSeconds(1));
        Acquire(20);
        clock.Advance(TimeSpan.FromMinutes(1));
        Acquire(10);
        Assert.That(budget.TryAcquire("client-a"), Is.False);
        clock.Advance(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(58));
        Assert.That(budget.TryAcquire("client-a"), Is.True);

        void Acquire(int count)
        {
            for (var request = 0; request < count; request++)
            {
                Assert.That(budget.TryAcquire(request % 2 == 0 ? "client-a" : "client-b"), Is.True);
            }
        }
    }

    [TestCase("google/gemma-4-26b-a4b-it")]
    [TestCase("openrouter/auto")]
    [TestCase("openrouter/free:paid")]
    [TestCase("google/gemma-4-26b-a4b-it:paid:free")]
    public void Options_RejectModelsOutsideTheFreeAllowlist(string model)
    {
        var options = new AiOptions { ApiKey = "test-token", Model = model };

        Assert.That(() => options.Validate(), Throws.InvalidOperationException);
    }

    [TestCase("openrouter/free")]
    [TestCase("google/gemma-4-26b-a4b-it:free")]
    public void Options_AcceptTheFreeRouterAndFreeVariants(string model)
    {
        var options = new AiOptions { ApiKey = "test-token", Model = model };

        Assert.That(options.Validate(), Is.EqualTo(new Uri("https://openrouter.ai/api/v1/")));
    }

    [Test]
    public void FailedPreflightDoesNotConsumeAnAttempt()
    {
        var budget = new OpenRouterBudget(new TestClock());
        for (var index = 0; index < 19; index++)
        {
            Assert.That(budget.TryAcquire(index % 2 == 0 ? "client-a" : "client-b"), Is.True);
        }

        Assert.That(budget.TryAcquire("client-a", requiredAttempts: 2), Is.False);
        Assert.That(budget.TryAcquire("client-a"), Is.True);
        Assert.That(budget.TryAcquire("client-b"), Is.False);
    }

    [Test]
    public void OneClientLeavesCapacityForOthersInBothWindows()
    {
        var clock = new TestClock();
        var budget = new OpenRouterBudget(clock);

        Acquire("client-a", 15);
        Assert.That(budget.TryAcquire("client-a"), Is.False);
        Acquire("client-b", 5);
        Assert.That(budget.TryAcquire("client-b"), Is.False);

        clock.Advance(TimeSpan.FromMinutes(1));
        Acquire("client-a", 15);
        clock.Advance(TimeSpan.FromMinutes(1));
        Acquire("client-a", 5);
        Assert.That(budget.TryAcquire("client-a"), Is.False);
        Acquire("client-b", 10);
        Assert.That(budget.TryAcquire("client-b"), Is.False);

        clock.Advance(TimeSpan.FromHours(24));
        Assert.That(budget.TryAcquire("client-a"), Is.True);

        void Acquire(string client, int count)
        {
            for (var index = 0; index < count; index++)
            {
                Assert.That(budget.TryAcquire(client), Is.True);
            }
        }
    }

    private sealed class TestClock : TimeProvider
    {
        private long timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => timestamp;

        public void Advance(TimeSpan duration) => timestamp += duration.Ticks;
    }
}
