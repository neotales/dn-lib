namespace Neotales.Resilience.Http
{

    /// <summary>
    /// Sends a request through a retry policy, and refuses to repeat one that is not safe
    /// to repeat.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The caller supplies a factory rather than a request, because a
    /// <see cref="HttpRequestMessage"/> cannot be sent twice: it is already marked as sent
    /// after the first attempt, and a request with a body has a stream that is at the end.
    /// A factory is what makes a second attempt possible at all.
    /// </para>
    /// <para>
    /// Whether a request may be retried is decided before anything is sent, from the method
    /// and the headers, and never from the outcome of the first attempt. A caller who knows
    /// their own endpoint is idempotent for a <c>POST</c> says so with
    /// <c>allowUnsafeRetries</c>, and a caller whose endpoint honours an
    /// <c>Idempotency-Key</c> sets the header. Everything else is sent exactly once.
    /// </para>
    /// <para>
    /// This is built over an <see cref="HttpMessageInvoker"/>, so it composes with an
    /// <see cref="HttpClient"/> and with a handler chain rather than replacing either. The
    /// <c>IHttpClientFactory</c> registration is in
    /// <c>Neotales.Extensions.Resilience.Http</c>.
    /// </para>
    /// </remarks>
    public sealed class ResilienceHttpClient
    {
        private readonly HttpMessageInvoker client;
        private readonly RetryExecutor retry;
        private readonly HttpOutcomeClassifier classifier;
        private readonly Func<HttpRequestMessage, RetryExecutor>? retrySelector;

        /// <summary>
        /// Initializes a new instance of the <see cref="ResilienceHttpClient"/> class.
        /// </summary>
        /// <param name="client">The invoker that actually sends the request.</param>
        /// <param name="retry">The policy used for a request no selector overrides.</param>
        /// <param name="classifier">
        /// Decides whether a response is a transient failure, or <see langword="null"/>
        /// for <see cref="HttpOutcomeClassifier"/> with its defaults.
        /// </param>
        /// <param name="retrySelector">
        /// Picks the policy per request, for a caller that has a cheap endpoint and an
        /// expensive one. Returning <see langword="null"/> is not allowed; return the
        /// default policy to mean it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="retry"/> is <see langword="null"/>.</exception>
        public ResilienceHttpClient(
            HttpMessageInvoker client,
            RetryExecutor retry,
            HttpOutcomeClassifier? classifier = null,
            Func<HttpRequestMessage, RetryExecutor>? retrySelector = null)
        {
            this.client = client;
            this.retry = retry;
            this.classifier = classifier ?? new HttpOutcomeClassifier();
            this.retrySelector = retrySelector;
        }

        /// <summary>
        /// Reports whether a method is safe to retry on its own.
        /// </summary>
        /// <param name="method">The method to test.</param>
        /// <returns>
        /// <see langword="true"/> for <c>GET</c>, <c>HEAD</c>, <c>PUT</c>,
        /// <c>DELETE</c>, <c>OPTIONS</c> and <c>TRACE</c>, and <see langword="false"/>
        /// otherwise.
        /// </returns>
        /// <remarks>
        /// <c>PUT</c> and <c>DELETE</c> are in the set because RFC 9110 defines them as
        /// idempotent: repeating them is defined to have the same effect as sending them
        /// once. A caller whose endpoint is not, overrides the decision with an
        /// <c>Idempotency-Key</c> rather than by shipping a different method.
        /// </remarks>
        public static bool IsIdempotent(HttpMethod method)
        {
            return method == HttpMethod.Get || method == HttpMethod.Head || method == HttpMethod.Put ||
                method == HttpMethod.Delete || method == HttpMethod.Options || method == HttpMethod.Trace;
        }

        /// <summary>
        /// Sends a request, repeating it through the policy while the response is
        /// transient.
        /// </summary>
        /// <param name="requestFactory">
        /// Builds the request for each attempt. It is called once per attempt, so the first
        /// call's message is not reused.
        /// </param>
        /// <param name="allowUnsafeRetries">
        /// Whether to retry a request this package would not otherwise retry. Only set it
        /// for a method the server treats as idempotent: this is the flag that can cause a
        /// <c>POST</c> to be sent twice.
        /// </param>
        /// <param name="cancellationToken">The token that cancels the request and every attempt.</param>
        /// <returns>
        /// The response of the first attempt that was not classified as transient, including
        /// the last one when the attempts run out. The caller owns it and should dispose it.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="requestFactory"/> is <see langword="null"/>.</exception>
        /// <exception cref="HttpRequestException">
        /// Every attempt failed to produce a response, and the last one did not throw an
        /// exception of its own.
        /// </exception>
        /// <remarks>
        /// A request that is not eligible for retry is sent once, outside the policy, and
        /// its response is returned whatever the status. The response of a failed attempt
        /// is disposed before the next one, so a retry loop does not leak a response per
        /// attempt; the response that is returned is the caller's to dispose.
        /// </remarks>
        public async ValueTask<HttpResponseMessage> SendAsync(
            Func<HttpRequestMessage> requestFactory,
            bool allowUnsafeRetries = false,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(requestFactory);
            var initialRequest = requestFactory();
            var canRetry = allowUnsafeRetries || IsIdempotent(initialRequest.Method) ||
                initialRequest.Headers.Contains("Idempotency-Key");
            if (!canRetry)
            {
                using (initialRequest)
                    return await this.client.SendAsync(initialRequest, cancellationToken).ConfigureAwait(false);
            }

            var context = new ResilienceContext(cancellationToken: cancellationToken);
            var selectedRetry = this.retrySelector?.Invoke(initialRequest) ?? this.retry;
            var useInitialRequest = true;
            var outcome = await selectedRetry.ExecuteAsync<HttpResponseMessage>(
                async _ =>
                {
                    var request = useInitialRequest ? initialRequest : requestFactory();
                    useInitialRequest = false;
                    try
                    {
                        return await this.client.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        request.Dispose();
                        throw;
                    }
                },
                context,
                this.classifier.Classify,
                static outcome =>
                {
                    outcome.Value?.Dispose();
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);

            if (outcome.IsSuccess || outcome.Value is not null)
                return outcome.Value!;

            throw outcome.Exception ?? new HttpRequestException("HTTP resilience operation failed.");
        }
    }
}
