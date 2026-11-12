namespace Neotales.Resilience
{

    /// <summary>
    /// Runs an operation through a classifier, and reports what happened as an
    /// <see cref="Outcome{T}"/> rather than as an exception.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pipeline is the one place that catches. Every policy in this package takes a
    /// pipeline and calls into it, so an operation is wrapped once and every policy around
    /// it sees the same classification, the same observer call and the same cancellation
    /// handling. A policy that classified for itself would classify differently on the
    /// second attempt than on the first.
    /// </para>
    /// <para>
    /// Two things reach a pipeline rather than a policy: the value classifier, which
    /// decides whether what came back is a failure, and the observer, which is told how it
    /// finished. A pipeline is immutable and safe to share, so one instance per named
    /// policy is the intended use, which is what <see cref="ResiliencePipelineRegistry"/>
    /// is for.
    /// </para>
    /// </remarks>
    public sealed class ResiliencePipeline
    {
        private readonly ExceptionClassifier exceptionClassifier;
        private readonly Action<ResilienceEvent>? observer;

        /// <summary>
        /// Gets the pipeline a policy uses when the caller names none.
        /// </summary>
        /// <remarks>
        /// The default handles every exception and observes nothing, which is the pair of
        /// choices a library wants and the ones a caller who names a pipeline is usually
        /// overriding.
        /// </remarks>
        public static ResiliencePipeline Default { get; } = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="ResiliencePipeline"/> class.
        /// </summary>
        /// <param name="exceptionClassifier">
        /// Decides whether a thrown exception is a handled failure. Every exception is
        /// handled when this is <see langword="null"/>; build a narrower one from
        /// <see cref="ExceptionClassifiers"/>.
        /// </param>
        /// <param name="observer">
        /// Called once per execution with how it finished. An exception it throws is
        /// swallowed, because telemetry must not be able to change the outcome.
        /// </param>
        public ResiliencePipeline(ExceptionClassifier? exceptionClassifier = null, Action<ResilienceEvent>? observer = null)
        {
            this.exceptionClassifier = exceptionClassifier ?? ((_, _) => true);
            this.observer = observer;
        }

        /// <summary>
        /// Runs an operation and classifies what it produced.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">
        /// The context to run with, or <see langword="null"/> for a fresh one with no
        /// operation key and no tags.
        /// </param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure. A
        /// <c>Neotales.Results</c> result is classified by
        /// <see cref="ResultOutcomeClassifier"/> when this is <see langword="null"/>.
        /// </param>
        /// <returns>
        /// The outcome. An operation that throws comes back as a failure outcome carrying
        /// the exception rather than propagating it.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            ArgumentNullException.ThrowIfNull(operation);
            var executionContext = context ?? new ResilienceContext();

            if (executionContext.CancellationToken.IsCancellationRequested)
                return this.Publish(Outcome<T>.Cancelled(), executionContext);

            try
            {
                var value = operation(executionContext);
                return this.Publish(Classify(value, executionContext, outcomeClassifier), executionContext);
            }
            catch (OperationCanceledException) when (executionContext.CancellationToken.IsCancellationRequested)
            {
                return this.Publish(Outcome<T>.Cancelled(), executionContext);
            }
            catch (Exception exception)
            {
                return this.Publish(Outcome<T>.Failure(default, null, exception, this.exceptionClassifier(exception, executionContext)), executionContext);
            }
        }

        /// <summary>
        /// Runs an operation and classifies what it produced.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">
        /// The context to run with, or <see langword="null"/> for a fresh one with no
        /// operation key and no tags.
        /// </param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure. A
        /// <c>Neotales.Results</c> result is classified by
        /// <see cref="ResultOutcomeClassifier"/> when this is <see langword="null"/>.
        /// </param>
        /// <returns>
        /// The outcome. An operation that throws comes back as a failure outcome carrying
        /// the exception rather than propagating it.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            ArgumentNullException.ThrowIfNull(operation);
            var executionContext = context ?? new ResilienceContext();

            if (executionContext.CancellationToken.IsCancellationRequested)
                return this.Publish(Outcome<T>.Cancelled(), executionContext);

            try
            {
                var value = await operation(executionContext).ConfigureAwait(false);
                return this.Publish(Classify(value, executionContext, outcomeClassifier), executionContext);
            }
            catch (OperationCanceledException) when (executionContext.CancellationToken.IsCancellationRequested)
            {
                return this.Publish(Outcome<T>.Cancelled(), executionContext);
            }
            catch (Exception exception)
            {
                return this.Publish(Outcome<T>.Failure(default, null, exception, this.exceptionClassifier(exception, executionContext)), executionContext);
            }
        }

        private static Outcome<T> Classify<T>(T value, ResilienceContext context, OutcomeClassifier<T>? outcomeClassifier)
        {
            var classification = outcomeClassifier?.Invoke(value, context) ?? ResultOutcomeClassifier.Classify(value, context);
            return classification.IsHandled
                ? Outcome<T>.Failure(value, classification.Failure, null, true)
                : Outcome<T>.Success(value);
        }

        private Outcome<T> Publish<T>(Outcome<T> outcome, ResilienceContext context)
        {
            try
            {
                this.observer?.Invoke(new ResilienceEvent(context.OperationKey, outcome.Type, outcome.IsHandled));
            }
            catch
            {
                // Telemetry cannot alter the operation outcome.
            }

            return outcome;
        }
    }
}
