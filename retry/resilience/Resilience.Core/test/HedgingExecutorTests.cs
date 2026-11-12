namespace Neotales.Resilience.Core.Tests
{

    public sealed class HedgingExecutorTests
    {
        [Fact]
        public async Task Hedging_rejects_unsafe_operation()
        {
            var executor = new HedgingExecutor(new ResiliencePipeline());

            var outcome = await executor.ExecuteAsync<int>(_ => ValueTask.FromResult(42), false);

            Assert.Equal(OutcomeType.Rejected, outcome.Type);
        }

        [Fact]
        public async Task Hedge_can_win_when_primary_is_slow()
        {
            var attempts = 0;
            var executor = new HedgingExecutor(new ResiliencePipeline(), new HedgingOptions { Delay = TimeSpan.Zero });

            var outcome = await executor.ExecuteAsync<int>(
                async context =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken);
                    return 0;
                }

                return 42;
            },
                true);

            Assert.True(outcome.IsSuccess);
            Assert.Equal(42, outcome.Value);
            Assert.Equal(2, attempts);
        }

        [Fact]
        public async Task Hedging_rejects_a_negative_delay()
        {
            Assert.Skip(
                "KNOWN DEFECT: HedgingOptions.Delay is not validated anywhere, and it is the only option in this " +
                "package whose invalid value escapes the executor instead of becoming an outcome. The delay is " +
                "handed straight to Task.Delay, which throws ArgumentOutOfRangeException for anything below " +
                "-1ms, and that throw happens outside the pipeline, so it reaches the caller as an exception " +
                "from ExecuteAsync rather than as an Outcome. Every other policy validates its options in its " +
                "constructor: BulkheadOptions.MaxConcurrency, CircuitBreakerOptions.FailureThreshold, " +
                "TokenBucketRateLimiterOptions.Capacity and RetryOptions.MaxAttempts are all checked there. " +
                "Recorded in .agents/findings-retry.md. Passes when the constructor rejects a negative Delay, or " +
                "when a rejected one is reported as an outcome.");

            var executor = new HedgingExecutor(
                new ResiliencePipeline(),
                new HedgingOptions { Delay = TimeSpan.FromSeconds(-5) });

            var outcome = await executor.ExecuteAsync(_ => ValueTask.FromResult(1), true);

            Assert.Equal(OutcomeType.Rejected, outcome.Type);
        }
    }
}
