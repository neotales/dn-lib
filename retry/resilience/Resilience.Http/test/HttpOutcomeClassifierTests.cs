using System.Net;
using System.Net.Http.Headers;

namespace Neotales.Resilience.Http.Tests
{


    public sealed class HttpOutcomeClassifierTests
    {
        [Theory]
        [InlineData(HttpStatusCode.RequestTimeout)]
        [InlineData((HttpStatusCode)429)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void Classify_handles_default_transient_responses(HttpStatusCode statusCode)
        {
            var result = new HttpOutcomeClassifier().Classify(new HttpResponseMessage(statusCode), new ResilienceContext());

            Assert.True(result.IsHandled);
        }

        [Fact]
        public void Classify_does_not_handle_ordinary_client_errors()
        {
            var result = new HttpOutcomeClassifier().Classify(new HttpResponseMessage(HttpStatusCode.BadRequest), new ResilienceContext());

            Assert.False(result.IsHandled);
        }

        [Fact]
        public void Retry_after_is_capped()
        {
            using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(10));
            var classifier = new HttpOutcomeClassifier(new HttpOutcomeClassifierOptions { MaxRetryAfter = TimeSpan.FromSeconds(30) });

            Assert.Equal(TimeSpan.FromSeconds(30), classifier.GetRetryAfter(response, DateTimeOffset.UnixEpoch));
        }
    }
}
