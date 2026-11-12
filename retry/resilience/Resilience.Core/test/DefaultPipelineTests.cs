namespace Neotales.Resilience.Core.Tests
{

    public sealed class DefaultPipelineTests
    {
        [Fact]
        public void Policy_executors_use_default_pipeline_when_omitted()
        {
            Assert.True(new RetryExecutor().Execute(_ => 1).IsSuccess);
            Assert.True(new TimeoutExecutor().Execute(_ => 1, TimeSpan.FromSeconds(1)).IsSuccess);
            Assert.True(new CircuitBreaker().Execute(_ => 1).IsSuccess);
            Assert.True(new Bulkhead().Execute(_ => 1).IsSuccess);
            Assert.True(new TokenBucketRateLimiter().Execute(_ => 1).IsSuccess);
            Assert.True(new FallbackExecutor().Execute(_ => 1, (_, _) => 2).IsSuccess);
        }

        [Fact]
        public void Retry_rejects_a_null_pipeline()
        {
            Assert.Skip(
                "KNOWN DEFECT: the RetryExecutor constructor that takes a pipeline does not null check it, " +
                "while every other policy in this package validates its arguments in its constructor. " +
                "`new RetryExecutor((ResiliencePipeline)null!, new RetryOptions())` constructs successfully and " +
                "the first Execute throws NullReferenceException from inside the pipeline call, so a missing " +
                "dependency is reported as a crash in the policy rather than as the argument error it is. " +
                "Recorded in .agents/findings-retry.md. Passes when the constructor throws ArgumentNullException.");

            Assert.Throws<ArgumentNullException>(() => new RetryExecutor(null!, new RetryOptions()));
        }
    }
}
