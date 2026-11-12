using Neotales.Results;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class CircuitBreakerTests
    {
        [Fact]
        public async Task Breaker_rejects_after_handled_result_failures_and_recovers_after_probe()
        {
            var now = DateTimeOffset.UnixEpoch;
            var breaker = new CircuitBreaker(
                new ResiliencePipeline(),
                new CircuitBreakerOptions
                {
                    FailureThreshold = 2,
                    BreakDuration = TimeSpan.FromSeconds(10),
                    UtcNow = () => now,
                });

            await breaker.ExecuteAsync<Result>(_ => ValueTask.FromResult(Result.Fail("one")));
            await breaker.ExecuteAsync<Result>(_ => ValueTask.FromResult(Result.Fail("two")));
            var rejected = await breaker.ExecuteAsync<Result>(_ => ValueTask.FromResult(Result.Ok()));

            Assert.Equal(CircuitState.Open, breaker.State);
            Assert.Equal(OutcomeType.Rejected, rejected.Type);

            now += TimeSpan.FromSeconds(10);
            var recovered = await breaker.ExecuteAsync<Result>(_ => ValueTask.FromResult(Result.Ok()));

            Assert.True(recovered.IsSuccess);
            Assert.Equal(CircuitState.Closed, breaker.State);
        }
    }
}
