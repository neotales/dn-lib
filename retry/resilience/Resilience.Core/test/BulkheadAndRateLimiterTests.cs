namespace Neotales.Resilience.Core.Tests
{


    public sealed class BulkheadAndRateLimiterTests
    {
        [Fact]
        public void Limits_support_synchronous_execution()
        {
            var pipeline = new ResiliencePipeline();
            var bulkhead = new Bulkhead(pipeline);
            var limiter = new TokenBucketRateLimiter(pipeline, new TokenBucketRateLimiterOptions { Capacity = 1 });

            Assert.Equal(1, bulkhead.Execute(_ => 1).Value);
            Assert.Equal(2, limiter.Execute(_ => 2).Value);
        }

        [Fact]
        public async Task Bulkhead_rejects_when_concurrency_and_queue_are_full()
        {
            var bulkhead = new Bulkhead(new ResiliencePipeline(), new BulkheadOptions { MaxConcurrency = 1, MaxQueue = 0 });
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var running = bulkhead.ExecuteAsync<int>(async _ =>
            {
                entered.SetResult();
                await release.Task;
                return 1;
            });

            await entered.Task;
            var rejected = await bulkhead.ExecuteAsync<int>(_ => ValueTask.FromResult(2));
            release.SetResult();
            await running;

            Assert.Equal(OutcomeType.Rejected, rejected.Type);
        }

        [Fact]
        public async Task Token_bucket_refills_with_injected_clock()
        {
            var now = DateTimeOffset.UnixEpoch;
            var limiter = new TokenBucketRateLimiter(
                new ResiliencePipeline(),
                new TokenBucketRateLimiterOptions
                {
                    Capacity = 1,
                    TokensPerSecond = 1,
                    UtcNow = () => now,
                });

            Assert.True((await limiter.ExecuteAsync<int>(_ => ValueTask.FromResult(1))).IsSuccess);
            Assert.Equal(OutcomeType.Rejected, (await limiter.ExecuteAsync<int>(_ => ValueTask.FromResult(1))).Type);
            now += TimeSpan.FromSeconds(1);
            Assert.True((await limiter.ExecuteAsync<int>(_ => ValueTask.FromResult(1))).IsSuccess);
        }
    }
}
