using Neotales.Results;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class FallbackExecutorTests
    {
        [Fact]
        public void Fallback_supports_synchronous_execution()
        {
            var executor = new FallbackExecutor(new ResiliencePipeline());
            var outcome = executor.Execute<Result>(_ => Result.Fail("failed"), (_, _) => Result.Ok());

            Assert.True(outcome.IsSuccess);
        }

        [Fact]
        public async Task Fallback_receives_handled_failure_once()
        {
            var fallbackCalls = 0;
            var executor = new FallbackExecutor(new ResiliencePipeline());

            var outcome = await executor.ExecuteAsync<Result>(
                _ => ValueTask.FromResult(Result.Fail("failed")),
                (failed, _) =>
                {
                    fallbackCalls++;
                    Assert.Equal(OutcomeType.Failure, failed.Type);
                    return ValueTask.FromResult(Result.Ok());
                });

            Assert.True(outcome.IsSuccess);
            Assert.Equal(1, fallbackCalls);
        }

        [Fact]
        public async Task Fallback_does_not_run_for_success()
        {
            var executor = new FallbackExecutor(new ResiliencePipeline());
            var outcome = await executor.ExecuteAsync<int>(_ => ValueTask.FromResult(42), (_, _) => throw new InvalidOperationException());

            Assert.True(outcome.IsSuccess);
            Assert.Equal(42, outcome.Value);
        }
    }
}
