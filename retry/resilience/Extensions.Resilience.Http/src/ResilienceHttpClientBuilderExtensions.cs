using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Neotales.Resilience;
using Neotales.Resilience.Http;

namespace Neotales.Extensions.Resilience.Http
{

    /// <summary>
    /// Registers a named <see cref="System.Net.Http.HttpClient"/> that is protected by a
    /// named resilience pipeline.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pipeline is looked up by name when a request is made rather than when the client
    /// is built, so a configuration reload that replaces a pipeline reaches a client that
    /// was created before the reload, and a missing name is reported on the first request
    /// with the name in the message.
    /// </para>
    /// <para>
    /// The handler this adds is the outermost one in the chain, because that is the only
    /// position a retry can be correct from: a handler placed inside another one would see
    /// that handler's own failures, and a request that the caller appends its own handler
    /// for has to be replayed through it on every attempt, not once.
    /// </para>
    /// </remarks>
    public static class ResilienceHttpClientBuilderExtensions
    {
        /// <summary>
        /// Registers a named client whose pipeline is read from configuration.
        /// </summary>
        /// <param name="services">The collection to register into.</param>
        /// <param name="name">The client name, which is also the <c>IHttpClientFactory</c> name.</param>
        /// <param name="configuration">
        /// The configuration holding a <c>Resilience:HttpClients:&lt;name&gt;:Pipeline</c>
        /// key naming the pipeline.
        /// </param>
        /// <returns>The builder for the named client, so the caller can keep configuring it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// A missing key leaves the client unprotected rather than failing: the pipeline
        /// name is read once, at registration, and an operator who adds the key later gets a
        /// client that is not retried until the host restarts. A key that is present but
        /// names a pipeline that is not registered fails on the first request, with the name
        /// in the message.
        /// </remarks>
        public static IHttpClientBuilder AddResilienceHttpClient(this IServiceCollection services, string name, IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            return services.AddResilienceHttpClient(name, configuration[$"Resilience:HttpClients:{name}:Pipeline"]);
        }

        /// <summary>
        /// Registers a named client protected by a named pipeline.
        /// </summary>
        /// <param name="services">The collection to register into.</param>
        /// <param name="name">The client name, which is also the <c>IHttpClientFactory</c> name.</param>
        /// <param name="pipelineName">
        /// The name of the pipeline that protects the client, or <see langword="null"/> to
        /// register a client with no resilience at all.
        /// </param>
        /// <returns>The builder for the named client, so the caller can keep configuring it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="name"/> is <see langword="null"/>, empty or white space, or
        /// <paramref name="pipelineName"/> is empty or white space.
        /// </exception>
        /// <remarks>
        /// The pipeline's own classifier and options come from the registry, so the retry
        /// attempt count and the transient status set are the ones the pipeline was
        /// registered with rather than a second set declared here.
        /// </remarks>
        public static IHttpClientBuilder AddResilienceHttpClient(this IServiceCollection services, string name, string? pipelineName = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            var builder = services.AddHttpClient(name);
            if (pipelineName is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(pipelineName);
                builder.AddHttpMessageHandler(provider => new ResilienceHttpMessageHandler(
                    provider.GetRequiredService<ResiliencePipelineRegistry>(),
                    pipelineName));
            }

            return builder;
        }
    }

    /// <summary>
    /// The outermost handler in the chain: it resolves the pipeline by name, retries a
    /// replayable request through it, and passes anything it cannot replay straight on.
    /// </summary>
    /// <remarks>
    /// Internal because a caller registers the client rather than the handler: the chain
    /// position and the pipeline name are this type's decision, and a caller who added it
    /// by hand could put it in the wrong place.
    /// </remarks>
    internal sealed class ResilienceHttpMessageHandler : DelegatingHandler
    {
        private readonly ResiliencePipelineRegistry registry;
        private readonly string pipelineName;

        /// <summary>
        /// Initializes a new instance of the <see cref="ResilienceHttpMessageHandler"/> class.
        /// </summary>
        /// <param name="registry">The registry the pipeline is resolved from, per request.</param>
        /// <param name="pipelineName">The name of the pipeline that protects the client.</param>
        internal ResilienceHttpMessageHandler(ResiliencePipelineRegistry registry, string pipelineName)
        {
            this.registry = registry;
            this.pipelineName = pipelineName;
        }

        private readonly HttpOutcomeClassifier classifier = new();

        /// <summary>
        /// Sends a request, retrying it through the pipeline when it can be replayed.
        /// </summary>
        /// <param name="request">The request to send.</param>
        /// <param name="cancellationToken">The token that cancels the request and every attempt.</param>
        /// <returns>
        /// The response of the first attempt that was not classified as transient, including
        /// the last one when the attempts run out.
        /// </returns>
        /// <exception cref="KeyNotFoundException">
        /// No pipeline is registered under the name the client was registered with.
        /// </exception>
        /// <remarks>
        /// A request with a body is never replayed here, whatever its method, because a
        /// <see cref="System.Net.Http.HttpContent"/> may not be read twice and a clone of
        /// the message would carry a content stream that is already consumed. A caller who
        /// can rebuild the body registers a client whose own pipeline does it, through
        /// <c>Neotales.Resilience.Http</c>, where the request is a factory.
        /// </remarks>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!IsReplayable(request))
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

            var retry = new RetryExecutor(this.registry.GetRequired(this.pipelineName));
            var useOriginalRequest = true;
            var outcome = await retry.ExecuteAsync<HttpResponseMessage>(
                async _ =>
                {
                    var attempt = useOriginalRequest ? request : Clone(request);
                    useOriginalRequest = false;
                    return await base.SendAsync(attempt, cancellationToken).ConfigureAwait(false);
                },
                new ResilienceContext(cancellationToken: cancellationToken),
                this.classifier.Classify,
                static response =>
                {
                    response.Value?.Dispose();
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);

            if (outcome.IsSuccess || outcome.Value is not null)
                return outcome.Value!;

            throw outcome.Exception ?? new HttpRequestException("HTTP resilience operation failed.");
        }

        private static HttpRequestMessage Clone(HttpRequestMessage request)
        {
            var clone = new HttpRequestMessage(request.Method, request.RequestUri)
            {
                Version = request.Version,
                VersionPolicy = request.VersionPolicy,
            };
            foreach (var header in request.Headers)
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);

            return clone;
        }

        private static bool IsReplayable(HttpRequestMessage request)
        {
            return request.Content is null &&
                (ResilienceHttpClient.IsIdempotent(request.Method) || request.Headers.Contains("Idempotency-Key"));
        }
    }
}
