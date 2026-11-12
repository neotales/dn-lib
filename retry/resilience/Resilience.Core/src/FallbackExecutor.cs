namespace Neotales.Resilience
{

    /// <summary>
    /// Supplies a substitute value when an operation produced a handled failure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A fallback is the last thing in a policy stack. It runs only for a handled failure,
    /// never for a success, a cancellation or a rejection, and it receives the outcome that
    /// caused it so it can choose between a cached value, an empty page and an error.
    /// </para>
    /// <para>
    /// The value the fallback returns is reported as a success, because the operation the
    /// caller asked for did produce the value it is holding. A caller that needs to know a
    /// fallback ran reads the telemetry the pipeline's observer emits, or wraps the
    /// operation; the outcome itself no longer says.
    /// </para>
    /// </remarks>
    public sealed class FallbackExecutor
    {
        private readonly ResiliencePipeline pipeline;

        /// <summary>
        /// Initializes a new instance of the <see cref="FallbackExecutor"/> class.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each call runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        public FallbackExecutor(ResiliencePipeline? pipeline = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
        }

        /// <summary>
        /// Runs an operation, and supplies a value if it produced a handled failure.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="fallback">
        /// Produces the substitute value from the failed outcome and the context it ran
        /// with. It is not called for a success.
        /// </param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The operation's outcome when it was not handled, and a successful outcome
        /// carrying the fallback's value when it was.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <see langword="null"/>.</exception>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            Func<Outcome<T>, ResilienceContext, T> fallback,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            ArgumentNullException.ThrowIfNull(fallback);
            var executionContext = context ?? new ResilienceContext();
            var outcome = this.pipeline.Execute(operation, executionContext, outcomeClassifier);
            return outcome.IsHandled ? Outcome<T>.Success(fallback(outcome, executionContext)) : outcome;
        }

        /// <summary>
        /// Runs an operation, and supplies a value if it produced a handled failure.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="fallback">
        /// Produces the substitute value from the failed outcome and the context it ran
        /// with. It is not called for a success.
        /// </param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The operation's outcome when it was not handled, and a successful outcome
        /// carrying the fallback's value when it was.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <see langword="null"/>.</exception>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            Func<Outcome<T>, ResilienceContext, ValueTask<T>> fallback,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            ArgumentNullException.ThrowIfNull(fallback);
            var executionContext = context ?? new ResilienceContext();
            var outcome = await this.pipeline.ExecuteAsync(operation, executionContext, outcomeClassifier).ConfigureAwait(false);
            if (!outcome.IsHandled)
                return outcome;

            var value = await fallback(outcome, executionContext).ConfigureAwait(false);
            return Outcome<T>.Success(value);
        }
    }
}
