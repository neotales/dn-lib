namespace Neotales.Resilience
{

    /// <summary>
    /// Bounds an operation by a timeout, and reports an exceeded one as
    /// <see cref="OutcomeType.TimedOut"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The timeout is a token, not a thread. The executor derives a cancellation token from
    /// the caller's, cancels it after the timeout, and hands the derived token to the
    /// operation. An operation that observes it stops; an operation that does not is not
    /// interrupted, and the executor notices only after the operation returns, so the
    /// outcome is then <see cref="OutcomeType.TimedOut"/> even though the work finished.
    /// </para>
    /// <para>
    /// That is the honest behaviour for a synchronous operation, and it is why the timeout
    /// is worth putting in front of the call rather than inside it: only the operation knows
    /// what it can abandon. A timeout is a handled failure, so a retry in front of this one
    /// repeats the attempt.
    /// </para>
    /// <para>
    /// When the caller's own token fires as well, the caller's cancellation wins: the
    /// outcome is whatever the pipeline reported, and the timeout does not overwrite it.
    /// </para>
    /// </remarks>
    public sealed class TimeoutExecutor
    {
        private readonly ResiliencePipeline pipeline;

        /// <summary>
        /// Initializes a new instance of the <see cref="TimeoutExecutor"/> class.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each call runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        public TimeoutExecutor(ResiliencePipeline? pipeline = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
        }

        /// <summary>
        /// Runs an operation under a timeout.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="timeout">
        /// How long the operation may take. There is no default: a timeout nobody chose is
        /// not a bound, and <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> is the
        /// way to say there is none.
        /// </param>
        /// <param name="context">The context to derive the operation's token from, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or <see cref="OutcomeType.TimedOut"/> when the
        /// timeout expired before the caller's own token did.
        /// </returns>
        /// <remarks>
        /// A synchronous operation is not interrupted. This call returns when the operation
        /// does, and reports the timeout afterwards.
        /// </remarks>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            TimeSpan timeout,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            var executionContext = context ?? new ResilienceContext();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(executionContext.CancellationToken);
            cancellation.CancelAfter(timeout);
            var timedContext = new ResilienceContext(executionContext.OperationKey, cancellation.Token, executionContext.Tags);
            var outcome = this.pipeline.Execute(operation, timedContext, outcomeClassifier);

            return cancellation.IsCancellationRequested && !executionContext.CancellationToken.IsCancellationRequested
                ? Outcome<T>.TimedOut()
                : outcome;
        }

        /// <summary>
        /// Runs an operation under a timeout.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="timeout">
        /// How long the operation may take. There is no default: a timeout nobody chose is
        /// not a bound, and <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> is the
        /// way to say there is none.
        /// </param>
        /// <param name="context">The context to derive the operation's token from, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or <see cref="OutcomeType.TimedOut"/> when the
        /// timeout expired before the caller's own token did.
        /// </returns>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            TimeSpan timeout,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            var executionContext = context ?? new ResilienceContext();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(executionContext.CancellationToken);
            cancellation.CancelAfter(timeout);
            var timedContext = new ResilienceContext(executionContext.OperationKey, cancellation.Token, executionContext.Tags);
            var outcome = await this.pipeline.ExecuteAsync(operation, timedContext, outcomeClassifier).ConfigureAwait(false);

            return cancellation.IsCancellationRequested && !executionContext.CancellationToken.IsCancellationRequested
                ? Outcome<T>.TimedOut()
                : outcome;
        }
    }
}
