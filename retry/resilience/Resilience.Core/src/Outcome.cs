namespace Neotales.Resilience
{

    /// <summary>
    /// How an operation finished.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The distinction that matters to a policy is between the two kinds of "not a value".
    /// A <see cref="Failure"/> is something the classifier decided was a failure and a
    /// policy is meant to act on. <see cref="Cancelled"/>, <see cref="TimedOut"/> and
    /// <see cref="Rejected"/> are the pipeline stopping before, during, or instead of the
    /// call.
    /// </para>
    /// <para>
    /// <see cref="Outcome{T}.IsHandled"/> says which of the two an outcome is, and every
    /// policy in this package keys off it: a retry repeats a handled failure and returns a
    /// cancellation, a timeout or a rejection as it stands.
    /// </para>
    /// </remarks>
    public enum OutcomeType
    {
        /// <summary>
        /// The operation produced a value and nothing classified it as a failure.
        /// </summary>
        Success,

        /// <summary>
        /// The operation produced something, or threw, and the classifier said it was
        /// handled. This is the state a retry repeats and a circuit breaker counts.
        /// </summary>
        Failure,

        /// <summary>
        /// The caller's cancellation token was already cancelled, or was cancelled while
        /// the operation ran. The operation was not retried.
        /// </summary>
        Cancelled,

        /// <summary>
        /// The operation exceeded the timeout it was given, and the timeout expired rather
        /// than the caller's own token. This is a handled failure, so it is retried.
        /// </summary>
        TimedOut,

        /// <summary>
        /// The operation was not attempted, or was stopped, by a policy in front of it: a
        /// full bulkhead, an exhausted rate limit, an open circuit, or an unsafe request
        /// handed to a hedger. The work was never done, so there is nothing to retry.
        /// </summary>
        Rejected,
    }

    /// <summary>
    /// What an operation produced, or why it did not.
    /// </summary>
    /// <typeparam name="T">The type the operation produces.</typeparam>
    /// <remarks>
    /// <para>
    /// An operation that fails is not an exception here. It is an outcome, so the caller
    /// reads what happened instead of wrapping the call in a try, and so a policy can tell
    /// an expected failure from a bug by classifying it rather than by guessing from the
    /// exception type.
    /// </para>
    /// <para>
    /// A failure that was classified as handled keeps the value it produced, when there was
    /// one. That is the difference between a result type that says "failed, here is why" and
    /// one that throws the value away, and it is what lets a retry hand the failed value to
    /// a fallback.
    /// </para>
    /// </remarks>
    public sealed class Outcome<T>
    {
        private Outcome(OutcomeType type, T? value, object? failure, Exception? exception, bool isHandled)
        {
            this.Type = type;
            this.Value = value;
            this.FailureReason = failure;
            this.Exception = exception;
            this.IsHandled = isHandled;
        }

        /// <summary>
        /// Gets how the operation finished.
        /// </summary>
        public OutcomeType Type
        {
            get;
        }

        /// <summary>
        /// Gets the value the operation produced.
        /// </summary>
        /// <remarks>
        /// This is the default of <typeparamref name="T"/> for an outcome with no value, and
        /// it is the value that was produced for a handled failure: a classifier that
        /// rejected a <c>Neotales.Results</c> result leaves the result readable here.
        /// </remarks>
        public T? Value
        {
            get;
        }

        /// <summary>
        /// Gets the reason a value was classified as a failure, when the classifier supplied
        /// one.
        /// </summary>
        /// <remarks>
        /// The type is <see cref="object"/> because the reason belongs to the value: the
        /// default classifier supplies a <c>Neotales.Results</c> error, and an HTTP
        /// classifier supplies the response. Read it through the classifier that produced it
        /// rather than by testing its type here.
        /// </remarks>
        public object? FailureReason
        {
            get;
        }

        /// <summary>
        /// Gets the exception the operation threw, when it threw rather than being
        /// classified.
        /// </summary>
        /// <remarks>
        /// A handled exception is not rethrown by the pipeline; it is reported here, with
        /// <see cref="IsHandled"/> saying whether the classifier wanted the policy to act
        /// on it.
        /// </remarks>
        public Exception? Exception
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether a policy should act on this outcome.
        /// </summary>
        /// <remarks>
        /// True for a classified failure, a timeout and a rejection, and false for a success
        /// and a cancellation. A retry repeats a true and returns a false; a circuit breaker
        /// counts a true and resets on a false.
        /// </remarks>
        public bool IsHandled
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether the operation produced a value and nothing
        /// classified it as a failure.
        /// </summary>
        public bool IsSuccess => this.Type == OutcomeType.Success;

        /// <summary>
        /// Converts a successful outcome to the value it carries.
        /// </summary>
        /// <param name="outcome">The outcome to convert.</param>
        /// <returns>The value the operation produced.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="outcome"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidOperationException">The outcome is not a success.</exception>
        /// <remarks>
        /// The conversion is deliberately total on success and throwing otherwise, so
        /// <c>T value = pipeline.Execute(...)</c> reads the way a call that cannot fail would.
        /// In a path that can fail, read <see cref="Value"/> and check <see cref="Type"/>.
        /// </remarks>
        public static implicit operator T(Outcome<T> outcome)
        {
            ArgumentNullException.ThrowIfNull(outcome);

            if (!outcome.IsSuccess)
                throw new InvalidOperationException($"Cannot convert an {outcome.Type} outcome to {typeof(T).Name}.");

            return outcome.Value!;
        }

        /// <summary>
        /// Creates an outcome for an operation that produced a value nothing classified.
        /// </summary>
        /// <param name="value">The value the operation produced.</param>
        /// <returns>A successful outcome carrying <paramref name="value"/>.</returns>
        public static Outcome<T> Success(T value) => new(OutcomeType.Success, value, null, null, false);

        /// <summary>
        /// Creates an outcome for a value a classifier rejected, or for an exception the
        /// classifier judged.
        /// </summary>
        /// <param name="value">
        /// The value that was produced, when there was one. A classifier that rejects a
        /// value rather than an exception passes the value so a fallback can still read it.
        /// </param>
        /// <param name="failure">The reason the value is a failure, when the classifier supplied one.</param>
        /// <param name="exception">The exception that was thrown, when the operation threw.</param>
        /// <param name="isHandled">
        /// Whether a policy should act on this failure. A caller that wants an unexpected
        /// exception to surface rather than be retried passes <see langword="false"/>.
        /// </param>
        /// <returns>A failure outcome carrying the value, the reason and the exception.</returns>
        public static Outcome<T> Failure(T? value, object? failure, Exception? exception, bool isHandled)
            => new(OutcomeType.Failure, value, failure, exception, isHandled);

        /// <summary>
        /// Creates an outcome for an operation the caller's token stopped.
        /// </summary>
        /// <returns>
        /// A cancelled outcome, which is not handled: cancellation is the caller's decision
        /// and a retry must not repeat it.
        /// </returns>
        public static Outcome<T> Cancelled() => new(OutcomeType.Cancelled, default, null, null, false);

        /// <summary>
        /// Creates an outcome for an operation that exceeded the timeout it was given.
        /// </summary>
        /// <returns>
        /// A timed out outcome, which is handled: an exceeded timeout is a transient
        /// failure, so a retry in front of it repeats the attempt.
        /// </returns>
        public static Outcome<T> TimedOut() => new(OutcomeType.TimedOut, default, null, null, true);

        /// <summary>
        /// Creates an outcome for an operation a policy declined to run.
        /// </summary>
        /// <param name="reason">
        /// Why the operation was declined, which is the reason the policy gave: a full
        /// queue, an open circuit, an exhausted rate limit.
        /// </param>
        /// <returns>
        /// A rejected outcome, which is handled so a caller can see the difference between
        /// a refusal and a cancellation, and which carries no value because nothing ran.
        /// </returns>
        public static Outcome<T> Rejected(object? reason = null) => new(OutcomeType.Rejected, default, reason, null, true);

        /// <summary>
        /// Splits the outcome into the value it produced and how it finished.
        /// </summary>
        /// <param name="value">The value the operation produced, or the default when it produced none.</param>
        /// <param name="status">How the operation finished.</param>
        /// <remarks>
        /// Deconstruction is for a caller that wants the value without a cast and does not
        /// care which of the non-success states it is. A caller that has to tell a failure
        /// from a rejection reads <see cref="Type"/>.
        /// </remarks>
        public void Deconstruct(out T? value, out OutcomeType status)
        {
            value = this.Value;
            status = this.Type;
        }
    }
}
