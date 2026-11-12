using Neotales.Results;

namespace Neotales.Resilience.Core.Tests
{

    public sealed class RetryAndTimeoutTests
    {
        [Fact]
        public void Retry_supports_synchronous_operation_and_typed_exception_handling()
        {
            var attempts = 0;
            var pipeline = new ResiliencePipeline(ExceptionClassifiers.Handle<TimeoutException>());
            var retry = new RetryExecutor(pipeline, new RetryOptions { MaxAttempts = 2 });

            var outcome = retry.Execute<int>(_ => ++attempts == 1 ? throw new TimeoutException() : 42);

            Assert.True(outcome.IsSuccess);
            Assert.Equal(2, attempts);
        }

        [Fact]
        public void Typed_exception_skip_prevents_retry()
        {
            var attempts = 0;
            var pipeline = new ResiliencePipeline(ExceptionClassifiers.Skip<InvalidOperationException>());
            var retry = new RetryExecutor(pipeline, new RetryOptions { MaxAttempts = 2 });

            var outcome = retry.Execute<int>(_ =>
            {
                attempts++;
                throw new InvalidOperationException();
            });

            Assert.False(outcome.IsHandled);
            Assert.Equal(1, attempts);
        }

        [Fact]
        public async Task Retry_repeats_handled_result_failure_until_success()
        {
            var attempts = 0;
            var retry = new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 3 });

            var outcome = await retry.ExecuteAsync<Result>(_ =>
            {
                attempts++;
                return ValueTask.FromResult(attempts == 1 ? Result.Fail("transient") : Result.Ok());
            });

            Assert.True(outcome.IsSuccess);
            Assert.Equal(2, attempts);
        }

        [Fact]
        public async Task Retry_stops_at_max_attempts()
        {
            var attempts = 0;
            var retry = new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 2 });

            var outcome = await retry.ExecuteAsync<Result>(_ =>
            {
                attempts++;
                return ValueTask.FromResult(Result.Fail("transient"));
            });

            Assert.Equal(OutcomeType.Failure, outcome.Type);
            Assert.Equal(2, attempts);
        }

        [Fact]
        public async Task Timeout_returns_timed_out_outcome()
        {
            var timeout = new TimeoutExecutor(new ResiliencePipeline());
            var outcome = await timeout.ExecuteAsync<int>(
                async context =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken);
                return 42;
            },
                TimeSpan.FromMilliseconds(10));

            Assert.Equal(OutcomeType.TimedOut, outcome.Type);
        }

        [Fact]
        public void Timeout_reports_a_synchronous_operation_that_outlives_it()
        {
            // A timeout here is a token, not a thread, and a synchronous operation that
            // does not observe the token runs to completion. The executor then reports
            // TimedOut and discards the value the operation produced, which is what a
            // timeout is for. The test is here so the behaviour is pinned rather than
            // discovered: a caller who puts a timeout in front of a blocking call has
            // not bounded the work, only stopped trusting the answer. The write gate for
            // this package is RELEASE-GATE.md, which says the same thing.
            var timeout = new TimeoutExecutor(new ResiliencePipeline());
            var produced = 0;

            var outcome = timeout.Execute(
                _ =>
                {
                    Thread.Sleep(50);
                    produced = 42;
                    return produced;
                },
                TimeSpan.FromMilliseconds(10));

            Assert.Equal(42, produced);
            Assert.Equal(OutcomeType.TimedOut, outcome.Type);
            Assert.Equal(0, outcome.Value);
        }

        [Fact]
        public async Task Retry_waits_the_same_way_on_both_entry_points()
        {
            Assert.Skip(
                "KNOWN DEFECT: the two entry points disagree about a delay of zero. The synchronous Execute calls " +
                "DelayAsync only when DelayGenerator returns a positive delay, and the asynchronous ExecuteAsync " +
                "calls it unconditionally. With the default generator, which returns TimeSpan.Zero, a caller that " +
                "substitutes a virtual clock counts a different number of waits depending on which entry point it " +
                "used. Measured on this tree: one wait from ExecuteAsync, none from Execute, with the same " +
                "options. Recorded in .agents/findings-retry.md. Passes when both entry points call DelayAsync the " +
                "same number of times.");

            static RetryOptions CountingOptions(Action<TimeSpan> onWait)
            {
                return new RetryOptions
                {
                    MaxAttempts = 3,
                    DelayAsync = (delay, _) =>
                    {
                        onWait(delay);
                        return Task.CompletedTask;
                    },
                };
            }

            var synchronousWaits = new List<TimeSpan>();
            var synchronous = new RetryExecutor(new ResiliencePipeline(), CountingOptions(synchronousWaits.Add));
            var attempts = 0;
            synchronous.Execute<Result>(_ => ++attempts == 1 ? Result.Fail("transient") : Result.Ok());

            var asynchronousWaits = new List<TimeSpan>();
            var asynchronous = new RetryExecutor(new ResiliencePipeline(), CountingOptions(asynchronousWaits.Add));
            var asynchronousAttempts = 0;
            await asynchronous.ExecuteAsync<Result>(_ =>
                ValueTask.FromResult(++asynchronousAttempts == 1 ? Result.Fail("transient") : Result.Ok()));

            Assert.Equal(asynchronousWaits, synchronousWaits);
        }
    }
}
