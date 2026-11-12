namespace Neotales.Resilience
{

    /// <summary>
    /// Stops sending work to a dependency that is failing, and starts again after a break.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A breaker is shared state, so one instance belongs to one dependency and every call
    /// site for that dependency shares it. Every execution is counted, and a call made while
    /// the circuit is open is refused without the operation being attempted at all, which
    /// is the point: the point of the breaker is to stop spending a thread pool and a
    /// connection on a dependency that is already known to be down.
    /// </para>
    /// <para>
    /// The breaker counts <see cref="Outcome{T}.IsHandled"/>, not exceptions. A rejected
    /// result, a classified bad status and an exceeded timeout are all handled, and a
    /// cancellation is not, so a caller that gave up is not counted as a failure of the
    /// dependency.
    /// </para>
    /// <para>
    /// The implementation is a lock around five fields, held for the length of a state
    /// transition and not for the length of an operation. The circuit state is read on every
    /// call, so the lock is on the hot path; it is uncontended for the common closed case,
    /// which returns without taking it at all.
    /// </para>
    /// </remarks>
    public sealed class CircuitBreaker
    {
        private readonly Lock gate = new();
        private readonly CircuitBreakerOptions options;
        private readonly ResiliencePipeline pipeline;
        private int failures;
        private DateTimeOffset openedAt;
        private bool probeInProgress;
        private CircuitState state;

        /// <summary>
        /// Initializes a new instance of the <see cref="CircuitBreaker"/> class.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each call runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        /// <param name="options">
        /// The thresholds and the clock, or <see langword="null"/> for the documented
        /// defaults: five consecutive handled failures and a thirty second break.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <see cref="CircuitBreakerOptions.FailureThreshold"/> is less than 1.
        /// </exception>
        public CircuitBreaker(ResiliencePipeline? pipeline = null, CircuitBreakerOptions? options = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
            this.options = options ?? new CircuitBreakerOptions();
            ArgumentOutOfRangeException.ThrowIfLessThan(this.options.FailureThreshold, 1);
        }

        /// <summary>
        /// Gets the state the circuit is in right now.
        /// </summary>
        /// <remarks>
        /// This is the state as of the read. A circuit that is open and past its break
        /// duration still reads <see cref="CircuitState.Open"/> until the next call moves it
        /// to half-open, because nothing runs in the background.
        /// </remarks>
        public CircuitState State
        {
            get
            {
                lock (this.gate)
                    return this.state;
            }
        }

        /// <summary>
        /// Runs an operation if the circuit allows it, and counts the outcome.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or a rejected outcome when the circuit is open or a
        /// probe is already in flight. The operation is not attempted in that case.
        /// </returns>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!this.TryEnter())
                return Outcome<T>.Rejected("Circuit breaker is open.");

            var outcome = this.pipeline.Execute(operation, context, outcomeClassifier);
            this.Complete(outcome);
            return outcome;
        }

        /// <summary>
        /// Runs an operation if the circuit allows it, and counts the outcome.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or a rejected outcome when the circuit is open or a
        /// probe is already in flight. The operation is not attempted in that case.
        /// </returns>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!this.TryEnter())
                return Outcome<T>.Rejected("Circuit breaker is open.");

            var outcome = await this.pipeline.ExecuteAsync(operation, context, outcomeClassifier).ConfigureAwait(false);
            this.Complete(outcome);
            return outcome;
        }

        private bool TryEnter()
        {
            lock (this.gate)
            {
                if (this.state == CircuitState.Closed)
                    return true;

                if (this.state == CircuitState.Open)
                {
                    if (this.options.UtcNow() - this.openedAt < this.options.BreakDuration)
                        return false;

                    this.state = CircuitState.HalfOpen;
                }

                if (this.probeInProgress)
                    return false;

                this.probeInProgress = true;
                return true;
            }
        }

        private void Complete<T>(Outcome<T> outcome)
        {
            lock (this.gate)
            {
                if (this.state == CircuitState.HalfOpen)
                {
                    this.probeInProgress = false;
                    if (outcome.IsHandled)
                    {
                        this.Open();
                        return;
                    }

                    this.failures = 0;
                    this.state = CircuitState.Closed;
                    return;
                }

                if (!outcome.IsHandled)
                {
                    this.failures = 0;
                    return;
                }

                this.failures++;
                if (this.failures >= this.options.FailureThreshold)
                    this.Open();
            }
        }

        private void Open()
        {
            this.state = CircuitState.Open;
            this.openedAt = this.options.UtcNow();
            this.probeInProgress = false;
        }
    }
}
