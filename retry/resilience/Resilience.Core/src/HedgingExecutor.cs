namespace Neotales.Resilience
{

    /// <summary>
    /// How long a hedger waits before sending a second, duplicate attempt.
    /// </summary>
    public sealed class HedgingOptions
    {
        /// <summary>
        /// Gets how long the primary attempt is given before a second one starts.
        /// </summary>
        /// <remarks>
        /// The default is 250 milliseconds. It is a delay, not a deadline: the hedge starts
        /// when the timer fires, and the primary is cancelled only once an attempt has
        /// finished. Set it to <see cref="TimeSpan.Zero"/> to hedge immediately, which is
        /// what a test does and what an application should not.
        /// </remarks>
        public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds(250);
    }

    /// <summary>
    /// Sends a second attempt when the first has not answered in time, and keeps the first
    /// one that succeeds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Hedging trades load for latency, so the caller has to say the operation is safe to
    /// run twice. A hedged request that is not idempotent does the work twice, and no
    /// amount of care afterwards undoes that, so the executor refuses rather than guesses:
    /// pass <see langword="false"/> and the call is rejected without the operation being
    /// attempted at all.
    /// </para>
    /// <para>
    /// Both attempts run against one derived cancellation token. When either finishes, that
    /// token is cancelled, so the loser stops as soon as it observes the token. The loser's
    /// outcome is discarded rather than observed, which is safe here because the pipeline
    /// never throws: it turns a cancellation into an outcome.
    /// </para>
    /// <para>
    /// There is no synchronous entry point. Hedging exists to overlap two asynchronous calls,
    /// and a synchronous version would have to block a thread for the loser to finish on.
    /// </para>
    /// </remarks>
    public sealed class HedgingExecutor
    {
        private readonly ResiliencePipeline pipeline;
        private readonly HedgingOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="HedgingExecutor"/> class.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each attempt runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        /// <param name="options">
        /// The hedging delay, or <see langword="null"/> for 250 milliseconds.
        /// </param>
        public HedgingExecutor(ResiliencePipeline? pipeline = null, HedgingOptions? options = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
            this.options = options ?? new HedgingOptions();
        }

        /// <summary>
        /// Runs an operation, and sends a second attempt if the first has not answered in
        /// time.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">
        /// The operation to run. It is called once per attempt, with the same context, and
        /// must be safe to call more than once.
        /// </param>
        /// <param name="isSafe">
        /// Whether running the operation twice is acceptable. <see langword="false"/>
        /// rejects the call without running it, because a hedged unsafe operation does the
        /// work twice.
        /// </param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of whichever attempt finished first, or a rejected outcome when
        /// <paramref name="isSafe"/> is <see langword="false"/>.
        /// </returns>
        /// <remarks>
        /// The two attempts share a derived token that is cancelled once one of them
        /// finishes, so the loser stops as soon as it observes cancellation. Nothing waits
        /// for the loser.
        /// </remarks>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            bool isSafe,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!isSafe)
                return Outcome<T>.Rejected("Hedging requires a safe or idempotent operation.");

            var executionContext = context ?? new ResilienceContext();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(executionContext.CancellationToken);
            var hedgedContext = new ResilienceContext(executionContext.OperationKey, cancellation.Token, executionContext.Tags);
            var primary = this.pipeline.ExecuteAsync(operation, hedgedContext, outcomeClassifier).AsTask();
            var delay = Task.Delay(this.options.Delay, executionContext.CancellationToken);

            if (await Task.WhenAny(primary, delay).ConfigureAwait(false) == primary)
                return await primary.ConfigureAwait(false);

            var hedge = this.pipeline.ExecuteAsync(operation, hedgedContext, outcomeClassifier).AsTask();
            var winner = await Task.WhenAny(primary, hedge).ConfigureAwait(false);
            cancellation.Cancel();
            return await winner.ConfigureAwait(false);
        }
    }
}
