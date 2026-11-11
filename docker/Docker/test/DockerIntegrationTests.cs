using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

using Neotales.Ssh;

using ComponentModelWin32Exception = System.ComponentModel.Win32Exception;

namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Integration)]
    [Trait(DockerTestTraits.Requirement, DockerTestTraits.DockerDaemon)]
    public sealed class DockerIntegrationTests
    {
        [Fact]
        public async Task Ping_uses_the_configured_docker_transport_when_enabled()
        {
            RequireIntegrationTests();

            using var client = new DockerClientBuilder().Build();
            await client.System.PingAsync(TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Ping_uses_a_local_unix_socket_fixture_when_configured()
        {
            RequireIntegrationTests();
            var socket = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_UNIX_SOCKET");
            if (string.IsNullOrWhiteSpace(socket))
                Assert.Skip("Set DOCKER_INTEGRATION_UNIX_SOCKET to validate a local Unix socket fixture.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri($"unix://{socket}") });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
        }

        [Fact]
        [Trait(DockerTestTraits.Requirement, DockerTestTraits.RemoteFixture)]
        public async Task Ping_uses_a_tcp_tls_fixture_when_configured()
        {
            RequireIntegrationTests();
            var endpoint = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TLS_HOST");
            var certificatePath = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TLS_CERT_PATH");
            if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(certificatePath))
                Assert.Skip("Set DOCKER_INTEGRATION_TLS_HOST and DOCKER_INTEGRATION_TLS_CERT_PATH to validate a TCP/TLS fixture.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri(endpoint), UseTls = true, CertificatePath = certificatePath });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Requirement, DockerTestTraits.RemoteFixture)]
        public async Task Tls_proxy_fixture_connects_and_exchanges_websocket_data_when_configured()
        {
            RequireIntegrationTests();
            var endpoint = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TLS_HOST");
            var certificatePath = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TLS_CERT_PATH");
            var proxy = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TLS_PROXY");
            if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(certificatePath) || string.IsNullOrWhiteSpace(proxy))
                Assert.Skip("Set DOCKER_INTEGRATION_TLS_HOST, DOCKER_INTEGRATION_TLS_CERT_PATH, and DOCKER_INTEGRATION_TLS_PROXY to validate TLS CONNECT plus WebSocket streaming.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri(endpoint), UseTls = true, CertificatePath = certificatePath, Proxy = new System.Net.WebProxy(proxy) });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "printf tls-proxy-websocket-ok; sleep 30"] }, TestContext.Current.CancellationToken);
            try
            {
                await using var attached = await client.Containers.AttachContainerAsync(created.Id, new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket, Stream = true, StandardOutput = true }, TestContext.Current.CancellationToken);
                await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[128];
                var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);
                Assert.False(attached.IsMultiplexed);
                Assert.Equal("tls-proxy-websocket-ok", Encoding.UTF8.GetString(output, 0, read.Count));
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Linux)]
        public async Task Disposable_tls_dind_requires_client_certificates_and_streams_websocket_output()
        {
            RequireIntegrationTests();
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_TLS_DIND_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_TLS_DIND_INTEGRATION_TESTS=1 to run the disposable TLS Docker-in-Docker fixture.");
            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The disposable TLS Docker-in-Docker fixture requires Linux.");

            await using var fixture = await TlsDockerFixture.StartAsync(TestContext.Current.CancellationToken);
            using var client = await fixture.ConnectAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(
                new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "printf tls-dind-websocket-ok; sleep 30"] },
                TestContext.Current.CancellationToken);
            try
            {
                await using var attached = await client.Containers.AttachContainerAsync(
                    created.Id,
                    new ContainerAttachParameters
                    {
                        Transport = ContainerAttachTransport.WebSocket,
                        Stream = true,
                        StandardOutput = true,
                    },
                    TestContext.Current.CancellationToken);
                await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[128];
                var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);

                Assert.False(attached.IsMultiplexed);
                Assert.Equal("tls-dind-websocket-ok", Encoding.UTF8.GetString(output, 0, read.Count));
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Linux)]
        public async Task Disposable_tls_dind_through_connect_proxy_streams_websocket_output()
        {
            RequireIntegrationTests();
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_TLS_DIND_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_TLS_DIND_INTEGRATION_TESTS=1 to run the disposable TLS Docker-in-Docker fixture.");
            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The disposable TLS Docker-in-Docker fixture requires Linux.");

            await using var fixture = await TlsDockerFixture.StartAsync(TestContext.Current.CancellationToken);
            await using var proxy = await ConnectProxyFixture.StartAsync(fixture.Port, TestContext.Current.CancellationToken);
            using var client = new DockerClient(new DockerClientOptions
            {
                Endpoint = new Uri($"tcp://127.0.0.1:{fixture.Port}"),
                UseTls = true,
                CertificatePath = fixture.CertificateDirectory,
                Proxy = new WebProxy(proxy.Uri),
            });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "printf tls-connect-websocket-ok; sleep 30"] }, TestContext.Current.CancellationToken);
            try
            {
                await using var attached = await client.Containers.AttachContainerAsync(created.Id, new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket, Stream = true, StandardOutput = true }, TestContext.Current.CancellationToken);
                await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[128];
                var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);
                Assert.Equal("tls-connect-websocket-ok", Encoding.UTF8.GetString(output, 0, read.Count));
                Assert.True(proxy.ConnectCount > 0);
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(DockerTestTraits.Requirement, DockerTestTraits.RemoteFixture)]
        public async Task Ping_uses_an_ssh_fixture_when_configured()
        {
            RequireIntegrationTests();
            var endpoint = Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_SSH_HOST");
            if (string.IsNullOrWhiteSpace(endpoint))
                Assert.Skip("Set DOCKER_INTEGRATION_SSH_HOST to validate a Docker-over-SSH fixture.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri(endpoint) });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Windows)]
        [Trait(DockerTestTraits.Requirement, DockerTestTraits.DockerDaemon)]
        public async Task Windows_named_pipe_runs_a_daemon_operation_and_hijacked_attachment()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_NAMED_PIPE_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_NAMED_PIPE_INTEGRATION_TESTS=1 to run the Windows named-pipe Docker fixture.");
            Assert.SkipWhen(!OperatingSystem.IsWindows(), "The named-pipe Docker fixture requires Windows.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("npipe://./pipe/docker_engine") });
            await client.System.PingAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "read input; printf named-pipe-hijack-$input"] }, TestContext.Current.CancellationToken);
            try
            {
                await using (var attached = await client.Containers.AttachContainerAsync(
                    created.Id,
                    new ContainerAttachParameters
                    {
                        Transport = ContainerAttachTransport.Hijack,
                        Stream = true,
                        StandardInput = true,
                        StandardOutput = true,
                    },
                    TestContext.Current.CancellationToken))
                {
                    await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                    await attached.WriteAsync(Encoding.UTF8.GetBytes("ok\n"), TestContext.Current.CancellationToken);
                    await attached.FlushAsync(TestContext.Current.CancellationToken);
                    var output = new byte[128];
                    var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);

                    Assert.True(attached.IsMultiplexed);
                    Assert.Equal(ContainerLogSource.StandardOutput, read.Stream);
                    Assert.Equal("named-pipe-hijack-", Encoding.UTF8.GetString(output, 0, read.Count));
                }
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Linux)]
        public async Task WebSocket_attach_streams_multiplexed_output_over_the_local_unix_daemon()
        {
            RequireIntegrationTests();
            Assert.SkipWhen(!OperatingSystem.IsLinux() || !File.Exists("/var/run/docker.sock"), "The WebSocket attachment fixture requires the local Unix Docker socket.");

            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("unix:///var/run/docker.sock") });
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "printf websocket-ok; sleep 1"] }, TestContext.Current.CancellationToken);
            try
            {
                await using var attached = await client.Containers.AttachContainerAsync(
                    created.Id,
                    new ContainerAttachParameters
                    {
                        Transport = ContainerAttachTransport.WebSocket,
                        Stream = true,
                        StandardOutput = true,
                    },
                    TestContext.Current.CancellationToken);
                await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[64];
                var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);

                Assert.Equal(ContainerLogSource.StandardOutput, read.Stream);
                Assert.Equal("websocket-ok", Encoding.UTF8.GetString(output, 0, read.Count));
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Linux)]
        public void Managed_ssh_transport_reaches_the_daemon_and_supports_streaming_and_hijacking()
        {
            // Expects: a client whose endpoint is `ssh://` reaches the daemon
            // through an in-process SSH client rather than an OpenSSH process,
            // and that the connection still carries the streaming and the
            // connection hijacking the Engine API needs: a pull reports progress
            // frames, an attach over a websocket is not multiplexed, and an exec
            // writes to the same stream.
            //
            // The members the expectation named are not on the surface, so the
            // expectation is a comment: `DockerClientBuilder.WithSshTransport`,
            // `DockerSshTransportBackend` and `SshClientConfig` were the managed
            // backend's entry points and they are gone, because `Neotales.Ssh`
            // as published in this repository carries the formats, the options
            // and the agent protocol and no client that opens a connection. The
            // gap is item 1 of `.agents/findings-docker-rest.md` and carries a
            // `Not supported` row in the compatibility table. The native OpenSSH
            // backend, which is what an `ssh://` endpoint uses, is covered by
            // `Native_openssh_transport_uses_host_key_and_identity_configuration_for_daemon_streaming`
            // below.
            Assert.Skip(
                "Known gap, recorded in .agents/findings-docker-rest.md item 1: the managed SSH client is not part of the published Neotales.Ssh surface.");
        }

        [Fact]
        [Trait(DockerTestTraits.Kind, DockerTestTraits.E2E)]
        [Trait(DockerTestTraits.LongRunning, "true")]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Linux)]
        public async Task Native_openssh_transport_uses_host_key_and_identity_configuration_for_daemon_streaming()
        {
            RequireIntegrationTests();
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_SSH_SOCKET_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_SSH_SOCKET_INTEGRATION_TESTS=1 to allow the self-contained fixture to mount the local Docker socket.");
            Assert.SkipWhen(!OperatingSystem.IsLinux() || !File.Exists("/var/run/docker.sock"), "The self-contained Docker-over-SSH fixture requires Linux and /var/run/docker.sock.");
            Assert.SkipWhen(!CommandExists("ssh") || !CommandExists("ssh-keygen"), "The native OpenSSH fixture requires ssh and ssh-keygen.");

            await using var fixture = await DockerOverSshFixture.StartAsync(TestContext.Current.CancellationToken);
            using var sshConfiguration = await fixture.CreateNativeOpenSshConfigurationAsync(TestContext.Current.CancellationToken);
            using var client = new DockerClientBuilder()
                .WithEndpoint(new Uri("ssh://neotales-docker-fixture"))
                .WithNativeSshConfigurationFile(sshConfiguration.Path)
                .Build();

            await client.System.PingAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            var created = await client.Containers.CreateContainerAsync(
                new CreateContainerParameters { Image = "alpine:3.22", Command = ["sh", "-c", "printf native-ssh-ok; sleep 30"] },
                TestContext.Current.CancellationToken);
            try
            {
                await using var attached = await client.Containers.AttachContainerAsync(
                    created.Id,
                    new ContainerAttachParameters
                    {
                        Transport = ContainerAttachTransport.WebSocket,
                        Stream = true,
                        StandardOutput = true,
                    },
                    TestContext.Current.CancellationToken);
                await client.Containers.StartContainerAsync(created.Id, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[128];
                var read = await attached.ReadOutputAsync(output, TestContext.Current.CancellationToken);

                Assert.False(attached.IsMultiplexed);
                Assert.Equal("native-ssh-ok", Encoding.UTF8.GetString(output, 0, read.Count));
            }
            finally
            {
                await client.Containers.RemoveContainerAsync(created.Id, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        private static void RequireIntegrationTests()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_INTEGRATION_TESTS=1 to run Docker daemon integration tests.");
        }

        private static bool CommandExists(string command)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(command, "-V") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
                return process is not null && process.WaitForExit(5000);
            }
            catch (ComponentModelWin32Exception)
            {
                return false;
            }
        }

        private sealed class TlsDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;
            private readonly string certificateDirectory;
            private readonly int port;

            internal TlsDockerFixture(IContainer container, string certificateDirectory, int port)
            {
                this.container = container;
                this.certificateDirectory = certificateDirectory;
                this.port = port;
            }

            public int Port
                => this.port;

            public string CertificateDirectory
                => this.certificateDirectory;

            public static async Task<TlsDockerFixture> StartAsync(CancellationToken cancellationToken)
            {
                var certificateDirectory = Path.Combine(Path.GetTempPath(), $"neotales-docker-tls-{Guid.NewGuid():N}");
                Directory.CreateDirectory(certificateDirectory);
                var container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithPortBinding(2376, true)
                    .WithBindMount(certificateDirectory, "/certs", AccessMode.ReadWrite)
                    .WithEnvironment("DOCKER_TLS_CERTDIR", "/certs")
                    .Build();
                try
                {
                    await container.StartAsync(cancellationToken).ConfigureAwait(false);
                    var clientDirectory = Path.Combine(certificateDirectory, "client");
                    var requiredCertificates = new[] { "ca.pem", "cert.pem", "key.pem" };
                    for (var attempt = 0; attempt < 150; attempt++)
                    {
                        if (requiredCertificates.All(file => File.Exists(Path.Combine(clientDirectory, file))))
                        {
                            try
                            {
                                // File existence is not enough: docker:dind creates the three
                                // PEM files while its entrypoint is still generating keys.
                                using var clientCertificate = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPemFile(
                                    Path.Combine(clientDirectory, "cert.pem"),
                                    Path.Combine(clientDirectory, "key.pem"));
                                if (!clientCertificate.HasPrivateKey)
                                    throw new System.Security.Cryptography.CryptographicException("Client certificate has no private key.");
                            }
                            catch (System.Security.Cryptography.CryptographicException)
                            {
                                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                                continue;
                            }

                            // docker:dind creates these files as root. The test process needs
                            // read access for TLS and write access to reclaim this short-lived
                            // host-mounted directory after the daemon stops.
                            var permissions = await container.ExecAsync(
                                ["sh", "-c", "find /certs -type d -exec chmod a+rwx {} + && find /certs -type f -exec chmod a+rw {} +"],
                                cancellationToken).ConfigureAwait(false);
                            if (permissions.ExitCode != 0)
                                throw new InvalidOperationException($"Unable to expose disposable TLS client certificates: {permissions.Stderr}");
                            return new TlsDockerFixture(container, clientDirectory, container.GetMappedPublicPort(2376));
                        }

                        await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                    }

                    throw new TimeoutException("Nested TLS Docker daemon did not create client certificates.");
                }
                catch
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    if (Directory.Exists(certificateDirectory))
                        Directory.Delete(certificateDirectory, true);
                    throw;
                }
            }

            public async Task<DockerClient> ConnectAsync(CancellationToken cancellationToken)
            {
                var client = new DockerClient(new DockerClientOptions
                {
                    Endpoint = new Uri($"tcp://127.0.0.1:{this.port}"),
                    UseTls = true,
                    CertificatePath = this.certificateDirectory,
                });
                try
                {
                    for (var attempt = 0; attempt < 150; attempt++)
                    {
                        try
                        {
                            await client.System.PingAsync(cancellationToken).ConfigureAwait(false);
                            return client;
                        }
                        catch (HttpRequestException)
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                        }
                    }

                    throw new TimeoutException("Nested TLS Docker daemon did not accept authenticated client requests.");
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
                if (Directory.Exists(this.certificateDirectory))
                    Directory.Delete(this.certificateDirectory, true);
            }
        }

        private sealed class ConnectProxyFixture : IAsyncDisposable
        {
            private readonly TcpListener listener;
            private readonly int targetPort;

            internal ConnectProxyFixture(TcpListener listener, int targetPort)
            {
                this.listener = listener;
                this.targetPort = targetPort;
                this.Uri = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
            }

            private readonly CancellationTokenSource shutdown = new();

            private Task acceptLoop = Task.CompletedTask;

            private int connectCount;

            public Uri Uri
            {
                get;
            }

            public int ConnectCount
                => Volatile.Read(ref this.connectCount);

            public static Task<ConnectProxyFixture> StartAsync(int targetPort, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                var fixture = new ConnectProxyFixture(listener, targetPort);
                fixture.acceptLoop = fixture.AcceptAsync();
                return Task.FromResult(fixture);
            }

            public async ValueTask DisposeAsync()
            {
                this.shutdown.Cancel();
                this.listener.Stop();
                await this.acceptLoop.ConfigureAwait(false);
                this.shutdown.Dispose();
            }

            private static async Task<string> ReadHeadersAsync(NetworkStream stream, CancellationToken cancellationToken)
            {
                var bytes = new List<byte>();
                var single = new byte[1];
                while (bytes.Count < 16 * 1024)
                {
                    if (await stream.ReadAsync(single, cancellationToken).ConfigureAwait(false) == 0)
                        throw new IOException("CONNECT client closed without headers.");
                    bytes.Add(single[0]);
                    if (bytes.Count >= 4 && bytes[^4] == '\r' && bytes[^3] == '\n' && bytes[^2] == '\r' && bytes[^1] == '\n')
                        return Encoding.ASCII.GetString(bytes.ToArray());
                }

                throw new IOException("CONNECT client sent oversized headers.");
            }

            private async Task AcceptAsync()
            {
                try
                {
                    while (!this.shutdown.IsCancellationRequested)
                    {
                        var client = await this.listener.AcceptTcpClientAsync(this.shutdown.Token).ConfigureAwait(false);
                        _ = Task.Run(() => this.TunnelAsync(client, this.shutdown.Token));
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }

            private async Task TunnelAsync(TcpClient client, CancellationToken cancellationToken)
            {
                using (client)
                using (var upstream = new TcpClient())
                {
                    var clientStream = client.GetStream();
                    var request = await ReadHeadersAsync(clientStream, cancellationToken).ConfigureAwait(false);
                    if (!request.StartsWith("CONNECT 127.0.0.1:", StringComparison.Ordinal))
                        return;
                    Interlocked.Increment(ref this.connectCount);
                    await upstream.ConnectAsync(IPAddress.Loopback, this.targetPort, cancellationToken).ConfigureAwait(false);
                    var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                    await clientStream.WriteAsync(response, cancellationToken).ConfigureAwait(false);
                    await clientStream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    var upstreamStream = upstream.GetStream();
                    await Task.WhenAny(clientStream.CopyToAsync(upstreamStream, cancellationToken), upstreamStream.CopyToAsync(clientStream, cancellationToken)).ConfigureAwait(false);
                }
            }
        }

        private sealed class DockerOverSshFixture : IAsyncDisposable
        {
            private readonly IContainer container;

            internal DockerOverSshFixture(IContainer container, int port)
            {
                this.container = container;
                this.Port = port;
            }

            public const string Password = "password";

            public int Port
            {
                get;
            }

            public IContainer Container
                => this.container;

            public static async Task<DockerOverSshFixture> StartAsync(CancellationToken cancellationToken)
            {
                var container = new ContainerBuilder("lscr.io/linuxserver/openssh-server:latest")
                    .WithPortBinding(2222, true)
                    .WithBindMount("/var/run/docker.sock", "/var/run/docker.sock")
                    .WithEnvironment("PUID", "1000")
                    .WithEnvironment("PGID", "1000")
                    .WithEnvironment("USER_NAME", "test")
                    .WithEnvironment("USER_PASSWORD", Password)
                    .WithEnvironment("PASSWORD_ACCESS", "true")
                    .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(2222))
                    .Build();
                await container.StartAsync(cancellationToken).ConfigureAwait(false);
                var setup = await container.ExecAsync(
                    [
                        "sh",
                        "-lc",
                        "socket_group=$(stat -c '%g' /var/run/docker.sock) && group_name=$(awk -F: -v gid=\"$socket_group\" '$3 == gid { print $1; exit }' /etc/group) && if [ -z \"$group_name\" ]; then group_name=docker-socket; addgroup -g \"$socket_group\" \"$group_name\"; fi && addgroup test \"$group_name\" && printf '%s\\n' '#!/bin/sh' 'if [ \"$1\" = system ] && [ \"$2\" = dial-stdio ]; then exec nc -U /var/run/docker.sock; fi' 'printf \\\"docker wrapper only supports system dial-stdio\\\\n\\\" >&2' 'exit 64' > /usr/local/bin/docker && chmod +x /usr/local/bin/docker && s6-svc -r /run/s6-rc/servicedirs/svc-openssh-server",
                    ],
                    cancellationToken).ConfigureAwait(false);
                if (setup.ExitCode != 0)
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    throw new InvalidOperationException($"Unable to configure the Docker-over-SSH fixture: {setup.Stderr}");
                }

                for (var attempt = 0; attempt < 20; attempt++)
                {
                    var probe = await container.ExecAsync(["sh", "-lc", "nc -z 127.0.0.1 2222"], cancellationToken).ConfigureAwait(false);
                    if (probe.ExitCode == 0)
                        return new DockerOverSshFixture(container, container.GetMappedPublicPort(2222));

                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }

                await container.DisposeAsync().ConfigureAwait(false);
                throw new InvalidOperationException("The Docker-over-SSH fixture did not become ready after restarting SSH.");
            }

            public ValueTask DisposeAsync()
                => this.container.DisposeAsync();

            public async Task<NativeOpenSshConfiguration> CreateNativeOpenSshConfigurationAsync(CancellationToken cancellationToken)
            {
                var directory = Path.Combine(Path.GetTempPath(), $"neotales-docker-openssh-{Guid.NewGuid():N}");
                Directory.CreateDirectory(directory);
                var identityPath = Path.Combine(directory, "id_ed25519");
                try
                {
                    using var keygen = Process.Start(new ProcessStartInfo("ssh-keygen")
                    {
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        ArgumentList = { "-q", "-t", "ed25519", "-N", string.Empty, "-f", identityPath },
                    }) ?? throw new InvalidOperationException("Unable to start ssh-keygen.");
                    await keygen.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                    if (keygen.ExitCode != 0)
                        throw new InvalidOperationException($"ssh-keygen failed: {await keygen.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false)}");

                    var publicKey = Convert.ToBase64String(await File.ReadAllBytesAsync(identityPath + ".pub", cancellationToken).ConfigureAwait(false));
                    var authorization = await this.container.ExecAsync(
                        ["sh", "-lc", $"home=$(getent passwd test | cut -d: -f6) && install -d -m 700 -o test -g test \"$home/.ssh\" && echo '{publicKey}' | base64 -d >> \"$home/.ssh/authorized_keys\" && chown test:test \"$home/.ssh/authorized_keys\" && chmod 600 \"$home/.ssh/authorized_keys\""],
                        cancellationToken).ConfigureAwait(false);
                    if (authorization.ExitCode != 0)
                        throw new InvalidOperationException($"Unable to authorize native OpenSSH fixture key: {authorization.Stderr}");

                    var configPath = Path.Combine(directory, "config");
                    var config = $"""
                        Host neotales-docker-fixture
                          HostName 127.0.0.1
                          Port {this.Port}
                          User test
                          IdentityFile {identityPath}
                          IdentitiesOnly yes
                          UserKnownHostsFile {Path.Combine(directory, "known_hosts")}
                          GlobalKnownHostsFile none
                          StrictHostKeyChecking accept-new
                          BatchMode yes
                        """;
                    await File.WriteAllTextAsync(configPath, config, cancellationToken).ConfigureAwait(false);
                    return new NativeOpenSshConfiguration(directory, configPath);
                }
                catch
                {
                    Directory.Delete(directory, true);
                    throw;
                }
            }
        }

        private sealed class NativeOpenSshConfiguration : IDisposable
        {
            private readonly string directory;

            internal NativeOpenSshConfiguration(string directory, string path)
            {
                this.directory = directory;
                this.Path = path;
            }

            public string Path
            {
                get;
            }

            public void Dispose()
            {
                if (Directory.Exists(this.directory))
                    Directory.Delete(this.directory, true);
            }
        }
    }
}
