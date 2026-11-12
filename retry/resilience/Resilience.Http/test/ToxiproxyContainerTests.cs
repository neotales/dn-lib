using System.Diagnostics;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Neotales.Resilience.Http.Tests
{


    /// <summary>
    /// The fault injection fixture: a real network fault in front of a real HTTP
    /// endpoint, so a retry and a timeout are measured rather than simulated.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A handler that returns a scripted status cannot show that a retry reached the
    /// server, and a sleep cannot show that a timeout fired at the right moment. Both of
    /// those need a transport that actually fails, which is what this fixture puts in
    /// front of an echo service.
    /// </para>
    /// <para>
    /// A missing Docker socket fails explicitly. When the socket exists,
    /// Testcontainers checks driver availability by starting the fixture.
    /// </para>
    /// <para>
    /// Readiness uses the HTTP control endpoint rather than a shell inside the
    /// shell-less image, and is bounded by a timeout.
    /// </para>
    /// </remarks>
    public sealed class ToxiproxyContainerTests
    {
        [Fact]
        public async Task Toxiproxy_container_starts_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithPortBinding(8474, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();

            await container.StartAsync(TestContext.Current.CancellationToken);

            Assert.True(container.State is TestcontainersStates.Running);
        }

        [Fact]
        public async Task Toxiproxy_can_create_proxy_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithPortBinding(8474, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await container.StartAsync(TestContext.Current.CancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(8474)}") };
            using var response = await client.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "scenario",
                    listen = "0.0.0.0:8666",
                    upstream = "example.test:80",
                },
                TestContext.Current.CancellationToken);

            response.EnsureSuccessStatusCode();
        }

        [Fact]
        public async Task Toxiproxy_can_add_latency_toxic_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithPortBinding(8474, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await container.StartAsync(TestContext.Current.CancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(8474)}") };
            using var proxy = await client.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "scenario",
                    listen = "0.0.0.0:8666",
                    upstream = "example.test:80",
                },
                TestContext.Current.CancellationToken);
            proxy.EnsureSuccessStatusCode();
            using var toxic = await client.PostAsJsonAsync(
                "/proxies/scenario/toxics",
                new
                {
                    name = "latency",
                    type = "latency",
                    stream = "downstream",
                    attributes = new
                    {
                        latency = 100,
                    },
                },
                TestContext.Current.CancellationToken);

            toxic.EnsureSuccessStatusCode();
        }

        [Fact]
        public async Task Toxiproxy_can_add_reset_toxic_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithPortBinding(8474, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await container.StartAsync(TestContext.Current.CancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(8474)}") };
            using var proxy = await client.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "scenario",
                    listen = "0.0.0.0:8666",
                    upstream = "example.test:80",
                },
                TestContext.Current.CancellationToken);
            proxy.EnsureSuccessStatusCode();
            using var toxic = await client.PostAsJsonAsync(
                "/proxies/scenario/toxics",
                new
                {
                    name = "reset",
                    type = "reset_peer",
                    stream = "downstream",
                    attributes = new
                    {
                        timeout = 0,
                    },
                },
                TestContext.Current.CancellationToken);

            toxic.EnsureSuccessStatusCode();
        }

        [Fact]
        public async Task Toxiproxy_applies_latency_to_downstream_service_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var network = new NetworkBuilder().Build();
            await using var echo = new ContainerBuilder("hashicorp/http-echo:1.0.0")
                .WithNetwork(network)
                .WithNetworkAliases("echo")
                .Build();
            await using var proxy = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithNetwork(network)
                .WithPortBinding(8474, true)
                .WithPortBinding(8666, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await echo.StartAsync(TestContext.Current.CancellationToken);
            await proxy.StartAsync(TestContext.Current.CancellationToken);

            using var control = new HttpClient { BaseAddress = new Uri($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8474)}") };
            using var created = await control.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "echo",
                    listen = "0.0.0.0:8666",
                    upstream = "echo:5678",
                },
                TestContext.Current.CancellationToken);
            created.EnsureSuccessStatusCode();
            using var toxic = await control.PostAsJsonAsync(
                "/proxies/echo/toxics",
                new
                {
                    name = "latency",
                    type = "latency",
                    stream = "downstream",
                    attributes = new
                    {
                        latency = 100,
                    },
                },
                TestContext.Current.CancellationToken);
            toxic.EnsureSuccessStatusCode();

            using var client = new HttpClient();
            var started = Stopwatch.GetTimestamp();
            using var response = await client.GetAsync($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8666)}", TestContext.Current.CancellationToken);

            response.EnsureSuccessStatusCode();
            Assert.True(Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(100));
        }

        [Fact]
        public async Task Resilience_client_retries_reset_proxy_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var network = new NetworkBuilder().Build();
            await using var echo = new ContainerBuilder("hashicorp/http-echo:1.0.0")
                .WithNetwork(network)
                .WithNetworkAliases("echo")
                .Build();
            await using var proxy = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithNetwork(network)
                .WithPortBinding(8474, true)
                .WithPortBinding(8666, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await echo.StartAsync(TestContext.Current.CancellationToken);
            await proxy.StartAsync(TestContext.Current.CancellationToken);

            using var control = new HttpClient { BaseAddress = new Uri($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8474)}") };
            using var created = await control.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "echo",
                    listen = "0.0.0.0:8666",
                    upstream = "echo:5678",
                },
                TestContext.Current.CancellationToken);
            created.EnsureSuccessStatusCode();
            using var toxic = await control.PostAsJsonAsync(
                "/proxies/echo/toxics",
                new
                {
                    name = "reset",
                    type = "reset_peer",
                    stream = "downstream",
                    attributes = new
                    {
                        timeout = 0,
                    },
                },
                TestContext.Current.CancellationToken);
            toxic.EnsureSuccessStatusCode();

            using var transport = new HttpClient();
            var client = new ResilienceHttpClient(transport, new RetryExecutor(new RetryOptions { MaxAttempts = 2 }));
            await Assert.ThrowsAsync<HttpRequestException>(async () => await client.SendAsync(
                () => new HttpRequestMessage(HttpMethod.Get, $"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8666)}"),
                cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Timeout_executor_times_out_proxy_latency_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var network = new NetworkBuilder().Build();
            await using var echo = new ContainerBuilder("hashicorp/http-echo:1.0.0")
                .WithNetwork(network)
                .WithNetworkAliases("echo")
                .Build();
            await using var proxy = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithNetwork(network)
                .WithPortBinding(8474, true)
                .WithPortBinding(8666, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await echo.StartAsync(TestContext.Current.CancellationToken);
            await proxy.StartAsync(TestContext.Current.CancellationToken);

            using var control = new HttpClient { BaseAddress = new Uri($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8474)}") };
            using var created = await control.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "echo",
                    listen = "0.0.0.0:8666",
                    upstream = "echo:5678",
                },
                TestContext.Current.CancellationToken);
            created.EnsureSuccessStatusCode();
            using var toxic = await control.PostAsJsonAsync(
                "/proxies/echo/toxics",
                new
                {
                    name = "latency",
                    type = "latency",
                    stream = "downstream",
                    attributes = new
                    {
                        latency = 200,
                    },
                },
                TestContext.Current.CancellationToken);
            toxic.EnsureSuccessStatusCode();

            using var transport = new HttpClient();
            var client = new ResilienceHttpClient(transport, new RetryExecutor(new RetryOptions { MaxAttempts = 1 }));
            var timeout = new TimeoutExecutor();
            var outcome = await timeout.ExecuteAsync(
                async context => await client.SendAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, $"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8666)}"),
                    cancellationToken: context.CancellationToken),
                TimeSpan.FromMilliseconds(20));

            Assert.Equal(OutcomeType.TimedOut, outcome.Type);
        }

        [Fact]
        public async Task Toxiproxy_recovers_after_latency_removal_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var network = new NetworkBuilder().Build();
            await using var echo = new ContainerBuilder("hashicorp/http-echo:1.0.0")
                .WithNetwork(network)
                .WithNetworkAliases("echo")
                .Build();
            await using var proxy = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithNetwork(network)
                .WithPortBinding(8474, true)
                .WithPortBinding(8666, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await echo.StartAsync(TestContext.Current.CancellationToken);
            await proxy.StartAsync(TestContext.Current.CancellationToken);

            using var control = new HttpClient { BaseAddress = new Uri($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8474)}") };
            using var created = await control.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "echo",
                    listen = "0.0.0.0:8666",
                    upstream = "echo:5678",
                },
                TestContext.Current.CancellationToken);
            created.EnsureSuccessStatusCode();
            using var toxic = await control.PostAsJsonAsync(
                "/proxies/echo/toxics",
                new
                {
                    name = "latency",
                    type = "latency",
                    stream = "downstream",
                    attributes = new
                    {
                        latency = 200,
                    },
                },
                TestContext.Current.CancellationToken);
            toxic.EnsureSuccessStatusCode();
            using var removed = await control.DeleteAsync("/proxies/echo/toxics/latency", TestContext.Current.CancellationToken);
            removed.EnsureSuccessStatusCode();

            using var client = new HttpClient();
            var started = Stopwatch.GetTimestamp();
            using var response = await client.GetAsync($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(8666)}", TestContext.Current.CancellationToken);

            response.EnsureSuccessStatusCode();
            Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromMilliseconds(200));
        }

        [Fact]
        public async Task Toxiproxy_can_add_bandwidth_toxic_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.12.0")
                .WithPortBinding(8474, true)
                .WithWaitStrategy(ControlEndpointReady())
                .Build();
            await container.StartAsync(TestContext.Current.CancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(8474)}") };
            using var proxy = await client.PostAsJsonAsync(
                "/proxies",
                new
                {
                    name = "scenario",
                    listen = "0.0.0.0:8666",
                    upstream = "example.test:80",
                },
                TestContext.Current.CancellationToken);
            proxy.EnsureSuccessStatusCode();
            using var toxic = await client.PostAsJsonAsync(
                "/proxies/scenario/toxics",
                new
                {
                    name = "bandwidth",
                    type = "bandwidth",
                    stream = "downstream",
                    attributes = new
                    {
                        rate = 1,
                    },
                },
                TestContext.Current.CancellationToken);

            toxic.EnsureSuccessStatusCode();
        }

        private static DotNet.Testcontainers.Configurations.IWaitForContainerOS ControlEndpointReady()
            => Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                request => request.ForPort(8474).ForPath("/version"),
                strategy => strategy.WithTimeout(TimeSpan.FromSeconds(30)));
    }
}
