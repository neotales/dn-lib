using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;


namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerClientBuilderTests
    {
        private static readonly Lock environmentLock = new();

        [Fact]
        public void Build_uses_explicit_endpoint_and_options()
        {
            var endpoint = new Uri("http://localhost:2375");
            var apiVersion = new Version(1, 56);
            using var client = new DockerClientBuilder()
                .WithEndpoint(endpoint)
                .WithApiVersion(apiVersion)
                .WithTimeout(TimeSpan.FromSeconds(30))
                .Build();

            Assert.Equal(endpoint, client.Options.Endpoint);
            Assert.Equal(apiVersion, client.Options.ApiVersion);
            Assert.Equal(TimeSpan.FromSeconds(30), client.Options.Timeout);
        }

        [Fact]
        public void Public_options_constructor_preserves_explicit_transport_configuration()
        {
            using var client = new DockerClient(new DockerClientOptions
            {
                Endpoint = new Uri("tcp://docker.example:2375"),
                UseTls = false,
                ApiVersion = new Version(1, 56),
            });

            Assert.Equal(new Uri("tcp://docker.example:2375"), client.Options.Endpoint);
            Assert.False(client.Options.UseTls);
            Assert.Null(client.Options.CertificatePath);
        }

        [Fact]
        public void Build_preserves_native_openssh_configuration_file()
        {
            using var client = new DockerClientBuilder()
                .WithEndpoint(new Uri("ssh://docker.example"))
                .WithNativeSshConfigurationFile("/tmp/docker-ssh-config")
                .Build();

            Assert.Equal("/tmp/docker-ssh-config", client.Options.NativeSshConfigurationFile);
        }

        [Fact]
        public void Native_ssh_transport_limits_connections_to_one()
        {
            // An `ssh://` endpoint is reached through the system OpenSSH
            // executable, matching the Docker CLI, and one dial-stdio connection
            // is all of them: a second OpenSSH process would be a second
            // authentication and a second multiplexed connection to one daemon.
            var options = new DockerClientOptions
            {
                Endpoint = new Uri("ssh://docker.example"),
            };

            using var handler = Assert.IsType<SocketsHttpHandler>(
                DockerTransport.CreateHandler(options));

            Assert.Equal(1, handler.MaxConnectionsPerServer);
        }

        [Fact]
        public void Native_ssh_destination_is_separated_from_options()
        {
            ProcessStartInfo start = DockerTransport.CreateNativeSshStartInfo(
                new Uri("ssh://-oProxyCommand%3Dtouch%20%2Ftmp%2Fpwn@docker.example"),
                configurationFile: null);

            string[] arguments = start.ArgumentList.ToArray();
            int separator = Array.IndexOf(arguments, "--");
            int destination = Array.IndexOf(
                arguments,
                "-oProxyCommand=touch /tmp/pwn@docker.example");
            Assert.True(separator >= 0);
            Assert.True(destination > separator);
        }

        [Fact]
        public void WithTimeout_rejects_non_positive_finite_values()
        {
            var builder = new DockerClientBuilder();

            Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithTimeout(TimeSpan.Zero));
        }

        [Fact]
        public async Task Operations_negotiate_the_highest_supported_version_once()
        {
            using var handler = new RecordingHandler(content: "{\"Version\":\"29.8.1\",\"ApiVersion\":\"1.58\",\"MinAPIVersion\":\"1.24\"}");
            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("http://docker.example/") }, handler);

            await client.System.PingAsync(TestContext.Current.CancellationToken);
            await client.System.PingAsync(TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/version", "http://docker.example/v1.56/_ping", "http://docker.example/v1.56/_ping"],
                handler.RequestUris);
        }

        [Fact]
        public async Task Negotiation_rejects_a_daemon_with_no_mutually_supported_version()
        {
            using var handler = new RecordingHandler(content: "{\"Version\":\"29.8.1\",\"ApiVersion\":\"1.58\",\"MinAPIVersion\":\"1.57\"}");
            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("http://docker.example/") }, handler);

            var error = await Assert.ThrowsAsync<DockerConfigurationException>(() => client.System.PingAsync(TestContext.Current.CancellationToken));

            Assert.Contains("no mutually supported version", error.Message);
            Assert.Equal(["http://docker.example/version"], handler.RequestUris);
        }

        [Fact]
        public async Task Explicit_api_version_disables_version_negotiation()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 55) },
                handler);

            await client.System.PingAsync(TestContext.Current.CancellationToken);

            Assert.Equal(["http://docker.example/v1.55/_ping"], handler.RequestUris);
        }

        [Fact]
        public void Api_contract_inventory_matches_public_operation_families_and_follow_up_issues()
        {
            var publicFamilies = typeof(DockerClient).GetProperties()
                .Where(property => property.PropertyType.IsInterface && property.PropertyType.Name.EndsWith("Operations", StringComparison.Ordinal))
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(new Version(1, 56), DockerEngineApiContract.MaximumVersion);
            Assert.Equal("20beedbee6f675d25dfa6781d3eef752b1bf8d7d", DockerEngineApiContract.OpenApiSpecificationRevision);
            Assert.Equal(publicFamilies, DockerEngineApiContract.SupportedOperationFamilies.Order(StringComparer.Ordinal).ToArray());
            Assert.All(DockerEngineApiContract.DeferredOperations, deferred => Assert.True(deferred.Value > 0));
        }

        [Fact]
        public void Build_uses_docker_api_version_override_without_negotiation()
        {
            lock (environmentLock)
            {
                using (new EnvironmentScope(("DOCKER_API_VERSION", "1.55")))
                using (var client = new DockerClientBuilder().WithEndpoint(new Uri("http://docker.example/")).Build())
                {
                    Assert.Equal(new Version(1, 55), client.Options.ApiVersion);
                }
            }
        }

        [Fact]
        public async Task Create_container_supports_v1_56_umask()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            await client.Containers.CreateContainerAsync(
                new CreateContainerParameters
                {
                    Image = "alpine:3.22",
                    HostConfig = new ContainerHostConfig { Umask = "0022" },
                },
                TestContext.Current.CancellationToken);

            Assert.Equal("http://docker.example/v1.56/containers/create", handler.RequestUris.Single());
            Assert.Contains("\"HostConfig\":{\"Umask\":\"0022\"}", handler.RequestBodies.Single());
        }

        [Fact]
        public async Task Delete_image_escapes_the_name_and_deserializes_response()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var deletedImages = await client.Images.DeleteImageAsync(
                "repository/image:latest",
                new ImageDeleteParameters { Force = true, NoPrune = true },
                TestContext.Current.CancellationToken);

            Assert.Equal("http://docker.example/v1.56/images/repository%2Fimage%3Alatest?force=true&noprune=true", handler.RequestUris.Single());
            Assert.Equal("sha256:image-id", deletedImages.Single().Deleted);
        }

        [Fact]
        public async Task Search_images_serializes_term_and_limit()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var images = await client.Images.SearchImagesAsync(
                new ImagesSearchParameters { Term = "alpine linux", Limit = 5 },
                TestContext.Current.CancellationToken);

            Assert.Equal("http://docker.example/v1.56/images/search?term=alpine%20linux&limit=5", handler.RequestUris.Single());
            Assert.Equal("library/alpine", images.Single().Name);
        }

        [Fact]
        public async Task Image_management_operations_use_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var image = await client.Images.InspectImageAsync("repository/image:latest", TestContext.Current.CancellationToken);
            var history = await client.Images.GetImageHistoryAsync("repository/image:latest", TestContext.Current.CancellationToken);
            await client.Images.TagImageAsync("repository/image:latest", new ImageTagParameters { Repository = "example/tagged", Tag = "1.0", Force = true }, TestContext.Current.CancellationToken);
            var pruned = await client.Images.PruneImagesAsync(new ImagePruneParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["dangling"] = ["true"] } }, TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/images/repository%2Fimage%3Alatest/json", "http://docker.example/v1.56/images/repository%2Fimage%3Alatest/history", "http://docker.example/v1.56/images/repository%2Fimage%3Alatest/tag?repo=example%2Ftagged&tag=1.0&force=true", "http://docker.example/v1.56/images/prune?filters=%7B%22dangling%22%3A%5B%22true%22%5D%7D"],
                handler.RequestUris);
            Assert.Equal("image-id", image.Id);
            Assert.Equal("layer-id", history.Single().Id);
            Assert.Equal(123, pruned.SpaceReclaimed);
        }

        [Fact]
        public async Task Pull_image_streams_progress_and_sends_registry_authentication()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var updates = new List<ImagePullResponse>();
            await foreach (var update in client.Images.PullImageAsync(
                new ImagePullParameters
                {
                    FromImage = "registry.example/alpine",
                    Tag = "3.22",
                    Platform = "linux/amd64",
                    Authentication = new RegistryAuthentication
                    {
                        Username = "octo",
                        Password = "secret",
                        ServerAddress = "registry.example",
                    },
                },
                TestContext.Current.CancellationToken))
            {
                updates.Add(update);
            }

            Assert.Equal(
                "http://docker.example/v1.56/images/create?fromImage=registry.example%2Falpine&tag=3.22&platform=linux%2Famd64",
                handler.RequestUris.Single());
            Assert.Equal(
                Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"username\":\"octo\",\"password\":\"secret\",\"serveraddress\":\"registry.example\",\"identitytoken\":null,\"registrytoken\":null}")),
                handler.RequestHeaders.Single()["X-Registry-Auth"]);
            Assert.Equal(["Pulling fs layer", "Download complete"], updates.Select(update => update.Status));
        }

        [Fact]
        public async Task Registry_session_uses_caller_provider_without_persisting_credentials()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            var provider = new RecordingRegistryCredentialProvider();
            using var session = client.CreateRegistrySession("registry.example", provider);

            var login = await session.LoginAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(session.CreatePullParameters("registry.example/alpine", "3.22"), TestContext.Current.CancellationToken))
            {
            }

            Assert.Equal("Login Succeeded", login.Status);
            Assert.True(session.IsLoggedIn);
            Assert.Equal(["registry.example"], provider.Requests);
            Assert.Equal("http://docker.example/v1.56/auth", handler.RequestUris[0]);
            Assert.Equal("http://docker.example/v1.56/images/create?fromImage=registry.example%2Falpine&tag=3.22", handler.RequestUris[1]);
            Assert.DoesNotContain("secret", session.ToString(), StringComparison.Ordinal);
            session.Logout();
            Assert.False(session.IsLoggedIn);
            Assert.Throws<DockerConfigurationException>(() => session.CreatePushParameters());
        }

        [Fact]
        public async Task Container_logs_demultiplex_standard_output_and_error()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var payloads = new List<string>();
            var streams = new List<ContainerLogSource>();
            ContainerLogFrame? firstFrame = null;
            await foreach (var frame in client.Containers.GetLogsAsync(
                "container/id",
                new ContainerLogsParameters
                {
                    Follow = true,
                    StandardOutput = true,
                    StandardError = true,
                    Timestamps = true,
                    Tail = 10,
                },
                TestContext.Current.CancellationToken))
            {
                if (firstFrame is null)
                    firstFrame = frame;
                else
                    Assert.Same(firstFrame, frame);

                streams.Add(frame.Stream);
                payloads.Add(Encoding.UTF8.GetString(frame.Payload.Span));
            }

            Assert.Equal(
                "http://docker.example/v1.56/containers/container%2Fid/logs?follow=true&stdout=true&stderr=true&timestamps=true&tail=10",
                handler.RequestUris.Single());
            Assert.Equal([ContainerLogSource.StandardOutput, ContainerLogSource.StandardError], streams);
            Assert.Equal(["hello\n", "error\n"], payloads);
        }

        [Fact]
        public async Task Container_lifecycle_operations_use_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            Assert.True(await client.Containers.PauseContainerAsync("container/id", TestContext.Current.CancellationToken));
            Assert.True(await client.Containers.UnpauseContainerAsync("container/id", TestContext.Current.CancellationToken));
            Assert.True(await client.Containers.RestartContainerAsync("container/id", new ContainerRestartParameters { WaitBeforeKillSeconds = 15 }, TestContext.Current.CancellationToken));
            await client.Containers.KillContainerAsync("container/id", new ContainerKillParameters { Signal = "SIGKILL" }, TestContext.Current.CancellationToken);
            await client.Containers.RenameContainerAsync("container/id", "renamed", TestContext.Current.CancellationToken);
            var waited = await client.Containers.WaitContainerAsync("container/id", new ContainerWaitParameters { Condition = "next-exit" }, TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/containers/container%2Fid/pause", "http://docker.example/v1.56/containers/container%2Fid/unpause", "http://docker.example/v1.56/containers/container%2Fid/restart?t=15", "http://docker.example/v1.56/containers/container%2Fid/kill?signal=SIGKILL", "http://docker.example/v1.56/containers/container%2Fid/rename?name=renamed", "http://docker.example/v1.56/containers/container%2Fid/wait?condition=next-exit"],
                handler.RequestUris);
            Assert.Equal(42, waited.StatusCode);
            Assert.Equal("container exited", waited.Error!.Message);
        }

        [Fact]
        public async Task Save_images_writes_directly_to_the_destination_stream()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            using MemoryStream destination = new();

            await client.Images.SaveImagesAsync(
                new ImageSaveParameters
                {
                    Names = ["alpine:3.22", "busybox:1.37"],
                    Platform = "linux/amd64",
                },
                destination,
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "http://docker.example/v1.56/images/get?names=%5B%22alpine%3A3.22%22%2C%22busybox%3A1.37%22%5D&platform=linux%2Famd64",
                handler.RequestUris.Single());
            Assert.Equal("archive-data", Encoding.UTF8.GetString(destination.ToArray()));
        }

        [Fact]
        public async Task Save_images_honors_cancellation_before_writing()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            using MemoryStream destination = new();
            using CancellationTokenSource cancellation = new();
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => client.Images.SaveImagesAsync(
                    new ImageSaveParameters { Names = ["alpine:3.22"] },
                    destination,
                    cancellation.Token));

            Assert.Equal(0, destination.Length);
        }

        [Fact]
        public async Task Load_image_streams_progress_without_disposing_the_archive()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            using var archive = new MemoryStream(Encoding.UTF8.GetBytes("archive-data"));

            var updates = new List<ImageLoadResponse>();
            await foreach (var update in client.Images.LoadImageAsync(archive, new ImageLoadParameters { Quiet = true }, TestContext.Current.CancellationToken))
            {
                updates.Add(update);
            }

            Assert.Equal("http://docker.example/v1.56/images/load?quiet=true", handler.RequestUris.Single());
            Assert.Equal("application/x-tar", handler.RequestContentTypes.Single());
            Assert.Equal("archive-data", handler.RequestBodies.Single());
            Assert.Equal("Loaded image: alpine:3.22\n", updates.Single().Stream);
            Assert.True(archive.CanRead);
        }

        [Fact]
        public async Task Build_image_streams_progress_without_disposing_the_context()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            using var context = new MemoryStream(Encoding.UTF8.GetBytes("build-context"));

            var updates = new List<ImageBuildResponse>();
            await foreach (var update in client.Images.BuildImageAsync(
                context,
                new ImageBuildParameters
                {
                    Dockerfile = "containers/Dockerfile",
                    Tag = "example/app:1.0",
                    Target = "runtime",
                    Platform = "linux/amd64",
                    NoCache = true,
                    Pull = true,
                    RemoveIntermediateContainers = true,
                    ForceRemoveIntermediateContainers = true,
                    RegistryCredentials = new Dictionary<string, RegistryAuthentication>
                    {
                        ["registry.example"] = new RegistryAuthentication
                        {
                            Username = "octo",
                            Password = "secret",
                        },
                    },
                },
                TestContext.Current.CancellationToken))
            {
                updates.Add(update);
            }

            Assert.Equal(
                "http://docker.example/v1.56/build?dockerfile=containers%2FDockerfile&t=example%2Fapp%3A1.0&target=runtime&platform=linux%2Famd64&nocache=true&pull=true&rm=true&forcerm=true",
                handler.RequestUris.Single());
            Assert.Equal("application/x-tar", handler.RequestContentTypes.Single());
            Assert.Equal("build-context", handler.RequestBodies.Single());
            Assert.Equal(
                Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"registry.example\":{\"username\":\"octo\",\"password\":\"secret\",\"serveraddress\":null,\"identitytoken\":null,\"registrytoken\":null}}")),
                handler.RequestHeaders.Single()["X-Registry-Config"]);
            Assert.Equal("Successfully built example/app:1.0\n", updates.Single().Stream);
            Assert.True(context.CanRead);
        }

        [Fact]
        public async Task Image_push_streams_progress_and_sends_registry_authentication()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var updates = new List<ImagePullResponse>();
            await foreach (var update in client.Images.PushImageAsync(
                "registry.example/app",
                new ImagePushParameters
                {
                    Tag = "1.0",
                    Authentication = new RegistryAuthentication { Username = "octo", Password = "secret" },
                },
                TestContext.Current.CancellationToken))
            {
                updates.Add(update);
            }

            Assert.Equal("http://docker.example/v1.56/images/registry.example%2Fapp/push?tag=1.0", handler.RequestUris.Single());
            Assert.NotEmpty(handler.RequestHeaders.Single()["X-Registry-Auth"]);
            Assert.Equal("Pushed", updates.Single().Status);
        }

        [Fact]
        public async Task Container_stats_streams_sequential_json_values()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var samples = new List<ContainerStatsResponse>();
            await foreach (var sample in client.Containers.GetStatsAsync(
                "container/id",
                new ContainerStatsParameters { Stream = false, OneShot = true },
                TestContext.Current.CancellationToken))
            {
                samples.Add(sample);
            }

            Assert.Equal("http://docker.example/v1.56/containers/container%2Fid/stats?stream=false&one-shot=true", handler.RequestUris.Single());
            Assert.Equal(["container-id", "container-id"], samples.Select(sample => sample.Id));
            Assert.Equal(4, samples[0].CpuStats.GetProperty("online_cpus").GetInt32());
        }

        [Fact]
        public async Task Exec_operations_create_inspect_and_stream_output()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var created = await client.Exec.CreateExecAsync(
                "container/id",
                new ExecCreateParameters { Command = ["echo", "hello"], AttachStandardOutput = true, AttachStandardError = true },
                TestContext.Current.CancellationToken);
            var inspected = await client.Exec.InspectExecAsync(created.Id, TestContext.Current.CancellationToken);
            var streams = new List<ContainerLogSource>();
            await foreach (var frame in client.Exec.StartExecAsync(created.Id, new ExecStartParameters { Tty = false }, TestContext.Current.CancellationToken))
            {
                streams.Add(frame.Stream);
            }

            Assert.Equal(
                ["http://docker.example/v1.56/containers/container%2Fid/exec", "http://docker.example/v1.56/exec/exec-id/json", "http://docker.example/v1.56/exec/exec-id/start"],
                handler.RequestUris);
            Assert.Contains("\"Cmd\":[\"echo\",\"hello\"]", handler.RequestBodies[0]);
            Assert.Equal("exec-id", inspected.Id);
            Assert.Equal(0, inspected.ExitCode);
            Assert.Equal([ContainerLogSource.StandardOutput, ContainerLogSource.StandardError], streams);
        }

        [Fact]
        public async Task System_observability_and_registry_auth_operations_follow_the_engine_contract()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var events = new List<DockerEventResponse>();
            await foreach (var item in client.System.GetEventsAsync(
                new DockerEventsParameters
                {
                    Since = "1700000000",
                    Until = "1700000060",
                    Filters = new Dictionary<string, IReadOnlyList<string>> { ["type"] = ["container"] },
                },
                TestContext.Current.CancellationToken))
            {
                events.Add(item);
            }

            var diskUsage = await client.System.GetDiskUsageAsync(TestContext.Current.CancellationToken);
            var authentication = await client.System.AuthenticateRegistryAsync(
                new RegistryAuthentication { Username = "user", Password = "secret", ServerAddress = "registry.example" },
                TestContext.Current.CancellationToken);
            var pruned = await client.System.PruneBuildCacheAsync(
                new BuilderPruneParameters
                {
                    All = true,
                    KeepStorage = 1024,
                    Filters = new Dictionary<string, IReadOnlyList<string>> { ["until"] = ["24h"] },
                },
                TestContext.Current.CancellationToken);
            var systemPruned = await client.System.PruneSystemAsync(
                new SystemPruneParameters
                {
                    All = true,
                    Volumes = true,
                    Filters = new Dictionary<string, IReadOnlyList<string>> { ["label"] = ["temporary=true"] },
                },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                [
                    "http://docker.example/v1.56/events?since=1700000000&until=1700000060&filters=%7B%22type%22%3A%5B%22container%22%5D%7D",
                    "http://docker.example/v1.56/system/df",
                    "http://docker.example/v1.56/auth",
                    "http://docker.example/v1.56/build/prune?all=true&keep-storage=1024&filters=%7B%22until%22%3A%5B%2224h%22%5D%7D",
                    "http://docker.example/v1.56/system/prune?all=true&volumes=true&filters=%7B%22label%22%3A%5B%22temporary%3Dtrue%22%5D%7D",
                ],
                handler.RequestUris);
            Assert.Equal("start", events.Single().Action);
            Assert.Equal("container-id", events.Single().Actor.Id);
            Assert.Equal(1234, diskUsage.LayersSize);
            Assert.Equal("Login Succeeded", authentication.Status);
            Assert.Equal("identity-token", authentication.IdentityToken);
            Assert.Equal(321, pruned.SpaceReclaimed);
            Assert.Equal(["container-id"], systemPruned.ContainersDeleted);
            Assert.Equal(["network-id"], systemPruned.NetworksDeleted);
            Assert.Equal(654, systemPruned.SpaceReclaimed);
            Assert.Contains("\"password\":\"secret\"", handler.RequestBodies[2]);
        }

        [Fact]
        public async Task Generic_inspect_preserves_daemon_specific_json_and_escapes_the_resource_name()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var result = await client.Inspect.InspectAsync("container/id", DockerInspectObjectType.Container, new DockerInspectParameters { IncludeSize = true }, TestContext.Current.CancellationToken);

            Assert.Equal("http://docker.example/v1.56/containers/container%2Fid/json?size=true", handler.RequestUris.Single());
            Assert.Equal(DockerInspectObjectType.Container, result.ObjectType);
            Assert.Equal("daemon-only", result.Value.GetProperty("DaemonSpecific").GetString());
            await Assert.ThrowsAsync<DockerConfigurationException>(() => client.Inspect.InspectAsync("image", DockerInspectObjectType.Image, new DockerInspectParameters { IncludeSize = true }, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Try_inspect_helpers_return_resources_that_exist()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            var container = await client.Containers.TryInspectContainerAsync(
                "container/id",
                new ContainerInspectParameters { IncludeSize = true },
                TestContext.Current.CancellationToken);
            var image = await client.Images.TryInspectImageAsync(
                "repository/image:latest",
                TestContext.Current.CancellationToken);

            Assert.Equal("container-id", container?.Id);
            Assert.Equal("image-id", image?.Id);
            Assert.Equal(
                [
                    "http://docker.example/v1.56/containers/container%2Fid/json?size=true",
                    "http://docker.example/v1.56/images/repository%2Fimage%3Alatest/json",
                ],
                handler.RequestUris);
        }

        [Fact]
        public async Task Try_inspect_helpers_return_null_for_missing_resources()
        {
            using var handler = new RecordingHandler(HttpStatusCode.NotFound, "missing");
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            var container = await client.Containers.TryInspectContainerAsync(
                "missing",
                cancellationToken: TestContext.Current.CancellationToken);
            var image = await client.Images.TryInspectImageAsync(
                "missing",
                TestContext.Current.CancellationToken);

            Assert.Null(container);
            Assert.Null(image);
        }

        [Fact]
        public async Task Try_inspect_helpers_preserve_non_not_found_failures()
        {
            using var handler = new RecordingHandler(HttpStatusCode.InternalServerError, "failed");
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            var container = await Assert.ThrowsAsync<DockerApiException>(() =>
                client.Containers.TryInspectContainerAsync(
                    "container/id",
                    cancellationToken: TestContext.Current.CancellationToken));
            var image = await Assert.ThrowsAsync<DockerApiException>(() =>
                client.Images.TryInspectImageAsync(
                    "repository/image:latest",
                    TestContext.Current.CancellationToken));

            Assert.Equal(HttpStatusCode.InternalServerError, container.StatusCode);
            Assert.Equal(HttpStatusCode.InternalServerError, image.StatusCode);
        }

        [Fact]
        public async Task Try_inspect_helpers_preserve_cancellation()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                client.Containers.TryInspectContainerAsync(
                    "container/id",
                    cancellationToken: cancellation.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                client.Images.TryInspectImageAsync(
                    "repository/image:latest",
                    cancellation.Token));
        }

        [Fact]
        public async Task Try_inspect_helpers_do_not_hide_version_negotiation_failures()
        {
            using var handler = new RecordingHandler(HttpStatusCode.NotFound, "missing");
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/") },
                handler);

            var exception = await Assert.ThrowsAsync<DockerApiException>(() =>
                client.Images.TryInspectImageAsync(
                    "repository/image:latest",
                    TestContext.Current.CancellationToken));

            Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
            Assert.Equal(["http://docker.example/version"], handler.RequestUris);
        }

        [Fact]
        public async Task Try_inspect_helpers_reject_empty_resource_names()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                client.Containers.TryInspectContainerAsync(
                    string.Empty,
                    cancellationToken: TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                client.Images.TryInspectImageAsync(
                    string.Empty,
                    TestContext.Current.CancellationToken));
            Assert.Empty(handler.RequestUris);
        }

        [Fact]
        public async Task Export_checkpoint_and_swarm_log_operations_use_versioned_streaming_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) }, handler);

            await using var export = await client.Containers.ExportContainerAsync("container/id", TestContext.Current.CancellationToken);
            var bytes = new byte[32];
            var count = await export.ReadAsync(bytes, TestContext.Current.CancellationToken);
            await client.Containers.CreateCheckpointAsync("container/id", new ContainerCheckpointCreateParameters { Id = "checkpoint/id", Exit = true }, TestContext.Current.CancellationToken);
            var checkpoints = await client.Containers.ListCheckpointsAsync("container/id", TestContext.Current.CancellationToken);
            await client.Containers.RemoveCheckpointAsync("container/id", "checkpoint/id", TestContext.Current.CancellationToken);
            await foreach (var _ in client.Swarm.GetServiceLogsAsync("service/id", new ContainerLogsParameters { StandardOutput = true }, TestContext.Current.CancellationToken))
            {
            }

            await foreach (var _ in client.Tasks.GetTaskLogsAsync("task/id", new ContainerLogsParameters { StandardError = true }, TestContext.Current.CancellationToken))
            {
            }

            Assert.Equal("tar-export", Encoding.UTF8.GetString(bytes, 0, count));
            Assert.Equal("checkpoint", checkpoints.Single().Name);
            Assert.Equal(
                ["http://docker.example/v1.56/containers/container%2Fid/export", "http://docker.example/v1.56/containers/container%2Fid/checkpoints", "http://docker.example/v1.56/containers/container%2Fid/checkpoints", "http://docker.example/v1.56/containers/container%2Fid/checkpoints/checkpoint%2Fid", "http://docker.example/v1.56/services/service%2Fid/logs?stdout=true", "http://docker.example/v1.56/tasks/task%2Fid/logs?stderr=true"],
                handler.RequestUris);
            Assert.Contains("\"CheckpointID\":\"checkpoint/id\"", handler.RequestBodies[1]);
        }

        [Fact]
        public async Task System_operations_request_versioned_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            var options = new DockerClientOptions
            {
                Endpoint = new Uri("http://docker.example/"),
                ApiVersion = new Version(1, 56),
            };
            using var client = new DockerClient(options, handler);

            await client.System.PingAsync(TestContext.Current.CancellationToken);
            var version = await client.System.GetVersionAsync(TestContext.Current.CancellationToken);
            var systemInfo = await client.System.GetSystemInfoAsync(TestContext.Current.CancellationToken);
            var containers = await client.Containers.ListContainersAsync(
                new ContainersListParameters { All = true, Limit = 10 },
                TestContext.Current.CancellationToken);
            var inspectedContainer = await client.Containers.InspectContainerAsync(
                "container/id",
                new ContainerInspectParameters { IncludeSize = true },
                TestContext.Current.CancellationToken);
            var images = await client.Images.ListImagesAsync(
                new ImagesListParameters { All = true, Digests = true },
                TestContext.Current.CancellationToken);
            var createdContainer = await client.Containers.CreateContainerAsync(
                new CreateContainerParameters
                {
                    Name = "test-container",
                    Image = "alpine:3.22",
                    Command = ["echo", "hello"],
                },
                TestContext.Current.CancellationToken);
            var started = await client.Containers.StartContainerAsync(
                "container/id",
                new ContainerStartParameters
                {
                    DetachKeys = "ctrl-p,ctrl-q",
                    Checkpoint = "checkpoint-id",
                    CheckpointDirectory = "/tmp/checkpoints",
                },
                TestContext.Current.CancellationToken);
            var stopped = await client.Containers.StopContainerAsync(
                "container/id",
                new ContainerStopParameters { WaitBeforeKillSeconds = 30, Signal = "SIGTERM" },
                TestContext.Current.CancellationToken);
            await client.Containers.RemoveContainerAsync(
                "container/id",
                new ContainerRemoveParameters { Force = true, RemoveVolumes = true },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/_ping", "http://docker.example/v1.56/version", "http://docker.example/v1.56/info", "http://docker.example/v1.56/containers/json?all=true&limit=10", "http://docker.example/v1.56/containers/container%2Fid/json?size=true", "http://docker.example/v1.56/images/json?all=true&digests=true", "http://docker.example/v1.56/containers/create?name=test-container", "http://docker.example/v1.56/containers/container%2Fid/start?detachKeys=ctrl-p%2Cctrl-q&checkpoint=checkpoint-id&checkpoint-dir=%2Ftmp%2Fcheckpoints", "http://docker.example/v1.56/containers/container%2Fid/stop?t=30&signal=SIGTERM", "http://docker.example/v1.56/containers/container%2Fid?v=true&force=true"],
                handler.RequestUris);
            Assert.Equal("29.8.1", version.Version);
            Assert.Equal("1.56", version.ApiVersion);
            Assert.Equal("test-engine", systemInfo.Name);
            Assert.Single(containers);
            Assert.Equal("container-id", containers[0].Id);
            Assert.Equal("container-id", inspectedContainer.Id);
            Assert.True(inspectedContainer.State!.Running);
            Assert.Single(images);
            Assert.Equal("image-id", images[0].Id);
            Assert.Equal("created-container-id", createdContainer.Id);
            Assert.False(started);
            Assert.True(stopped);
            var createRequestIndex = handler.RequestUris.FindIndex(static uri => uri.Contains("/containers/create", StringComparison.Ordinal));
            Assert.Equal("{\"Image\":\"alpine:3.22\",\"Cmd\":[\"echo\",\"hello\"],\"Env\":null,\"Entrypoint\":null,\"WorkingDir\":null,\"AttachStdout\":null,\"AttachStderr\":null,\"Labels\":null}", handler.RequestBodies[createRequestIndex]);
        }

        [Fact]
        public async Task System_operations_throw_api_exception_for_unsuccessful_response()
        {
            using var handler = new RecordingHandler(HttpStatusCode.NotFound, "missing");
            var options = new DockerClientOptions { Endpoint = new Uri("http://docker.example/") };
            using var client = new DockerClient(options, handler);

            var exception = await Assert.ThrowsAsync<DockerApiException>(
                () => client.System.PingAsync(TestContext.Current.CancellationToken));

            Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
            Assert.Equal("missing", exception.ResponseBody);
        }

        [Fact]
        public async Task Network_operations_use_escaped_engine_endpoints_and_serialize_filters()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var networks = await client.Networks.ListNetworksAsync(
                new NetworkListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["driver"] = ["bridge"] } },
                TestContext.Current.CancellationToken);
            var network = await client.Networks.InspectNetworkAsync("network/name", TestContext.Current.CancellationToken);
            var created = await client.Networks.CreateNetworkAsync(
                new NetworkCreateParameters { Name = "application", Driver = "bridge", Attachable = true },
                TestContext.Current.CancellationToken);
            await client.Networks.ConnectNetworkAsync("network/name", new NetworkConnectParameters { Container = "container/id" }, TestContext.Current.CancellationToken);
            await client.Networks.DisconnectNetworkAsync("network/name", new NetworkDisconnectParameters { Container = "container/id", Force = true }, TestContext.Current.CancellationToken);
            await client.Networks.RemoveNetworkAsync("network/name", TestContext.Current.CancellationToken);
            var pruned = await client.Networks.PruneNetworksAsync(
                new NetworkPruneParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["until"] = ["24h"] } },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/networks?filters=%7B%22driver%22%3A%5B%22bridge%22%5D%7D", "http://docker.example/v1.56/networks/network%2Fname", "http://docker.example/v1.56/networks/create", "http://docker.example/v1.56/networks/network%2Fname/connect", "http://docker.example/v1.56/networks/network%2Fname/disconnect", "http://docker.example/v1.56/networks/network%2Fname", "http://docker.example/v1.56/networks/prune?filters=%7B%22until%22%3A%5B%2224h%22%5D%7D"],
                handler.RequestUris);
            Assert.Equal("network-id", networks.Single().Id);
            Assert.Equal("network-id", network.Id);
            Assert.Equal("created-network-id", created.Id);
            Assert.Equal(["unused-network"], pruned.NetworksDeleted);
            Assert.Equal("{\"Name\":\"application\",\"Driver\":\"bridge\",\"Internal\":null,\"Attachable\":true,\"Options\":null,\"Labels\":null}", handler.RequestBodies[2]);
            Assert.Equal("{\"Container\":\"container/id\",\"EndpointConfig\":null}", handler.RequestBodies[3]);
            Assert.Equal("{\"Container\":\"container/id\",\"Force\":true}", handler.RequestBodies[4]);
        }

        [Fact]
        public async Task Volume_operations_use_escaped_engine_endpoints_and_serialize_filters()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var volumes = await client.Volumes.ListVolumesAsync(
                new VolumeListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["dangling"] = ["true"] } },
                TestContext.Current.CancellationToken);
            var created = await client.Volumes.CreateVolumeAsync(
                new VolumeCreateParameters { Name = "data", Driver = "local", Labels = new Dictionary<string, string> { ["app"] = "example" } },
                TestContext.Current.CancellationToken);
            var volume = await client.Volumes.InspectVolumeAsync("data/name", TestContext.Current.CancellationToken);
            await client.Volumes.RemoveVolumeAsync("data/name", true, TestContext.Current.CancellationToken);
            var pruned = await client.Volumes.PruneVolumesAsync(
                new VolumePruneParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["label"] = ["temporary"] } },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/volumes?filters=%7B%22dangling%22%3A%5B%22true%22%5D%7D", "http://docker.example/v1.56/volumes/create", "http://docker.example/v1.56/volumes/data%2Fname", "http://docker.example/v1.56/volumes/data%2Fname?force=true", "http://docker.example/v1.56/volumes/prune?filters=%7B%22label%22%3A%5B%22temporary%22%5D%7D"],
                handler.RequestUris);
            Assert.Equal("data", volumes.Volumes.Single().Name);
            Assert.Equal("data", created.Name);
            Assert.Equal("data", volume.Name);
            Assert.Equal(["unused-volume"], pruned.VolumesDeleted);
            Assert.Equal(456, pruned.SpaceReclaimed);
            Assert.Equal("{\"Name\":\"data\",\"Driver\":\"local\",\"DriverOpts\":null,\"Labels\":{\"app\":\"example\"}}", handler.RequestBodies[1]);
        }

        [Fact]
        public async Task Config_and_secret_operations_use_versioned_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var configs = await client.Configs.ListConfigsAsync(
                new ConfigListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["name"] = ["settings"] } },
                TestContext.Current.CancellationToken);
            var config = await client.Configs.InspectConfigAsync("config/id", TestContext.Current.CancellationToken);
            var createdConfig = await client.Configs.CreateConfigAsync(new ConfigCreateParameters { Name = "settings", Data = [1, 2] }, TestContext.Current.CancellationToken);
            await client.Configs.UpdateConfigAsync("config/id", 12, new ConfigCreateParameters { Name = "settings", Data = [3] }, TestContext.Current.CancellationToken);
            await client.Configs.RemoveConfigAsync("config/id", TestContext.Current.CancellationToken);

            var secrets = await client.Secrets.ListSecretsAsync(
                new SecretListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["name"] = ["token"] } },
                TestContext.Current.CancellationToken);
            var secret = await client.Secrets.InspectSecretAsync("secret/id", TestContext.Current.CancellationToken);
            var createdSecret = await client.Secrets.CreateSecretAsync(new SecretCreateParameters { Name = "token", Data = [4, 5] }, TestContext.Current.CancellationToken);
            await client.Secrets.UpdateSecretAsync("secret/id", 13, new SecretCreateParameters { Name = "token", Data = [6] }, TestContext.Current.CancellationToken);
            await client.Secrets.RemoveSecretAsync("secret/id", TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/configs?filters=%7B%22name%22%3A%5B%22settings%22%5D%7D", "http://docker.example/v1.56/configs/config%2Fid", "http://docker.example/v1.56/configs/create", "http://docker.example/v1.56/configs/config%2Fid/update?version=12", "http://docker.example/v1.56/configs/config%2Fid", "http://docker.example/v1.56/secrets?filters=%7B%22name%22%3A%5B%22token%22%5D%7D", "http://docker.example/v1.56/secrets/secret%2Fid", "http://docker.example/v1.56/secrets/create", "http://docker.example/v1.56/secrets/secret%2Fid/update?version=13", "http://docker.example/v1.56/secrets/secret%2Fid"],
                handler.RequestUris);
            Assert.Equal("config-id", configs.Single().Id);
            Assert.Equal("config-id", config.Id);
            Assert.Equal("config-id", createdConfig.Id);
            Assert.Equal("secret-id", secrets.Single().Id);
            Assert.Equal("secret-id", secret.Id);
            Assert.Equal("secret-id", createdSecret.Id);
            Assert.Equal("{\"Name\":\"settings\",\"Labels\":null,\"Data\":\"AQI=\"}", handler.RequestBodies[2]);
            Assert.Equal("{\"Name\":\"token\",\"Labels\":null,\"Data\":\"BAU=\"}", handler.RequestBodies[7]);
        }

        [Fact]
        public async Task Task_and_distribution_operations_use_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var tasks = await client.Tasks.ListTasksAsync(
                new TaskListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["service"] = ["web"] } },
                TestContext.Current.CancellationToken);
            var task = await client.Tasks.InspectTaskAsync("task/id", TestContext.Current.CancellationToken);
            var distribution = await client.Distribution.InspectImageAsync("registry.example/app:1.0", TestContext.Current.CancellationToken);

            Assert.Equal(
                ["http://docker.example/v1.56/tasks?filters=%7B%22service%22%3A%5B%22web%22%5D%7D", "http://docker.example/v1.56/tasks/task%2Fid", "http://docker.example/v1.56/distribution/registry.example%2Fapp%3A1.0/json"],
                handler.RequestUris);
            Assert.Equal("task-id", tasks.Single().Id);
            Assert.Equal("node-id", tasks.Single().NodeId);
            Assert.Equal("task-id", task.Id);
            Assert.Equal("node-id", task.NodeId);
            Assert.Equal("sha256:manifest", distribution.Descriptor!.Digest);
        }

        [Fact]
        public async Task Plugin_and_swarm_management_operations_use_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            var plugins = await client.Plugins.ListPluginsAsync(new PluginListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["enabled"] = ["true"] } }, TestContext.Current.CancellationToken);
            var plugin = await client.Plugins.InspectPluginAsync("example/plugin:latest", TestContext.Current.CancellationToken);
            await client.Plugins.EnablePluginAsync("example/plugin:latest", new PluginEnableParameters { Timeout = 30 }, TestContext.Current.CancellationToken);
            await client.Plugins.DisablePluginAsync("example/plugin:latest", new PluginDisableParameters { Force = true }, TestContext.Current.CancellationToken);
            await client.Plugins.RemovePluginAsync("example/plugin:latest", new PluginRemoveParameters { Force = true }, TestContext.Current.CancellationToken);

            var unlock = await client.Swarm.GetUnlockKeyAsync(TestContext.Current.CancellationToken);
            var swarm = await client.Swarm.InspectAsync(TestContext.Current.CancellationToken);
            await client.Swarm.UpdateAsync(4, new SwarmUpdateParameters { Name = "cluster" }, TestContext.Current.CancellationToken);
            var service = await client.Swarm.CreateServiceAsync(new SwarmServiceCreateParameters { Name = "web" }, TestContext.Current.CancellationToken);
            var nodes = await client.Swarm.ListNodesAsync(TestContext.Current.CancellationToken);
            await client.Swarm.RemoveNodeAsync("node/id", true, TestContext.Current.CancellationToken);

            Assert.Equal("plugin-id", plugins.Single().Id);
            Assert.Equal("plugin-id", plugin.Id);
            Assert.Equal("unlock-key", unlock.UnlockKey);
            Assert.Equal("swarm-id", swarm.Id);
            Assert.Equal("SWMTKN-1-worker", swarm.JoinTokens?.Worker);
            Assert.Equal("SWMTKN-1-manager", swarm.JoinTokens?.Manager);
            Assert.Equal("service-id", service.Id);
            Assert.Equal("node-id", nodes.Single().Id);
            Assert.Equal(
                ["http://docker.example/v1.56/plugins?filters=%7B%22enabled%22%3A%5B%22true%22%5D%7D", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alatest/json", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alatest/enable?timeout=30", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alatest/disable?force=true", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alatest?force=true", "http://docker.example/v1.56/swarm/unlockkey", "http://docker.example/v1.56/swarm", "http://docker.example/v1.56/swarm/update?version=4", "http://docker.example/v1.56/services/create", "http://docker.example/v1.56/nodes", "http://docker.example/v1.56/nodes/node%2Fid?force=true"],
                handler.RequestUris);
            Assert.Equal("{\"Name\":\"cluster\",\"Labels\":null}", handler.RequestBodies[7]);
            Assert.Equal("{\"Name\":\"web\",\"Labels\":null,\"TaskTemplate\":null}", handler.RequestBodies[8]);
        }

        [Fact]
        public async Task Swarm_init_join_and_leave_send_listen_advertise_tokens_and_force()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            var nodeId = await client.Swarm.InitializeAsync(
                new SwarmInitializeParameters
                {
                    ListenAddress = "0.0.0.0:2377",
                    AdvertiseAddress = "192.0.2.2",
                },
                TestContext.Current.CancellationToken);
            await client.Swarm.JoinAsync(
                new SwarmJoinParameters
                {
                    JoinToken = "SWMTKN-1-worker",
                    ListenAddress = "0.0.0.0:2377",
                    AdvertiseAddress = "192.0.2.3",
                    RemoteAddresses = ["192.0.2.2:2377"],
                },
                TestContext.Current.CancellationToken);
            await client.Swarm.LeaveAsync(new SwarmLeaveParameters { Force = true }, TestContext.Current.CancellationToken);

            Assert.Equal("manager-node-id", nodeId);
            Assert.Equal(
                [
                    "http://docker.example/v1.56/swarm/init",
                    "http://docker.example/v1.56/swarm/join",
                    "http://docker.example/v1.56/swarm/leave?force=true",
                ],
                handler.RequestUris);
            Assert.Equal(
                "{\"ListenAddr\":\"0.0.0.0:2377\",\"AdvertiseAddr\":\"192.0.2.2\"}",
                handler.RequestBodies[0]);
            Assert.Equal(
                "{\"JoinToken\":\"SWMTKN-1-worker\",\"ListenAddr\":\"0.0.0.0:2377\",\"AdvertiseAddr\":\"192.0.2.3\",\"RemoteAddrs\":[\"192.0.2.2:2377\"]}",
                handler.RequestBodies[1]);
            Assert.Null(handler.RequestBodies[2]);
        }

        [Fact]
        public async Task Plugin_transfer_operations_serialize_privileges_and_preserve_archive_ownership()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);
            var privileges = new[] { new PluginPrivilege { Name = "network", Values = ["host"] } };

            var accepted = await client.Plugins.GetPrivilegesAsync("example/plugin:latest", TestContext.Current.CancellationToken);
            var progress = new List<PluginProgressResponse>();
            await foreach (var item in client.Plugins.InstallPluginAsync(new PluginInstallParameters { Remote = "example/plugin:latest", Privileges = privileges }, TestContext.Current.CancellationToken))
                progress.Add(item);
            await client.Plugins.UpgradePluginAsync("example/plugin:latest", new PluginUpgradeParameters { Remote = "example/plugin:2.0", Privileges = privileges }, TestContext.Current.CancellationToken);
            using var archive = new MemoryStream(Encoding.UTF8.GetBytes("plugin-archive"));
            await client.Plugins.CreatePluginAsync("example/plugin:local", archive, TestContext.Current.CancellationToken);
            await client.Plugins.PushPluginAsync("example/plugin:local", TestContext.Current.CancellationToken);

            Assert.Equal("network", accepted.Single().Name);
            Assert.Equal("Installed", progress.Single().Status);
            Assert.Equal(
                ["http://docker.example/v1.56/plugins/privileges?remote=example%2Fplugin%3Alatest", "http://docker.example/v1.56/plugins/pull?remote=example%2Fplugin%3Alatest", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alatest/upgrade?remote=example%2Fplugin%3A2.0", "http://docker.example/v1.56/plugins/create?name=example%2Fplugin%3Alocal", "http://docker.example/v1.56/plugins/example%2Fplugin%3Alocal/push"],
                handler.RequestUris);
            Assert.Equal("[{\"Name\":\"network\",\"Description\":null,\"Value\":[\"host\"]}]", handler.RequestBodies[1]);
            Assert.Equal("application/x-tar", handler.RequestContentTypes[3]);
            Assert.Equal("plugin-archive", handler.RequestBodies[3]);
            Assert.True(archive.CanRead);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public async Task Session_upgrades_to_h2c_and_returns_a_duplex_stream(int kind)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(
                async () =>
            {
                using var accepted = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var stream = accepted.GetStream();
                var request = await ReadHeadersAsync(stream, TestContext.Current.CancellationToken);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: h2c\r\n\r\n"), TestContext.Current.CancellationToken);
                await stream.FlushAsync(TestContext.Current.CancellationToken);
                var payload = new byte[4];
                await stream.ReadExactlyAsync(payload, TestContext.Current.CancellationToken);
                return (request, Encoding.ASCII.GetString(payload));
            },
                TestContext.Current.CancellationToken);

            using var client = new DockerClientBuilder()
                .WithEndpoint(new Uri($"http://127.0.0.1:{port}/"))
                .WithApiVersion(new Version(1, 56))
                .Build();
            await using var session = kind switch
            {
                1 => await client.Sessions.OpenBuildKitAsync(TestContext.Current.CancellationToken),
                2 => await client.Sessions.OpenBuildKitSessionAsync("build-session", ["/moby.filesync.v1.FileSync/DiffCopy", "/moby.buildkit.secrets.v1.Secrets/GetSecret"], TestContext.Current.CancellationToken),
                _ => await client.Sessions.OpenSessionAsync(cancellationToken: TestContext.Current.CancellationToken),
            };
            await session.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.Current.CancellationToken);
            await session.FlushAsync(TestContext.Current.CancellationToken);

            var (request, payload) = await server;
            Assert.Contains(kind == 1 ? "POST /v1.56/grpc HTTP/1.1" : "POST /v1.56/session HTTP/1.1", request);
            if (kind == 2)
            {
                Assert.Contains("X-Docker-Expose-Session-Uuid: build-session\r\n", request);
                Assert.Contains("X-Docker-Expose-Session-Grpc-Method: /moby.filesync.v1.FileSync/DiffCopy\r\n", request);
                Assert.Contains("X-Docker-Expose-Session-Grpc-Method: /moby.buildkit.secrets.v1.Secrets/GetSecret\r\n", request);
            }

            Assert.Contains("Connection: Upgrade", request);
            Assert.Contains("Upgrade: h2c", request);
            Assert.Equal("ping", payload);
        }

        [Fact]
        public async Task Container_prune_and_image_import_use_engine_endpoints()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            await client.Containers.PruneContainersAsync(new ContainerPruneParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["until"] = ["24h"] } }, TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.ImportImageAsync(new ImageImportParameters { Source = "https://example.test/image.tar", Repository = "example/image", Tag = "1.0" }, TestContext.Current.CancellationToken))
            {
            }

            Assert.Equal(
                ["http://docker.example/v1.56/containers/prune?filters=%7B%22until%22%3A%5B%2224h%22%5D%7D", "http://docker.example/v1.56/images/create?fromSrc=https%3A%2F%2Fexample.test%2Fimage.tar&repo=example%2Fimage&tag=1.0"],
                handler.RequestUris);
        }

        [Fact]
        public async Task Archive_operations_preserve_response_and_upload_stream_ownership()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) }, handler);

            await using var archive = await client.Containers.GetArchiveAsync("container/id", new ContainerArchiveParameters { Path = "/etc/hosts" }, TestContext.Current.CancellationToken);
            var stat = await client.Containers.InspectArchiveAsync("container/id", new ContainerArchiveParameters { Path = "/etc/hosts" }, TestContext.Current.CancellationToken);
            using var upload = new MemoryStream(Encoding.UTF8.GetBytes("tar-data"));
            await client.Containers.ExtractArchiveAsync("container/id", new ContainerArchiveExtractParameters { Path = "/tmp", AllowOverwriteDirectoryWithFile = true, CopyUserAndGroup = true }, upload, TestContext.Current.CancellationToken);

            using var downloaded = new StreamReader(archive.Stream, Encoding.UTF8, leaveOpen: true);
            Assert.Equal("tar-data", await downloaded.ReadToEndAsync(TestContext.Current.CancellationToken));
            Assert.Equal("hosts", archive.Stat.Name);
            Assert.Equal("hosts", stat.Name);
            Assert.True(upload.CanRead);
            Assert.Equal(
                ["http://docker.example/v1.56/containers/container%2Fid/archive?path=%2Fetc%2Fhosts", "http://docker.example/v1.56/containers/container%2Fid/archive?path=%2Fetc%2Fhosts", "http://docker.example/v1.56/containers/container%2Fid/archive?path=%2Ftmp&noOverwriteDirNonDir=true&copyUIDGID=true"],
                handler.RequestUris);
            Assert.Equal("tar-data", handler.RequestBodies[2]);
            Assert.Equal("application/x-tar", handler.RequestContentTypes[2]);
        }

        [Fact]
        public async Task Attach_and_interactive_exec_support_duplex_multiplexed_and_raw_tty_streams()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(
                async () =>
            {
                using (var inspected = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken))
                await using (var stream = inspected.GetStream())
                {
                    var request = await ReadHeadersAsync(stream, TestContext.Current.CancellationToken);
                    Assert.Contains("GET /v1.56/containers/container%2Fid/json HTTP/1.1", request);
                    var body = Encoding.UTF8.GetBytes("{\"Id\":\"container-id\",\"Config\":{\"Tty\":false}}");
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), TestContext.Current.CancellationToken);
                    await stream.WriteAsync(body, TestContext.Current.CancellationToken);
                }

                using (var attached = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken))
                await using (var stream = attached.GetStream())
                {
                    var request = await ReadHeadersAsync(stream, TestContext.Current.CancellationToken);
                    Assert.Contains("POST /v1.56/containers/container%2Fid/attach?stream=true&stdin=true&stdout=true HTTP/1.1", request);
                    Assert.Contains("Upgrade: tcp", request);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: tcp\r\n\r\n"), TestContext.Current.CancellationToken);
                    await stream.WriteAsync(CreateFrame(ContainerLogSource.StandardError, "error"), TestContext.Current.CancellationToken);
                    var input = new byte[5];
                    await stream.ReadExactlyAsync(input, TestContext.Current.CancellationToken);
                    Assert.Equal("stdin", Encoding.UTF8.GetString(input));
                }

                using var executed = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var execStream = executed.GetStream();
                var execRequest = await ReadHeadersAsync(execStream, TestContext.Current.CancellationToken);
                Assert.Contains("POST /v1.56/exec/exec-id/start HTTP/1.1", execRequest);
                var contentLength = GetContentLength(execRequest);
                var execBody = new byte[contentLength];
                await execStream.ReadExactlyAsync(execBody, TestContext.Current.CancellationToken);
                Assert.Equal("{\"Detach\":null,\"Tty\":true}", Encoding.UTF8.GetString(execBody));
                await execStream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: tcp\r\n\r\nraw"), TestContext.Current.CancellationToken);
                await execStream.FlushAsync(TestContext.Current.CancellationToken);
            },
                TestContext.Current.CancellationToken);

            using var client = new DockerClientBuilder().WithEndpoint(new Uri($"http://127.0.0.1:{port}/")).WithApiVersion(new Version(1, 56)).Build();
            await using (var attached = await client.Containers.AttachContainerAsync("container/id", new ContainerAttachParameters { Stream = true, StandardInput = true, StandardOutput = true }, TestContext.Current.CancellationToken))
            {
                var buffer = new byte[2];
                var output = await attached.ReadOutputAsync(buffer, TestContext.Current.CancellationToken);
                Assert.True(attached.IsMultiplexed);
                Assert.Equal(ContainerLogSource.StandardError, output.Stream);
                Assert.Equal("er", Encoding.UTF8.GetString(buffer));
                var remainder = new byte[3];
                output = await attached.ReadOutputAsync(remainder, TestContext.Current.CancellationToken);
                Assert.Equal(ContainerLogSource.StandardError, output.Stream);
                Assert.Equal("ror", Encoding.UTF8.GetString(remainder));
                await attached.WriteAsync(Encoding.UTF8.GetBytes("stdin"), TestContext.Current.CancellationToken);
                await attached.FlushAsync(TestContext.Current.CancellationToken);
            }

            await using (var exec = await client.Exec.StartExecInteractiveAsync("exec-id", new ExecStartParameters { Tty = true }, TestContext.Current.CancellationToken))
            {
                var buffer = new byte[3];
                var output = await exec.ReadOutputAsync(buffer, TestContext.Current.CancellationToken);
                Assert.False(exec.IsMultiplexed);
                Assert.Equal(ContainerLogSource.StandardOutput, output.Stream);
                Assert.Equal("raw", Encoding.UTF8.GetString(buffer));
            }

            await server;
        }

        [Fact]
        public async Task Interactive_exec_propagates_cancellation_to_a_long_running_hijacked_stream()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(
                async () =>
            {
                using var accepted = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var stream = accepted.GetStream();
                var request = await ReadHeadersAsync(stream, TestContext.Current.CancellationToken);
                var body = new byte[GetContentLength(request)];
                await stream.ReadExactlyAsync(body, TestContext.Current.CancellationToken);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: tcp\r\n\r\n"), TestContext.Current.CancellationToken);
                await stream.FlushAsync(TestContext.Current.CancellationToken);
                var buffer = new byte[1];
                Assert.Equal(0, await stream.ReadAtLeastAsync(buffer, 1, throwOnEndOfStream: false, TestContext.Current.CancellationToken));
            },
                TestContext.Current.CancellationToken);

            using var client = new DockerClientBuilder().WithEndpoint(new Uri($"http://127.0.0.1:{port}/")).WithApiVersion(new Version(1, 56)).Build();
            await using var exec = await client.Exec.StartExecInteractiveAsync("exec-id", cancellationToken: TestContext.Current.CancellationToken);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exec.ReadOutputAsync(new byte[1], cancelled.Token).AsTask());

            await exec.DisposeAsync();
            await server;
        }

        [Fact]
        public async Task Service_rollback_sends_version_and_previous_query()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) },
                handler);

            await client.Swarm.RollbackServiceAsync(
                "service/id",
                7,
                new SwarmServiceCreateParameters { Name = "web" },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "http://docker.example/v1.56/services/service%2Fid/update?version=7&rollback=previous",
                handler.RequestUris.Single());
            Assert.Contains("\"Name\":\"web\"", handler.RequestBodies.Single()!, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Remaining_operation_contracts_use_escaped_paths_and_expected_payloads()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri("http://docker.example/"), ApiVersion = new Version(1, 56) }, handler);

            await client.Plugins.ConfigurePluginAsync("example/plugin", new PluginConfigureParameters { Arguments = ["DEBUG=1"] }, TestContext.Current.CancellationToken);
            await client.Swarm.InitializeAsync(new SwarmInitializeParameters { ListenAddress = "0.0.0.0:2377" }, TestContext.Current.CancellationToken);
            await client.Swarm.JoinAsync(new SwarmJoinParameters { JoinToken = "token", RemoteAddresses = ["manager:2377"] }, TestContext.Current.CancellationToken);
            await client.Swarm.LeaveAsync(new SwarmLeaveParameters { Force = true }, TestContext.Current.CancellationToken);
            await client.Swarm.UnlockAsync(new SwarmUnlockParameters { UnlockKey = "key" }, TestContext.Current.CancellationToken);
            await client.Swarm.InspectServiceAsync("service/id", TestContext.Current.CancellationToken);
            await client.Swarm.ListServicesAsync(new SwarmServiceListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["name"] = ["web"] } }, TestContext.Current.CancellationToken);
            await client.Swarm.UpdateServiceAsync("service/id", 2, new SwarmServiceCreateParameters { Name = "web" }, TestContext.Current.CancellationToken);
            await client.Swarm.RemoveServiceAsync("service/id", TestContext.Current.CancellationToken);
            await client.Swarm.InspectNodeAsync("node/id", TestContext.Current.CancellationToken);
            await client.Swarm.UpdateNodeAsync("node/id", 3, new SwarmNodeUpdateParameters { Availability = "drain" }, TestContext.Current.CancellationToken);
            var processes = await client.Containers.ListProcessesAsync("container/id", new ContainerProcessesParameters { PsArguments = "aux" }, TestContext.Current.CancellationToken);
            var changes = await client.Containers.GetChangesAsync("container/id", TestContext.Current.CancellationToken);
            await client.Containers.UpdateContainerAsync("container/id", new ContainerUpdateParameters { Memory = 1024 }, TestContext.Current.CancellationToken);
            await client.Containers.ResizeTtyAsync("container/id", new ContainerResizeParameters { Height = 24, Width = 80 }, TestContext.Current.CancellationToken);
            await client.Exec.ResizeExecTtyAsync("exec/id", new ContainerResizeParameters { Height = 30, Width = 100 }, TestContext.Current.CancellationToken);
            await client.Images.CommitContainerChangesAsync(new ImageCommitParameters { Container = "container/id", Repository = "example/image", Configuration = new ImageCommitConfiguration { Command = ["echo", "hello"] } }, TestContext.Current.CancellationToken);

            Assert.Equal(["http://docker.example/v1.56/plugins/example%2Fplugin/set", "http://docker.example/v1.56/swarm/init", "http://docker.example/v1.56/swarm/join", "http://docker.example/v1.56/swarm/leave?force=true", "http://docker.example/v1.56/swarm/unlock", "http://docker.example/v1.56/services/service%2Fid", "http://docker.example/v1.56/services?filters=%7B%22name%22%3A%5B%22web%22%5D%7D", "http://docker.example/v1.56/services/service%2Fid/update?version=2", "http://docker.example/v1.56/services/service%2Fid", "http://docker.example/v1.56/nodes/node%2Fid", "http://docker.example/v1.56/nodes/node%2Fid/update?version=3", "http://docker.example/v1.56/containers/container%2Fid/top?ps_args=aux", "http://docker.example/v1.56/containers/container%2Fid/changes", "http://docker.example/v1.56/containers/container%2Fid/update", "http://docker.example/v1.56/containers/container%2Fid/resize?h=24&w=80", "http://docker.example/v1.56/exec/exec%2Fid/resize?h=30&w=100", "http://docker.example/v1.56/commit?container=container%2Fid&repo=example%2Fimage"], handler.RequestUris);
            Assert.Equal("[\"DEBUG=1\"]", handler.RequestBodies[0]);
            Assert.Equal("{\"ListenAddr\":\"0.0.0.0:2377\"}", handler.RequestBodies[1]);
            Assert.Equal("{\"JoinToken\":\"token\",\"RemoteAddrs\":[\"manager:2377\"]}", handler.RequestBodies[2]);
            Assert.Null(handler.RequestBodies[3]);
            Assert.Equal("{\"CpuShares\":null,\"Memory\":1024}", handler.RequestBodies[13]);
            Assert.Equal("{\"Cmd\":[\"echo\",\"hello\"],\"Env\":null}", handler.RequestBodies[16]);
            Assert.Empty(processes.Titles);
            Assert.Empty(changes);
        }

        [Fact]
        public async Task WebSocket_attach_uses_a_transport_neutral_rfc_6455_stream()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(
                async () =>
            {
                using var attached = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var socket = attached.GetStream();
                var request = await ReadHeadersAsync(socket, TestContext.Current.CancellationToken);
                Assert.Contains("GET /v1.56/containers/container/attach/ws?stdin=true&stdout=true HTTP/1.1", request);
                Assert.Contains("Upgrade: websocket", request, StringComparison.OrdinalIgnoreCase);
                var key = request.Split("\r\n").Single(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':', 2)[1].Trim();
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes($"{key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                await socket.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nConnection: keep-alive, Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), TestContext.Current.CancellationToken);
                await socket.WriteAsync(new byte[] { 0x89, 0x01, (byte)'?' }, TestContext.Current.CancellationToken);
                await socket.WriteAsync(new byte[] { 0x02, 0x01, (byte)'o', 0x80, 0x01, (byte)'k' }, TestContext.Current.CancellationToken);

                var header = new byte[2];
                await socket.ReadExactlyAsync(header, TestContext.Current.CancellationToken);
                Assert.Equal((byte)0x8A, header[0]);
                var pongMask = new byte[4];
                await socket.ReadExactlyAsync(pongMask, TestContext.Current.CancellationToken);
                var pong = new byte[1];
                await socket.ReadExactlyAsync(pong, TestContext.Current.CancellationToken);
                Assert.Equal((byte)'?', (byte)(pong[0] ^ pongMask[0]));

                await socket.ReadExactlyAsync(header, TestContext.Current.CancellationToken);
                Assert.Equal((byte)0x82, header[0]);
                Assert.True((header[1] & 0x80) != 0);
                var mask = new byte[4];
                await socket.ReadExactlyAsync(mask, TestContext.Current.CancellationToken);
                var maskedPayload = new byte[header[1] & 0x7F];
                await socket.ReadExactlyAsync(maskedPayload, TestContext.Current.CancellationToken);
                for (var index = 0; index < maskedPayload.Length; index++)
                    maskedPayload[index] ^= mask[index % 4];
                Assert.Equal("stdin", Encoding.UTF8.GetString(maskedPayload));
                await socket.WriteAsync(new byte[] { 0x88, 0x00 }, TestContext.Current.CancellationToken);
                await socket.ReadExactlyAsync(header, TestContext.Current.CancellationToken);
                Assert.Equal((byte)0x88, header[0]);
                Assert.Equal((byte)0x80, header[1]);
                await socket.ReadExactlyAsync(new byte[4], TestContext.Current.CancellationToken);
            },
                TestContext.Current.CancellationToken);

            using var client = new DockerClientBuilder().WithEndpoint(new Uri($"http://127.0.0.1:{port}/")).WithApiVersion(new Version(1, 56)).Build();
            await using var stream = await client.Containers.AttachContainerAsync("container", new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket, StandardInput = true, StandardOutput = true }, TestContext.Current.CancellationToken);
            var output = new byte[2];
            var read = await stream.ReadOutputAsync(output, TestContext.Current.CancellationToken);
            Assert.Equal(ContainerLogSource.StandardOutput, read.Stream);
            Assert.False(stream.IsMultiplexed);
            Assert.Equal("o", Encoding.UTF8.GetString(output, 0, read.Count));
            read = await stream.ReadOutputAsync(output, TestContext.Current.CancellationToken);
            Assert.Equal("k", Encoding.UTF8.GetString(output, 0, read.Count));
            await stream.WriteAsync(Encoding.UTF8.GetBytes("stdin"), TestContext.Current.CancellationToken);
            await stream.FlushAsync(TestContext.Current.CancellationToken);

            Assert.Equal(0, (await stream.ReadOutputAsync(new byte[1], TestContext.Current.CancellationToken)).Count);
            await server;
            Assert.Equal(0, (await stream.ReadOutputAsync(new byte[1], TestContext.Current.CancellationToken)).Count);
            await Assert.ThrowsAsync<IOException>(() => stream.WriteAsync(Encoding.UTF8.GetBytes("after-close"), TestContext.Current.CancellationToken).AsTask());
        }

        [Fact]
        public async Task WebSocket_attach_through_plain_http_proxy_uses_absolute_form_without_proxy_credentials()
        {
            await AssertWebSocketProxyAttachAsync(credentials: null, expectedProxyAuthorization: null);
        }

        [Fact]
        public async Task WebSocket_attach_through_plain_http_proxy_sends_configured_proxy_credentials()
        {
            await AssertWebSocketProxyAttachAsync(
                new NetworkCredential("proxy-user", "proxy-password"),
                "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("proxy-user:proxy-password")));
        }

        [Fact]
        public async Task WebSocket_attach_rejects_an_api_version_without_stream_selection()
        {
            using var client = new DockerClientBuilder().WithEndpoint(new Uri("http://127.0.0.1:1/")).WithApiVersion(new Version(1, 41)).Build();

            var error = await Assert.ThrowsAsync<DockerConfigurationException>(() => client.Containers.AttachContainerAsync("container", new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket }, TestContext.Current.CancellationToken));

            Assert.Contains("1.42", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Tls_docker_endpoint_opens_an_authenticated_http_connect_tunnel_before_tls()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var proxyPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            string? request = null;
            var server = Task.Run(
                async () =>
            {
                using var accepted = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var socket = accepted.GetStream();
                request = await ReadHeadersAsync(socket, TestContext.Current.CancellationToken);
                await socket.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"), TestContext.Current.CancellationToken);
            },
                TestContext.Current.CancellationToken);
            var proxy = new WebProxy(new Uri($"http://127.0.0.1:{proxyPort}")) { Credentials = new NetworkCredential("proxy-user", "proxy-password") };
            var options = new DockerClientOptions { Endpoint = new Uri("https://docker.example:2376/"), Proxy = proxy };

            var connect = DockerTransport.ConnectSessionAsync(options, TestContext.Current.CancellationToken).AsTask();
            await server;
            var error = await Assert.ThrowsAsync<DockerConfigurationException>(() => connect);

            Assert.Contains("certificate files", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("CONNECT docker.example:2376 HTTP/1.1", request!.Split("\r\n")[0]);
            Assert.Contains("Proxy-Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("proxy-user:proxy-password")), request, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task WebSocket_attach_propagates_read_cancellation_and_disposal_closes_the_duplex_connection()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(
                async () =>
            {
                using var accepted = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var socket = accepted.GetStream();
                var request = await ReadHeadersAsync(socket, TestContext.Current.CancellationToken);
                var key = request.Split("\r\n").Single(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':', 2)[1].Trim();
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes($"{key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                await socket.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), TestContext.Current.CancellationToken);
                await socket.FlushAsync(TestContext.Current.CancellationToken);
                var buffer = new byte[1];
                Assert.Equal(0, await socket.ReadAtLeastAsync(buffer, 1, throwOnEndOfStream: false, TestContext.Current.CancellationToken));
            },
                TestContext.Current.CancellationToken);

            using var client = new DockerClientBuilder().WithEndpoint(new Uri($"http://127.0.0.1:{port}/")).WithApiVersion(new Version(1, 56)).Build();
            await using var attached = await client.Containers.AttachContainerAsync("container", new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket, Stream = true, StandardOutput = true }, TestContext.Current.CancellationToken);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attached.ReadOutputAsync(new byte[1], cancelled.Token).AsTask());

            await attached.DisposeAsync();
            await server;
        }

        private static async Task AssertWebSocketProxyAttachAsync(NetworkCredential? credentials, string? expectedProxyAuthorization)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var proxyPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            string? request = null;
            var server = Task.Run(
                async () =>
            {
                using var accepted = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await using var socket = accepted.GetStream();
                request = await ReadHeadersAsync(socket, TestContext.Current.CancellationToken);

                var key = request.Split("\r\n").Single(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':', 2)[1].Trim();
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes($"{key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                await socket.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), TestContext.Current.CancellationToken);
            },
                TestContext.Current.CancellationToken);

            var proxy = new WebProxy(new Uri($"http://127.0.0.1:{proxyPort}")) { Credentials = credentials };
            using var client = new DockerClient(new DockerClientOptions
            {
                Endpoint = new Uri("http://docker.example/"),
                ApiVersion = new Version(1, 56),
                Proxy = proxy,
            });
            await using var attached = await client.Containers.AttachContainerAsync(
                "container",
                new ContainerAttachParameters { Transport = ContainerAttachTransport.WebSocket, Stream = true, StandardInput = true, StandardOutput = true },
                TestContext.Current.CancellationToken);
            await attached.DisposeAsync();
            await server;
            Assert.NotNull(request);
            Assert.StartsWith("GET http://docker.example/v1.56/containers/container/attach/ws?stream=true&stdin=true&stdout=true HTTP/1.1", request, StringComparison.Ordinal);
            Assert.Contains("Host: docker.example", request, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Upgrade: websocket", request, StringComparison.OrdinalIgnoreCase);
            if (expectedProxyAuthorization is null)
                Assert.DoesNotContain("Proxy-Authorization:", request, StringComparison.OrdinalIgnoreCase);
            else
                Assert.Contains($"Proxy-Authorization: {expectedProxyAuthorization}", request, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode responseStatusCode;

            private readonly string responseContent;

            public RecordingHandler(HttpStatusCode statusCode = HttpStatusCode.OK, string? content = null)
            {
                this.responseStatusCode = statusCode;
                this.responseContent = content ?? "{\"Version\":\"29.8.1\",\"ApiVersion\":\"1.56\",\"Name\":\"test-engine\"}";
            }

            public List<string> RequestUris { get; } = [];

            public List<string?> RequestBodies { get; } = [];

            public List<IReadOnlyDictionary<string, string>> RequestHeaders { get; } = [];

            public List<string?> RequestContentTypes { get; } = [];

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.RequestUris.Add(request.RequestUri!.AbsoluteUri);
                this.RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
                this.RequestContentTypes.Add(request.Content?.Headers.ContentType?.MediaType);
                this.RequestHeaders.Add(request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.Ordinal));
                var content = request.RequestUri!.AbsolutePath.EndsWith("/checkpoints", StringComparison.Ordinal) && request.Method == HttpMethod.Get
                    ? "[{\"Name\":\"checkpoint\"}]"
                    : request.RequestUri.AbsolutePath.EndsWith("/events", StringComparison.Ordinal)
                    ? "{\"Type\":\"container\",\"Action\":\"start\",\"Actor\":{\"ID\":\"container-id\",\"Attributes\":{\"image\":\"alpine\"}},\"scope\":\"local\",\"time\":1700000000,\"timeNano\":1700000000000000000}\n"
                    : request.RequestUri.AbsolutePath.EndsWith("/system/df", StringComparison.Ordinal)
                        ? "{\"LayersSize\":1234,\"Images\":[],\"Containers\":[],\"Volumes\":[],\"BuildCache\":[]}"
                        : request.RequestUri.AbsolutePath.EndsWith("/auth", StringComparison.Ordinal)
                            ? "{\"Status\":\"Login Succeeded\",\"IdentityToken\":\"identity-token\"}"
                            : request.RequestUri.AbsolutePath.EndsWith("/build/prune", StringComparison.Ordinal)
                                ? "{\"CachesDeleted\":[{\"ID\":\"cache-id\",\"Size\":10}],\"SpaceReclaimed\":321}"
                                : request.RequestUri.AbsolutePath.EndsWith("/system/prune", StringComparison.Ordinal)
                                    ? "{\"ContainersDeleted\":[\"container-id\"],\"NetworksDeleted\":[\"network-id\"],\"ImagesDeleted\":[],\"VolumesDeleted\":[],\"SpaceReclaimed\":654}"
                    : request.RequestUri.AbsolutePath.EndsWith("/containers/json", StringComparison.Ordinal)
                    ? "[{\"Id\":\"container-id\",\"Names\":[\"/test\"],\"Image\":\"alpine\",\"State\":\"running\"}]"
                    : request.RequestUri.AbsolutePath.EndsWith("/networks/prune", StringComparison.Ordinal)
                        ? "{\"NetworksDeleted\":[\"unused-network\"]}"
                        : request.RequestUri.AbsolutePath.EndsWith("/networks/create", StringComparison.Ordinal)
                            ? "{\"Id\":\"created-network-id\"}"
                            : request.RequestUri.AbsolutePath.EndsWith("/networks", StringComparison.Ordinal)
                                ? "[{\"Name\":\"application\",\"Id\":\"network-id\",\"Driver\":\"bridge\",\"Scope\":\"local\"}]"
                                : request.RequestUri.AbsolutePath.EndsWith("/networks/network%2Fname", StringComparison.Ordinal)
                                    ? "{\"Name\":\"application\",\"Id\":\"network-id\",\"Driver\":\"bridge\",\"Scope\":\"local\"}"
                                    : request.RequestUri.AbsolutePath.EndsWith("/volumes/prune", StringComparison.Ordinal)
                                        ? "{\"VolumesDeleted\":[\"unused-volume\"],\"SpaceReclaimed\":456}"
                                        : request.RequestUri.AbsolutePath.EndsWith("/volumes/create", StringComparison.Ordinal) || request.RequestUri.AbsolutePath.EndsWith("/volumes/data%2Fname", StringComparison.Ordinal)
                                            ? "{\"Name\":\"data\",\"Driver\":\"local\",\"Mountpoint\":\"/var/lib/docker/volumes/data/_data\",\"Scope\":\"local\"}"
                                            : request.RequestUri.AbsolutePath.EndsWith("/volumes", StringComparison.Ordinal)
                                                ? "{\"Volumes\":[{\"Name\":\"data\",\"Driver\":\"local\",\"Mountpoint\":\"/var/lib/docker/volumes/data/_data\",\"Scope\":\"local\"}],\"Warnings\":[]}"
                    : request.RequestUri.AbsolutePath.EndsWith("/configs", StringComparison.Ordinal)
                        ? "[{\"ID\":\"config-id\",\"Version\":{\"Index\":12},\"Spec\":{\"Name\":\"settings\"}}]"
                        : request.RequestUri.AbsolutePath.EndsWith("/configs/config%2Fid", StringComparison.Ordinal)
                            ? "{\"ID\":\"config-id\",\"Version\":{\"Index\":12},\"Spec\":{\"Name\":\"settings\"}}"
                            : request.RequestUri.AbsolutePath.EndsWith("/configs/create", StringComparison.Ordinal)
                                ? "{\"ID\":\"config-id\"}"
                                : request.RequestUri.AbsolutePath.EndsWith("/secrets", StringComparison.Ordinal)
                                    ? "[{\"ID\":\"secret-id\",\"Version\":{\"Index\":13},\"Spec\":{\"Name\":\"token\"}}]"
                                    : request.RequestUri.AbsolutePath.EndsWith("/secrets/secret%2Fid", StringComparison.Ordinal)
                                        ? "{\"ID\":\"secret-id\",\"Version\":{\"Index\":13},\"Spec\":{\"Name\":\"token\"}}"
                                        : request.RequestUri.AbsolutePath.EndsWith("/secrets/create", StringComparison.Ordinal)
                                            ? "{\"ID\":\"secret-id\"}"
                    : request.RequestUri.AbsolutePath.EndsWith("/tasks", StringComparison.Ordinal)
                        ? "[{\"ID\":\"task-id\",\"ServiceID\":\"service-id\",\"NodeID\":\"node-id\",\"Slot\":1,\"Status\":{\"State\":\"running\"}}]"
                        : request.RequestUri.AbsolutePath.EndsWith("/tasks/task%2Fid", StringComparison.Ordinal)
                            ? "{\"ID\":\"task-id\",\"ServiceID\":\"service-id\",\"NodeID\":\"node-id\",\"Slot\":1,\"Status\":{\"State\":\"running\"}}"
                            : request.RequestUri.AbsolutePath.EndsWith(
                                "/distribution/registry.example%2Fapp%3A1.0/json",
                                StringComparison.Ordinal)
                                ? "{\"Descriptor\":{\"mediaType\":\"application/vnd.oci.image.manifest.v1+json\",\"digest\":\"sha256:manifest\",\"size\":123},\"Platforms\":[]}"
                    : request.RequestUri.AbsolutePath.EndsWith("/plugins", StringComparison.Ordinal)
                        ? "[{\"Id\":\"plugin-id\",\"Name\":\"example/plugin:latest\",\"Enabled\":true}]"
                        : request.RequestUri.AbsolutePath.EndsWith("/plugins/example%2Fplugin%3Alatest/json", StringComparison.Ordinal)
                            ? "{\"Id\":\"plugin-id\",\"Name\":\"example/plugin:latest\",\"Enabled\":true}"
                            : request.RequestUri.AbsolutePath.EndsWith("/swarm/unlockkey", StringComparison.Ordinal)
                                ? "{\"UnlockKey\":\"unlock-key\"}"
                                : request.RequestUri.AbsolutePath.EndsWith("/swarm", StringComparison.Ordinal)
                                    ? "{\"ID\":\"swarm-id\",\"Version\":{\"Index\":4},\"Spec\":{},\"JoinTokens\":{\"Worker\":\"SWMTKN-1-worker\",\"Manager\":\"SWMTKN-1-manager\"}}"
                                    : request.RequestUri.AbsolutePath.EndsWith("/services/create", StringComparison.Ordinal)
                                        ? "{\"ID\":\"service-id\"}"
                                        : request.RequestUri.AbsolutePath.EndsWith("/nodes", StringComparison.Ordinal)
                                            ? "[{\"ID\":\"node-id\",\"Version\":{\"Index\":1},\"Spec\":{}}]"
                    : request.RequestUri.AbsolutePath.EndsWith("/swarm/init", StringComparison.Ordinal)
                        ? "\"manager-node-id\""
                        : request.RequestUri.AbsolutePath.EndsWith("/services/service%2Fid", StringComparison.Ordinal)
                            ? "{\"ID\":\"service-id\",\"Version\":{\"Index\":2},\"Spec\":{}}"
                        : request.RequestUri.AbsolutePath.EndsWith("/services", StringComparison.Ordinal)
                            ? "[{\"ID\":\"service-id\",\"Spec\":{}}]"
                            : request.RequestUri.AbsolutePath.EndsWith("/nodes/node%2Fid", StringComparison.Ordinal)
                                ? "{\"ID\":\"node-id\",\"Version\":{\"Index\":3},\"Spec\":{}}"
                                : request.RequestUri.AbsolutePath.EndsWith("/top", StringComparison.Ordinal)
                                    ? "{\"Titles\":[],\"Processes\":[]}"
                            : request.RequestUri.AbsolutePath.EndsWith("/containers/container%2Fid/changes", StringComparison.Ordinal)
                                ? "[]"
                    : request.RequestUri.AbsolutePath.EndsWith("/plugins/privileges", StringComparison.Ordinal)
                        ? "[{\"Name\":\"network\",\"Description\":\"network access\",\"Value\":[\"host\"]}]"
                        : request.RequestUri.AbsolutePath.EndsWith("/plugins/pull", StringComparison.Ordinal)
                            ? "{\"status\":\"Installed\"}\n"
                    : request.RequestUri.AbsolutePath.EndsWith("/wait", StringComparison.Ordinal)
                        ? "{\"StatusCode\":42,\"Error\":{\"Message\":\"container exited\"}}"
                    : request.RequestUri.AbsolutePath.EndsWith("/stats", StringComparison.Ordinal)
                        ? "{\"read\":\"2026-09-19T00:00:00Z\",\"name\":\"/test\",\"id\":\"container-id\",\"cpu_stats\":{\"online_cpus\":4},\"memory_stats\":{}} {\"read\":\"2026-09-19T00:00:01Z\",\"name\":\"/test\",\"id\":\"container-id\",\"cpu_stats\":{\"online_cpus\":4},\"memory_stats\":{}}"
                    : request.RequestUri.AbsolutePath.EndsWith("/exec", StringComparison.Ordinal)
                        ? "{\"Id\":\"exec-id\"}"
                    : request.RequestUri.AbsolutePath.EndsWith("/exec/exec-id/json", StringComparison.Ordinal)
                        ? "{\"ID\":\"exec-id\",\"Running\":false,\"ExitCode\":0}"
                    : request.RequestUri.AbsoluteUri.Contains("/containers/container%2Fid/json", StringComparison.Ordinal)
                        ? "{\"Id\":\"container-id\",\"Name\":\"/test\",\"Image\":\"sha256:image\",\"State\":{\"Running\":true,\"Status\":\"running\",\"Pid\":1234},\"DaemonSpecific\":\"daemon-only\"}"
                        : request.RequestUri.AbsolutePath.EndsWith("/images/json", StringComparison.Ordinal)
                            ? "[{\"Id\":\"image-id\",\"RepoTags\":[\"alpine:3.22\"],\"Size\":12345}]"
                            : request.RequestUri.AbsolutePath.EndsWith("/images/repository%2Fimage%3Alatest/json", StringComparison.Ordinal)
                                ? "{\"Id\":\"image-id\",\"RepoTags\":[\"repository/image:latest\"],\"Size\":123}"
                                : request.RequestUri.AbsolutePath.EndsWith(
                                    "/images/repository%2Fimage%3Alatest/history",
                                    StringComparison.Ordinal)
                                    ? "[{\"Id\":\"layer-id\",\"CreatedBy\":\"RUN echo hi\",\"Size\":12}]"
                                    : request.RequestUri.AbsolutePath.EndsWith("/images/prune", StringComparison.Ordinal)
                                        ? "{\"ImagesDeleted\":[{\"Deleted\":\"image-id\"}],\"SpaceReclaimed\":123}"
                            : request.RequestUri.AbsoluteUri.Contains("/images/repository%2Fimage%3Alatest", StringComparison.Ordinal)
                                ? "[{\"Deleted\":\"sha256:image-id\"}]"
                                : request.RequestUri.AbsolutePath.EndsWith("/images/search", StringComparison.Ordinal)
                                    ? "[{\"name\":\"library/alpine\",\"description\":\"Alpine Linux\",\"star_count\":123}]"
                                    : request.RequestUri.AbsolutePath.EndsWith("/images/create", StringComparison.Ordinal)
                                        ? "{\"status\":\"Pulling fs layer\",\"id\":\"layer-1\"}\n{\"status\":\"Download complete\",\"id\":\"layer-1\"}\n"
                                        : request.RequestUri.AbsolutePath.EndsWith("/push", StringComparison.Ordinal)
                                            ? "{\"status\":\"Pushed\"}\n"
                                            : request.RequestUri.AbsolutePath.EndsWith("/images/load", StringComparison.Ordinal)
                                            ? "{\"stream\":\"Loaded image: alpine:3.22\\n\"}\n"
                                            : request.RequestUri.AbsolutePath.EndsWith("/build", StringComparison.Ordinal)
                                                ? "{\"stream\":\"Successfully built example/app:1.0\\n\"}\n"
                    : request.RequestUri.AbsolutePath.EndsWith("/containers/create", StringComparison.Ordinal)
                        ? "{\"Id\":\"created-container-id\",\"Warnings\":[]}"
                    : this.responseContent;
                var statusCode = request.RequestUri.AbsolutePath.EndsWith("/containers/container%2Fid/start", StringComparison.Ordinal)
                    ? HttpStatusCode.NotModified
                    : this.responseStatusCode;

                var response = new HttpResponseMessage(statusCode)
                {
                    Content = request.RequestUri.AbsolutePath.EndsWith("/logs", StringComparison.Ordinal) || request.RequestUri.AbsolutePath.EndsWith("/start", StringComparison.Ordinal)
                        ? new ByteArrayContent(CreateMultiplexedFrames())
                        : request.RequestUri.AbsolutePath.EndsWith("/export", StringComparison.Ordinal)
                            ? new ByteArrayContent(Encoding.UTF8.GetBytes("tar-export"))
                        : request.RequestUri.AbsolutePath.EndsWith("/images/get", StringComparison.Ordinal)
                            ? new ByteArrayContent(Encoding.UTF8.GetBytes("archive-data"))
                            : new StringContent(content),
                };
                if (request.RequestUri.AbsolutePath.EndsWith("/archive", StringComparison.Ordinal) && request.Method != HttpMethod.Put)
                    response.Headers.Add("X-Docker-Container-Path-Stat", Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"name\":\"hosts\",\"size\":8,\"mode\":420,\"mtime\":\"2026-09-20T00:00:00Z\",\"linkTarget\":\"\"}")));
                if (request.RequestUri.AbsolutePath.EndsWith("/archive", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
                    response.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("tar-data"));
                return response;
            }

            private static byte[] CreateMultiplexedFrames()
            {
                return [.. CreateMultiplexedFrame(ContainerLogSource.StandardOutput, "hello\n"), .. CreateMultiplexedFrame(ContainerLogSource.StandardError, "error\n")];
            }

            private static byte[] CreateMultiplexedFrame(ContainerLogSource stream, string payload)
            {
                var bytes = Encoding.UTF8.GetBytes(payload);
                var frame = new byte[8 + bytes.Length];
                frame[0] = (byte)stream;
                frame[4] = (byte)(bytes.Length >> 24);
                frame[5] = (byte)(bytes.Length >> 16);
                frame[6] = (byte)(bytes.Length >> 8);
                frame[7] = (byte)bytes.Length;
                bytes.CopyTo(frame, 8);
                return frame;
            }
        }

        private static async Task<string> ReadHeadersAsync(Stream stream, CancellationToken cancellationToken)
        {
            var bytes = new List<byte>();
            var buffer = new byte[1];
            while (bytes.Count < 16384)
            {
                await stream.ReadExactlyAsync(buffer, cancellationToken);
                bytes.Add(buffer[0]);
                if (bytes.Count >= 4 && bytes[^4] == '\r' && bytes[^3] == '\n' && bytes[^2] == '\r' && bytes[^1] == '\n')
                    return Encoding.ASCII.GetString([.. bytes]);
            }

            throw new InvalidOperationException("The session request headers exceeded the test limit.");
        }

        private static int GetContentLength(string headers)
        {
            var line = headers.Split("\r\n", StringSplitOptions.None).Single(header => header.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase));
            return int.Parse(line["Content-Length: ".Length..], System.Globalization.CultureInfo.InvariantCulture);
        }

        private static byte[] CreateFrame(ContainerLogSource stream, string payload)
        {
            var bytes = Encoding.UTF8.GetBytes(payload);
            var frame = new byte[8 + bytes.Length];
            frame[0] = (byte)stream;
            frame[4] = (byte)(bytes.Length >> 24);
            frame[5] = (byte)(bytes.Length >> 16);
            frame[6] = (byte)(bytes.Length >> 8);
            frame[7] = (byte)bytes.Length;
            bytes.CopyTo(frame, 8);
            return frame;
        }

        private sealed class EnvironmentScope : IDisposable
        {
            private readonly Dictionary<string, string?> original;

            public EnvironmentScope(params (string name, string? value)[] values)
            {
                this.original = values.ToDictionary(value => value.name, value => Environment.GetEnvironmentVariable(value.name));
                foreach (var (name, value) in values)
                    Environment.SetEnvironmentVariable(name, value);
            }

            public void Dispose()
            {
                foreach (var (name, value) in this.original)
                    Environment.SetEnvironmentVariable(name, value);
            }
        }

        private sealed class RecordingRegistryCredentialProvider : IRegistryCredentialProvider
        {
            public List<string> Requests { get; } = [];

            public ValueTask<RegistryAuthentication?> GetCredentialsAsync(string serverAddress, CancellationToken cancellationToken = default)
            {
                this.Requests.Add(serverAddress);
                return ValueTask.FromResult<RegistryAuthentication?>(new RegistryAuthentication { Username = "user", Password = "secret" });
            }
        }
    }
}
