namespace Neotales.Resilience.Http.TestApp
{

    /// <summary>
    /// Resolves the status code a scenario answers with, from a scripted sequence.
    /// </summary>
    /// <remarks>
    /// The sequence is indexed by how many times the scenario has been called, and the
    /// last entry repeats. That is what lets a test say "fail once, then succeed" as
    /// data rather than as a second endpoint, and it is why the count is echoed back in a
    /// response header: a test that asserts a retry happened needs to see the attempt
    /// number, not just the final status.
    /// </remarks>
    public static class ScenarioStatus
    {
        /// <summary>
        /// Reads the status a scenario answers with on one call.
        /// </summary>
        /// <param name="statusSequence">
        /// A comma separated list of status codes, or <see langword="null"/> to use the
        /// status the request asked for.
        /// </param>
        /// <param name="requestCount">
        /// How many times this scenario has been called, including this one. The last
        /// entry of the sequence repeats once the sequence is exhausted.
        /// </param>
        /// <returns>The status code to answer with, or <see langword="null"/> to use the one the request asked for.</returns>
        public static int? Get(string? statusSequence, int requestCount)
        {
            if (string.IsNullOrWhiteSpace(statusSequence))
                return null;

            var values = statusSequence.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (values.Length == 0)
                return null;

            return int.TryParse(values[Math.Min(requestCount - 1, values.Length - 1)], out var status) ? status : null;
        }
    }

    /// <summary>
    /// Holds a request until the expected number of them have arrived, so a test can make
    /// two calls overlap on purpose.
    /// </summary>
    /// <remarks>
    /// Hedging and cancellation are only observable if the second call really is in flight
    /// while the first is still running. A test that starts two requests and awaits them
    /// in sequence cannot show that, and a fixed sleep is a race that passes on a fast
    /// machine and fails on a slow one. This is the deterministic version: the second
    /// arrival releases both.
    /// </remarks>
    public sealed class ScenarioBarrier
    {
        private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int participants;
        private int arrivals;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScenarioBarrier"/> class.
        /// </summary>
        /// <param name="participants">How many arrivals release the barrier.</param>
        public ScenarioBarrier(int participants)
        {
            this.participants = participants;
        }

        /// <summary>
        /// Arrives at the barrier and waits for the rest.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait, without releasing the other participants.</param>
        /// <returns>A task that completes when the barrier is released.</returns>
        public Task WaitAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref this.arrivals) >= this.participants)
                this.completion.TrySetResult();

            return this.completion.Task.WaitAsync(cancellationToken);
        }
    }
}
