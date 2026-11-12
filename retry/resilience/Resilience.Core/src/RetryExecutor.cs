namespace Neotales.Resilience
{

    /// <summary>
    /// Repeats an operation while the pipeline keeps reporting a handled failure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A retry is driven by <see cref="Outcome{T}.IsHandled"/> and nothing else. A success,
    /// a cancellation and a rejection all end the loop, and an exception the pipeline
    /// classified as unhandled ends it too, so a caller is never asked to configure which
    /// exceptions to repeat. A retry in front of a bulkhead therefore repeats a rejection
    /// rather than a full queue, which is the behaviour a caller expects: retrying a full
    /// queue makes it fuller.
    /// </para>
    /// <para>
    /// The attempt count includes the first attempt, so
    /// <see cref="RetryOptions.MaxAttempts"/> of 3 means one call and two repeats. The
    /// attempt number passed to <see cref="RetryOptions.DelayGenerator"/> is the number of
    /// the attempt that just failed, starting at 1, so a generator that returns
    /// <c>attempt * 100ms</c> waits 100ms before the second attempt.
    /// </para>
    /// <para>
    /// The synchronous entry point blocks on its delay, because a synchronous caller has
    /// nothing else to give up. Use the asynchronous one on any real I/O path: a
    /// <see cref="Task.Delay(TimeSpan, CancellationToken)"/> blocked on with
    /// <c>GetAwaiter().GetResult()</c> is a thread blocked for the whole backoff.
    /// </para>
    /// </remarks>
    public sealed class RetryExecutor
    {
        private readonly ResiliencePipeline pipeline;
        private readonly RetryOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="RetryExecutor"/> class over the
        /// default pipeline.
        /// </summary>
        /// <param name="options">
        /// The attempt count and the backoff, or <see langword="null"/> for three attempts
        /// and no delay.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <see cref="RetryOptions.MaxAttempts"/> is less than 1.
        /// </exception>
        public RetryExecutor(RetryOptions? options = null)
            : this(ResiliencePipeline.Default, options)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="RetryExecutor"/> class.
        /// </summary>
        /// <param name="pipeline">The pipeline each attempt runs through.</param>
        /// <param name="options">
        /// The attempt count and the backoff, or <see langword="null"/> for three attempts
        /// and no delay.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <see cref="RetryOptions.MaxAttempts"/> is less than 1.
        /// </exception>
        public RetryExecutor(ResiliencePipeline pipeline, RetryOptions? options = null)
        {
            this.pipeline = pipeline;
            this.options = options ?? new RetryOptions();
            ArgumentOutOfRangeException.ThrowIfLessThan(this.options.MaxAttempts, 1);
        }

        /// <summary>
        /// Runs an operation, repeating it while the outcome is handled.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context every attempt runs with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <param name="onRetry">
        /// Called before each repeat, with the outcome that caused it. A response or a lease
        /// held by the failed attempt belongs here rather than in the operation.
        /// </param>
        /// <returns>
        /// The outcome of the first attempt that was not handled, or of the last attempt
        /// when the attempts run out.
        /// </returns>
        /// <remarks>
        /// This entry point blocks the calling thread for the whole backoff, because that is
        /// what a synchronous caller means. Use <see cref="ExecuteAsync{T}(Func{ResilienceContext, ValueTask{T}}, ResilienceContext?, OutcomeClassifier{T}?, Func{Outcome{T}, ValueTask})"/>
        /// for anything that waits on I/O.
        /// </remarks>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null,
            Action<Outcome<T>>? onRetry = null)
        {
            var executionContext = context ?? new ResilienceContext();

            for (var attempt = 1; ; attempt++)
            {
                var outcome = this.pipeline.Execute(operation, executionContext, outcomeClassifier);
                if (!outcome.IsHandled || attempt == this.options.MaxAttempts)
                    return outcome;

                onRetry?.Invoke(outcome);
                var delay = this.options.DelayGenerator(attempt);
                if (delay > TimeSpan.Zero)
                    this.options.DelayAsync(delay, executionContext.CancellationToken).GetAwaiter().GetResult();
            }
        }

        /// <summary>
        /// Runs an operation, repeating it while the outcome is handled.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context every attempt runs with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <param name="onRetry">
        /// Called before each repeat, with the outcome that caused it, and awaited. A
        /// response or a lease held by the failed attempt is released here.
        /// </param>
        /// <returns>
        /// The outcome of the first attempt that was not handled, or of the last attempt
        /// when the attempts run out.
        /// </returns>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null,
            Func<Outcome<T>, ValueTask>? onRetry = null)
        {
            var executionContext = context ?? new ResilienceContext();

            for (var attempt = 1; ; attempt++)
            {
                var outcome = await this.pipeline.ExecuteAsync(operation, executionContext, outcomeClassifier).ConfigureAwait(false);
                if (!outcome.IsHandled || attempt == this.options.MaxAttempts)
                    return outcome;

                if (onRetry is not null)
                    await onRetry(outcome).ConfigureAwait(false);

                await this.options.DelayAsync(this.options.DelayGenerator(attempt), executionContext.CancellationToken).ConfigureAwait(false);
            }
        }
    }
}
