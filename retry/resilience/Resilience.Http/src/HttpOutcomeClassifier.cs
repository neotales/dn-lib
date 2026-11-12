using System.Net;

namespace Neotales.Resilience.Http
{

    /// <summary>
    /// How the HTTP classifier decides what is transient, and how long a <c>Retry-After</c>
    /// is honoured for.
    /// </summary>
    /// <remarks>
    /// The defaults are the status set a transient failure is made of: 408, 429 and every
    /// 5xx. A 4xx other than those two is a request the caller got wrong, and repeating it
    /// unchanged produces the same 4xx, so it is returned to the caller as a success the
    /// pipeline can read and nothing more.
    /// </remarks>
    public sealed class HttpOutcomeClassifierOptions
    {
        /// <summary>
        /// Gets the predicate that decides whether a response is a transient failure.
        /// </summary>
        /// <remarks>
        /// The default is 408, 429 and any status of 500 or above. Replace it when a
        /// dependency uses a status the default set does not treat as transient, and narrow
        /// it when a dependency reports an overload as something else.
        /// </remarks>
        public Func<HttpResponseMessage, bool>? IsTransient
        {
            get; init;
        }

        /// <summary>
        /// Gets the longest a <c>Retry-After</c> header is honoured for.
        /// </summary>
        /// <remarks>
        /// The default is one minute. The header is the server's advice, and a server that
        /// asks for an hour is asking a client to hold a connection for an hour, so the
        /// value is capped rather than obeyed. A header in the past becomes
        /// <see cref="TimeSpan.Zero"/>, which means "not at all".
        /// </remarks>
        public TimeSpan MaxRetryAfter { get; init; } = TimeSpan.FromMinutes(1);
    }

    /// <summary>
    /// Decides whether an HTTP response is a transient failure, and how long its
    /// <c>Retry-After</c> says to wait.
    /// </summary>
    /// <remarks>
    /// The classifier is a value classifier, so it plugs into the pipeline's
    /// <see cref="OutcomeClassifier{T}"/> slot rather than being a policy of its own. A
    /// retry in front of it repeats a 503 and stops on a 404, and a circuit breaker in front
    /// of it counts the same set.
    /// </remarks>
    public sealed class HttpOutcomeClassifier
    {
        private readonly HttpOutcomeClassifierOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="HttpOutcomeClassifier"/> class.
        /// </summary>
        /// <param name="options">
        /// The transient predicate and the <c>Retry-After</c> cap, or
        /// <see langword="null"/> for 408, 429 and 5xx with a one minute cap.
        /// </param>
        public HttpOutcomeClassifier(HttpOutcomeClassifierOptions? options = null)
        {
            this.options = options ?? new HttpOutcomeClassifierOptions();
        }

        /// <summary>
        /// Decides whether a response counts as a transient failure.
        /// </summary>
        /// <param name="response">The response to classify.</param>
        /// <param name="context">
        /// The context the call ran with. This classifier does not read it, and the pipeline
        /// requires the parameter.
        /// </param>
        /// <returns>
        /// A handled classification carrying <paramref name="response"/> as the failure
        /// reason, or <see cref="OutcomeClassification.Success"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="response"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// The response itself is the failure reason, so a retry's
        /// <c>onRetry</c> callback can read the status and the headers of the attempt that
        /// failed, and dispose the response it does not want to keep.
        /// </remarks>
        public OutcomeClassification Classify(HttpResponseMessage response, ResilienceContext context)
        {
            ArgumentNullException.ThrowIfNull(response);
            var transient = this.options.IsTransient?.Invoke(response) ?? IsDefaultTransient(response.StatusCode);
            return transient ? OutcomeClassification.Handled(response) : OutcomeClassification.Success;
        }

        /// <summary>
        /// Reads a response's <c>Retry-After</c> header, bounded by
        /// <see cref="HttpOutcomeClassifierOptions.MaxRetryAfter"/>.
        /// </summary>
        /// <param name="response">The response to read the header from.</param>
        /// <param name="now">
        /// The current time, used to turn an absolute <c>Retry-After</c> date into a delay.
        /// Pass a clock rather than letting the method read one, so the value is testable.
        /// </param>
        /// <returns>
        /// <see langword="null"/> when the response carries no header,
        /// <see cref="TimeSpan.Zero"/> when the header names a moment in the past, and
        /// otherwise the delay, capped at the configured maximum.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="response"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// Nothing in this package waits for this value on its own: the retry's
        /// <see cref="RetryOptions.DelayGenerator"/> is where a caller plugs it in, because
        /// a delay belongs to the policy and the header is only advice about it.
        /// </remarks>
        public TimeSpan? GetRetryAfter(HttpResponseMessage response, DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(response);
            var retryAfter = response.Headers.RetryAfter;
            if (retryAfter is null)
                return null;

            var delay = retryAfter.Delta ?? (retryAfter.Date - now);
            if (delay is null || delay <= TimeSpan.Zero)
                return TimeSpan.Zero;

            return delay > this.options.MaxRetryAfter ? this.options.MaxRetryAfter : delay;
        }

        private static bool IsDefaultTransient(HttpStatusCode statusCode)
        {
            return statusCode is HttpStatusCode.RequestTimeout or (HttpStatusCode)429 || (int)statusCode >= 500;
        }
    }
}
