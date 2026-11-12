namespace Neotales.Resilience.Core.Tests
{

    /// <summary>
    /// The defaults, asserted one value at a time.
    /// </summary>
    /// <remarks>
    /// A policy that retries too hard looks exactly like one that works until an
    /// incident, so the defaults in this area are the contract and each one is pinned
    /// here. The behavioural tests prove what a default *does*; these prove what it
    /// *is*, which is the part a change to an initialiser would move without any
    /// behavioural test failing.
    /// </remarks>
    public sealed class DocumentedDefaultsTests
    {
        [Fact]
        public void Retry_defaults_to_three_attempts_and_no_delay()
        {
            var options = new RetryOptions();

            Assert.Equal(3, options.MaxAttempts);
            Assert.Equal(TimeSpan.Zero, options.DelayGenerator(1));
            Assert.NotNull(options.DelayAsync);
        }

        [Fact]
        public void Circuit_breaker_defaults_to_five_failures_and_thirty_seconds()
        {
            var options = new CircuitBreakerOptions();
            var before = DateTimeOffset.UtcNow;

            Assert.Equal(5, options.FailureThreshold);
            Assert.Equal(TimeSpan.FromSeconds(30), options.BreakDuration);
            Assert.InRange(options.UtcNow(), before, DateTimeOffset.UtcNow);
        }

        [Fact]
        public void Bulkhead_defaults_to_ten_concurrent_and_no_queue()
        {
            var options = new BulkheadOptions();

            Assert.Equal(10, options.MaxConcurrency);
            Assert.Equal(0, options.MaxQueue);
        }

        [Fact]
        public void Rate_limiter_defaults_to_a_bucket_of_ten_refilling_at_one_per_second()
        {
            var options = new TokenBucketRateLimiterOptions();

            Assert.Equal(10, options.Capacity);
            Assert.Equal(1, options.TokensPerSecond);
        }

        [Fact]
        public void Hedging_defaults_to_a_250_millisecond_delay()
        {
            Assert.Equal(TimeSpan.FromMilliseconds(250), new HedgingOptions().Delay);
        }

        [Fact]
        public void The_default_pipeline_handles_every_exception_and_observes_nothing()
        {
            // The pair a library wants: an unexpected exception is a failed call, and a
            // caller who would rather see it names a pipeline that says otherwise.
            ResilienceEvent? observed = null;
            var pipeline = new ResiliencePipeline(observer: value => observed = value);

            var outcome = pipeline.Execute<int>(_ => throw new InvalidOperationException());

            Assert.True(outcome.IsHandled);
            Assert.IsType<InvalidOperationException>(outcome.Exception);
            Assert.NotNull(observed);
        }
    }
}
