namespace Neotales.Resilience
{

    /// <summary>
    /// How many attempts a retry makes, and how long it waits between them.
    /// </summary>
    /// <remarks>
    /// The defaults are three attempts and no delay. No delay is a deliberate default rather
    /// than a missing one: without jitter or a backoff, three immediate attempts are almost
    /// always the right answer for a local or in-process dependency, and a caller reaching
    /// for a distributed one is expected to supply the backoff it needs. The alternative,
    /// a default backoff, would silently add latency to every retry in every application.
    /// </remarks>
    public sealed class RetryOptions
    {
        /// <summary>
        /// Gets the number of attempts, including the first.
        /// </summary>
        /// <remarks>
        /// The default is 3, and it must be at least 1. A value of 1 disables retrying
        /// without a different type.
        /// </remarks>
        public int MaxAttempts { get; init; } = 3;

        /// <summary>
        /// Gets the function that turns the attempt number just finished into the delay
        /// before the next one.
        /// </summary>
        /// <remarks>
        /// The default returns <see cref="TimeSpan.Zero"/>. The argument is the number of the
        /// attempt that just failed, starting at 1. A caller who wants exponential backoff
        /// with jitter returns something derived from it, and jitter is the point: a retry
        /// storm from a thousand clients at once is the failure this option exists to
        /// prevent.
        /// </remarks>
        public Func<int, TimeSpan> DelayGenerator { get; init; } = static _ => TimeSpan.Zero;

        /// <summary>
        /// Gets the function that waits.
        /// </summary>
        /// <remarks>
        /// The default is <see cref="Task.Delay(TimeSpan, CancellationToken)"/>. Replacing it
        /// with a virtual clock is how a backoff is tested without spending it.
        /// </remarks>
        public Func<TimeSpan, CancellationToken, Task> DelayAsync { get; init; } = Task.Delay;
    }
}
