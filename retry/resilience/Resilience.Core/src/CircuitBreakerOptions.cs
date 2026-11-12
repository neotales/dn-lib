namespace Neotales.Resilience
{

    /// <summary>
    /// The circuit breaker's behaviour: when to stop sending work, and when to try again.
    /// </summary>
    /// <remarks>
    /// The defaults are a starting point rather than a recommendation, and they are stated
    /// here rather than left to the reader: five consecutive handled failures and thirty
    /// seconds of refusal. A breaker is shared state, so one instance belongs to one
    /// dependency rather than to one call site.
    /// </remarks>
    public sealed class CircuitBreakerOptions
    {
        /// <summary>
        /// Gets the number of consecutive handled failures that opens the circuit.
        /// </summary>
        /// <remarks>
        /// The default is 5. A handled success resets the count to zero, so the threshold is
        /// on a run of failures and not on a total.
        /// </remarks>
        public int FailureThreshold { get; init; } = 5;

        /// <summary>
        /// Gets how long the circuit stays open before it allows a probe.
        /// </summary>
        /// <remarks>
        /// The default is 30 seconds. The break is measured against
        /// <see cref="UtcNow"/>, so a test drives it without waiting.
        /// </remarks>
        public TimeSpan BreakDuration { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets the clock the break duration is measured against.
        /// </summary>
        /// <remarks>
        /// The default is <see cref="DateTimeOffset.UtcNow"/>. Inject a clock to make the
        /// open and half-open transitions testable without a thirty second test.
        /// </remarks>
        public Func<DateTimeOffset> UtcNow { get; init; } = static () => DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Which state a circuit is in.
    /// </summary>
    /// <remarks>
    /// A breaker is <see cref="Closed"/> and passing work through,
    /// <see cref="Open"/> and refusing it, and <see cref="HalfOpen"/> with exactly one probe
    /// in flight. The state is observable so a caller can report it and fall back rather
    /// than discover it from a rejection.
    /// </remarks>
    public enum CircuitState
    {
        /// <summary>
        /// Work is passing through, and consecutive failures are being counted.
        /// </summary>
        Closed,

        /// <summary>
        /// Work is refused immediately, without being attempted, until the break duration
        /// has passed.
        /// </summary>
        Open,

        /// <summary>
        /// The break duration has passed and one probe is allowed through. A probe that
        /// succeeds closes the circuit and a probe that fails reopens it for another break.
        /// </summary>
        HalfOpen,
    }
}
