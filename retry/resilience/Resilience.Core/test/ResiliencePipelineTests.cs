using Neotales.Results;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class ResiliencePipelineTests
    {
        [Fact]
        public void Execute_returns_success_for_plain_value()
        {
            var outcome = new ResiliencePipeline().Execute(_ => 42);

            Assert.True(outcome.IsSuccess);
            Assert.Equal(42, outcome.Value);
        }

        [Fact]
        public void Outcome_supports_value_conversion_and_deconstruction()
        {
            var outcome = Outcome<int>.Success(42);
            int value = outcome;
            var (deconstructedValue, status) = outcome;

            Assert.Equal(42, value);
            Assert.Equal(42, deconstructedValue);
            Assert.Equal(OutcomeType.Success, status);
        }

        [Fact]
        public void Execute_classifies_failed_result_without_throwing()
        {
            var returned = Result.Fail("failed");
            var outcome = new ResiliencePipeline().Execute(_ => returned);

            Assert.Equal(OutcomeType.Failure, outcome.Type);
            Assert.True(outcome.IsHandled);
            Assert.Same(returned, outcome.Value);
            Assert.NotNull(outcome.FailureReason);
        }

        [Fact]
        public void Execute_classifies_successful_value_result_as_success()
        {
            ValueResult<int, string> returned = 42;
            var outcome = new ResiliencePipeline().Execute(_ => returned);

            Assert.True(outcome.IsSuccess);
            Assert.Equal(returned, outcome.Value);
        }

        [Fact]
        public void Execute_marks_configured_exception_as_handled()
        {
            var outcome = new ResiliencePipeline().Execute<int>(_ => throw new InvalidOperationException());

            Assert.True(outcome.IsHandled);
            Assert.IsType<InvalidOperationException>(outcome.Exception);
        }

        [Fact]
        public void Execute_preserves_unhandled_exception_outcome()
        {
            var pipeline = new ResiliencePipeline(static (exception, _) => exception is TimeoutException);
            var outcome = pipeline.Execute<int>(_ => throw new InvalidOperationException());

            Assert.False(outcome.IsHandled);
            Assert.IsType<InvalidOperationException>(outcome.Exception);
        }

        [Fact]
        public async Task Execute_async_observes_caller_cancellation()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var outcome = await new ResiliencePipeline().ExecuteAsync<int>(
                _ => ValueTask.FromResult(42),
                new ResilienceContext(cancellationToken: cancellation.Token));

            Assert.Equal(OutcomeType.Cancelled, outcome.Type);
        }
    }
}
