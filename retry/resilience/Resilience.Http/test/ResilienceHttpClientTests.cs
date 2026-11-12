using System.Net;

namespace Neotales.Resilience.Http.Tests
{


    public sealed class ResilienceHttpClientTests
    {
        [Fact]
        public void Is_idempotent_covers_the_six_methods_rfc_9110_defines()
        {
            // RFC 9110 §9.2.2 defines exactly six methods as safe and idempotent, and
            // the set is a default rather than a setting: a caller cannot extend it
            // without an Idempotency-Key or the unsafe opt-in. It is asserted one
            // method at a time so a change to the set is a failing test here rather
            // than a behaviour change nobody notices.
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Get));
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Head));
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Put));
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Delete));
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Options));
            Assert.True(ResilienceHttpClient.IsIdempotent(HttpMethod.Trace));

            Assert.False(ResilienceHttpClient.IsIdempotent(HttpMethod.Post));
            Assert.False(ResilienceHttpClient.IsIdempotent(HttpMethod.Patch));
            Assert.False(ResilienceHttpClient.IsIdempotent(new HttpMethod("PROPFIND")));
        }

        [Fact]
        public async Task Safe_request_retries_with_fresh_messages()
        {
            var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            using var invoker = new HttpMessageInvoker(handler);
            var client = new ResilienceHttpClient(invoker, new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 2 }));
            var created = 0;

            using var response = await client.SendAsync(
                () =>
            {
                created++;
                return new HttpRequestMessage(HttpMethod.Get, "https://example.test/");
            },
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, created);
            Assert.Equal(2, handler.RequestCount);
        }

        [Fact]
        public async Task Unsafe_request_is_not_retried_without_opt_in()
        {
            var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            using var invoker = new HttpMessageInvoker(handler);
            var client = new ResilienceHttpClient(invoker, new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 2 }));

            using var response = await client.SendAsync(
                () => new HttpRequestMessage(HttpMethod.Post, "https://example.test/"),
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(1, handler.RequestCount);
        }

        [Fact]
        public async Task Idempotency_key_allows_unsafe_request_retry()
        {
            var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            using var invoker = new HttpMessageInvoker(handler);
            var client = new ResilienceHttpClient(invoker, new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 2 }));

            using var response = await client.SendAsync(
                () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/");
                request.Headers.Add("Idempotency-Key", "test-key");
                return request;
            },
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, handler.RequestCount);
        }

        [Fact]
        public async Task Request_selector_can_disable_retry_for_a_request()
        {
            var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            using var invoker = new HttpMessageInvoker(handler);
            var retry = new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 2 });
            var noRetry = new RetryExecutor(new ResiliencePipeline(), new RetryOptions { MaxAttempts = 1 });
            var client = new ResilienceHttpClient(invoker, retry, retrySelector: _ => noRetry);

            using var response = await client.SendAsync(
                () => new HttpRequestMessage(HttpMethod.Get, "https://example.test/"),
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(1, handler.RequestCount);
        }

        private sealed class SequenceHandler : HttpMessageHandler
        {
            internal SequenceHandler(params HttpStatusCode[] statuses)
            {
                this.statuses = new(statuses);
            }

            private readonly Queue<HttpStatusCode> statuses;

            public int RequestCount
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.RequestCount++;
                return Task.FromResult(new HttpResponseMessage(this.statuses.Dequeue()));
            }
        }
    }
}
