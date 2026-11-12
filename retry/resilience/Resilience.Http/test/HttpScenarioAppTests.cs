using System.Net;

using Microsoft.AspNetCore.Mvc.Testing;

namespace Neotales.Resilience.Http.Tests
{


    public sealed class HttpScenarioAppTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly WebApplicationFactory<Program> factory;

        public HttpScenarioAppTests(WebApplicationFactory<Program> factory)
        {
            this.factory = factory;
        }

        [Fact]
        public async Task Scenario_reports_status_body_checksum_and_request_count()
        {
            using var client = this.factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, "/scenario/replay?status=503")
            {
                Content = new StringContent("body"),
            };
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("1", response.Headers.GetValues("X-Resilience-Request-Count").Single());
            Assert.NotEmpty(response.Headers.GetValues("X-Resilience-Body-Sha256").Single());
        }

        [Fact]
        public async Task Scenario_returns_scripted_status_sequence()
        {
            using var client = this.factory.CreateClient();
            using var first = await client.GetAsync("/scenario/sequence?statusSequence=503,200", TestContext.Current.CancellationToken);
            using var second = await client.GetAsync("/scenario/sequence?statusSequence=503,200", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        }

        [Fact]
        public async Task Scenario_releases_concurrent_barrier_participants()
        {
            using var client = this.factory.CreateClient();
            var firstTask = client.GetAsync("/scenario/barrier?barrier=2", TestContext.Current.CancellationToken);
            var secondTask = client.GetAsync("/scenario/barrier?barrier=2", TestContext.Current.CancellationToken);
            using var first = await firstTask;
            using var second = await secondTask;

            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        }
    }
}
