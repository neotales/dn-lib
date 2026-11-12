using System.Text;
using System.Text.Json;

namespace Neotales.Docker.BuildKit.Tests
{

    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.Unit)]
    public sealed class BuildKitContractTests
    {
        // Critical codec: a cache-only solve must not gain an image exporter.
        [Fact]
        public void Cache_only_solve_can_target_multiple_platforms_without_an_image_exporter()
        {
            var payload = BuildKitSolve.Dockerfile("reference", "session", new BuildKitSolveOptions
            {
                UseDefaultExporter = false,
                Platforms = [BuildKitPlatform.Parse("linux/amd64"), BuildKitPlatform.Parse("linux/arm64")],
            });
            Assert.Empty(Protobuf.ReadBytesField(payload, 13));
            Assert.Equal("linux/amd64,linux/arm64", Protobuf.ReadStringMap(payload, 7)["platform"]);
        }

        // Critical codec: the Dockerfile frontend and the solver need the same import.
        [Fact]
        public void Cache_import_is_encoded_for_the_frontend_and_solver()
        {
            var options = new BuildKitSolveOptions
            {
                CacheImports = [new BuildKitCacheImport("registry", new Dictionary<string, string> { ["ref"] = "example/cache:latest" })],
            };
            var payload = BuildKitSolve.Dockerfile("reference", "session", options);
            var cache = Protobuf.ReadBytesField(payload, 8);
            var import = Protobuf.ReadBytesField(cache, 5);
            Assert.Equal("registry", Protobuf.ReadStringField(import, 1));
            Assert.Equal("example/cache:latest", Protobuf.ReadStringMap(import, 2)["ref"]);
            using var frontend = JsonDocument.Parse(Protobuf.ReadStringMap(payload, 7)["cache-imports"]);
            Assert.Equal("registry", frontend.RootElement[0].GetProperty("type").GetString());
            Assert.Equal("example/cache:latest", frontend.RootElement[0].GetProperty("attrs").GetProperty("ref").GetString());
        }

        [Fact]
        public void Image_export_is_encoded_as_a_solve_exporter()
        {
            var options = new BuildKitSolveOptions
            {
                ImageExports = [BuildKitImageExport.Docker("app:test")],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);
            var exporter = Protobuf.ReadBytesField(payload, 13);
            var attribute = Protobuf.ReadBytesField(exporter, 2);

            Assert.Equal("docker", Protobuf.ReadStringField(exporter, 1));
            Assert.Equal("name", Protobuf.ReadStringField(attribute, 1));
            Assert.Equal("app:test", Protobuf.ReadStringField(attribute, 2));
            Assert.Equal(1, Protobuf.ReadVarintField(payload, 14));
        }

        [Fact]
        public void Frontend_attributes_are_encoded_in_the_solve_request()
        {
            var options = new BuildKitSolveOptions
            {
                FrontendAttributes = new Dictionary<string, string>
                {
                    ["filename"] = "Dockerfile",
                    ["target"] = "runtime",
                    ["platform"] = "linux/amd64",
                    ["build-arg:VERSION"] = "1.2.3",
                    ["label:org.example"] = "value",
                },
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);
            var attributes = Protobuf.ReadSubmessages(payload, 7)
                .Select(entry => new
                {
                    Key = Protobuf.ReadStringField(entry, 1)!,
                    Value = Protobuf.ReadStringField(entry, 2)!,
                })
                .ToDictionary(entry => entry.Key, entry => entry.Value);

            Assert.Equal("Dockerfile", attributes["filename"]);
            Assert.Equal("runtime", attributes["target"]);
            Assert.Equal("linux/amd64", attributes["platform"]);
            Assert.Equal("1.2.3", attributes["build-arg:VERSION"]);
            Assert.Equal("value", attributes["label:org.example"]);
        }

        [Fact]
        public void Solve_response_map_is_decoded()
        {
            var entry = new List<byte>();
            Protobuf.AppendString(entry, 1, "containerimage.digest");
            Protobuf.AppendString(entry, 2, "sha256:abc");
            var message = new List<byte>();
            Protobuf.AppendBytes(message, 1, [.. entry]);

            var response = BuildKitSolve.ReadResponse(message.ToArray());

            Assert.Equal("sha256:abc", response["containerimage.digest"]);
        }

        [Fact]
        public void Status_message_exposes_vertex_log_and_progress()
        {
            var vertex = new List<byte>();
            Protobuf.AppendString(vertex, 1, "sha256:vertex");
            Protobuf.AppendString(vertex, 3, "[internal] load build context");
            var status = new List<byte>();
            Protobuf.AppendString(status, 2, "sha256:vertex");
            Protobuf.AppendString(status, 3, "transferring context");
            Protobuf.AppendVarintField(status, 4, 3);
            Protobuf.AppendVarintField(status, 5, 9);
            var log = new List<byte>();
            Protobuf.AppendString(log, 1, "sha256:vertex");
            Protobuf.AppendBytes(log, 4, "FROM scratch\n"u8);
            var message = new List<byte>();
            Protobuf.AppendBytes(message, 1, [.. vertex]);
            Protobuf.AppendBytes(message, 2, [.. status]);
            Protobuf.AppendBytes(message, 3, [.. log]);

            var updates = BuildKitStatus.Parse(message.ToArray());

            Assert.Equal("vertex", updates[0].Kind);
            Assert.Equal("[internal] load build context", updates[0].Name);
            Assert.Equal("status", updates[1].Kind);
            Assert.Equal(3, updates[1].Current);
            Assert.Equal(9, updates[1].Total);
            Assert.Equal("log", updates[2].Kind);
            Assert.Equal("FROM scratch\n", updates[2].Text);
        }

        [Fact]
        public void Context_diffcopy_sends_directory_and_nested_file_stats()
        {
            var files = new BuildKitLocalFiles();
            files.Add("context", "src/App.txt", "hi"u8.ToArray());
            var sync = new BuildKitFileSync(files);

            Assert.True(sync.TryStart("context", out var packets, out var status));

            Assert.Equal("0", status);
            Assert.Equal(3, packets.Count);
            var directory = Protobuf.ReadBytesField(GrpcFrames.DecodeMessage(packets[0]), 2);
            var file = Protobuf.ReadBytesField(GrpcFrames.DecodeMessage(packets[1]), 2);
            Assert.Equal("src", Protobuf.ReadStringField(directory, 1));
            Assert.Equal((1L << 31) | 493, Protobuf.ReadVarintField(directory, 2));
            Assert.Equal("src/App.txt", Protobuf.ReadStringField(file, 1));
            Assert.Equal(420, Protobuf.ReadVarintField(file, 2));
            Assert.Equal(2, Protobuf.ReadVarintField(file, 5));
        }

        [Fact]
        public void Nested_context_path_rejects_parent_segments()
        {
            var files = new BuildKitLocalFiles();

            var exception = Assert.Throws<BuildKitConfigurationException>(
                () => files.Add("context", "../secret", [1]));

            Assert.Contains("inside the context", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void File_send_appends_docker_exporter_chunks()
        {
            var receive = new BuildKitFileReceive();
            receive.Accept(GrpcFrames.EncodeMessage(Protobuf.BytesField(1, "doc"u8)));
            receive.Accept(GrpcFrames.EncodeMessage(Protobuf.BytesField(1, "ker"u8)));
            receive.Finish();
            var capture = new BuildKitExportCapture();
            capture.Complete(0, receive.Content);

            Assert.Equal("docker"u8.ToArray(), capture.GetArchive());
        }

        [Fact]
        public async Task Archive_wait_returns_an_archive_that_already_finished()
        {
            var capture = new BuildKitExportCapture();
            capture.Complete(0, "docker"u8.ToArray());

            Assert.Equal(
                "docker"u8.ToArray(),
                await capture.WaitForArchiveAsync(cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Archive_wait_blocks_until_the_exporter_finishes()
        {
            var capture = new BuildKitExportCapture();
            var waiting = capture.WaitForArchiveAsync(cancellationToken: TestContext.Current.CancellationToken);

            Assert.False(waiting.IsCompleted);
            capture.Complete(0, "docker"u8.ToArray());

            Assert.Equal("docker"u8.ToArray(), await waiting);
        }

        [Fact]
        public void Archive_read_before_the_exporter_finishes_is_an_error()
        {
            var capture = new BuildKitExportCapture();

            var exception = Assert.Throws<BuildKitException>(() => capture.GetArchive());

            Assert.Contains("did not return an archive", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void One_platform_is_encoded_as_the_frontend_platform()
        {
            var options = new BuildKitSolveOptions
            {
                Platforms = [BuildKitPlatform.Parse("linux/amd64")],
                ImageExports = [BuildKitImageExport.Docker("app:test")],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);

            Assert.Equal("linux/amd64", ReadPlatformAttribute(payload));
        }

        [Fact]
        public void Several_platforms_are_encoded_as_a_comma_separated_index()
        {
            var options = new BuildKitSolveOptions
            {
                Platforms = BuildKitPlatform.ParseList("linux/amd64,linux/arm64,linux/arm/v7"),
                ImageExports = [BuildKitImageExport.Oci("app:test")],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);

            Assert.Equal(
                "linux/amd64,linux/arm64,linux/arm/v7",
                ReadPlatformAttribute(payload));
        }

        [Fact]
        public void The_platform_list_wins_over_a_hand_written_platform_attribute()
        {
            var options = new BuildKitSolveOptions
            {
                FrontendAttributes = new Dictionary<string, string>
                {
                    ["platform"] = "linux/386",
                },
                Platforms = [BuildKitPlatform.Parse("linux/amd64")],
                ImageExports = [BuildKitImageExport.Docker("app:test")],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);

            Assert.Equal("linux/amd64", ReadPlatformAttribute(payload));
        }

        [Fact]
        public void Several_platforms_need_an_exporter_that_can_carry_an_index()
        {
            var options = new BuildKitSolveOptions
            {
                Platforms = [BuildKitPlatform.Parse("linux/amd64"), BuildKitPlatform.Parse("linux/arm64")],
                ImageExports = [new BuildKitImageExport("tar", new Dictionary<string, string>())],
            };

            var exception = Assert.Throws<BuildKitConfigurationException>(
                () => BuildKitSolve.Dockerfile("reference", "session", options));

            Assert.Contains("index exporter", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void The_docker_exporter_cannot_carry_an_index_so_it_is_refused()
        {
            var options = new BuildKitSolveOptions
            {
                Platforms = BuildKitPlatform.ParseList("linux/amd64,linux/arm64"),
                ImageExports = [BuildKitImageExport.Docker("app:test")],
            };

            var exception = Assert.Throws<BuildKitConfigurationException>(
                () => BuildKitSolve.Dockerfile("reference", "session", options));

            Assert.Contains("refuses a manifest list", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void The_index_exporter_is_encoded_as_an_image_export()
        {
            var options = new BuildKitSolveOptions
            {
                Platforms = [BuildKitPlatform.Parse("linux/amd64"), BuildKitPlatform.Parse("linux/arm64")],
                ImageExports = [BuildKitImageExport.Index("registry.example/app:test")],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);
            var exporter = Protobuf.ReadBytesField(payload, 13);
            var attribute = Protobuf.ReadBytesField(exporter, 2);

            Assert.Equal("image", Protobuf.ReadStringField(exporter, 1));
            Assert.Equal("name", Protobuf.ReadStringField(attribute, 1));
            Assert.Equal("registry.example/app:test", Protobuf.ReadStringField(attribute, 2));
        }

        [Theory]
        [InlineData("linux/amd64", "linux", "amd64", null)]
        [InlineData("linux/arm/v7", "linux", "arm", "v7")]
        [InlineData("LINUX/AMD64", "linux", "amd64", null)]
        public void A_platform_parses_into_its_parts(
            string value,
            string os,
            string architecture,
            string? variant)
        {
            var platform = BuildKitPlatform.Parse(value);

            Assert.Equal(os, platform.Os);
            Assert.Equal(architecture, platform.Architecture);
            Assert.Equal(variant, platform.Variant);
            Assert.Equal(value.ToLowerInvariant(), platform.ToString());
        }

        [Theory]
        [InlineData("linux")]
        [InlineData("linux/amd64/extra/parts")]
        [InlineData("linux/amd64,")]
        [InlineData("linux/")]
        public void A_platform_that_the_daemon_cannot_be_asked_for_is_refused(string value)
        {
            Assert.Throws<BuildKitConfigurationException>(() => BuildKitPlatform.Parse(value));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void An_empty_platform_is_a_bad_argument(string? value)
        {
            // Null is an ArgumentNullException, both are an ArgumentException.
            Assert.ThrowsAny<ArgumentException>(() => BuildKitPlatform.Parse(value!));
        }

        [Fact]
        public void An_empty_platform_list_is_refused()
        {
            Assert.Throws<BuildKitConfigurationException>(
                () => BuildKitPlatform.ParseList([]));
        }

        [Fact]
        public void Remote_builder_resolves_to_an_explicit_buildkitd()
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "remote", "remote", "tcp://127.0.0.1:1234");

                var builder = BuildxBuilderStore.Read(directory, "remote");
                var resolution = BuildxBuilderStore.Resolve(builder);

                var ready = Assert.IsType<BuildxResolution.Ready>(resolution);
                Assert.Equal("tcp://127.0.0.1:1234", ready.Endpoint.Address);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Theory]
        [InlineData("docker", "unix:///var/run/docker.sock")]
        [InlineData("docker-container", "docker-container://builder")]
        [InlineData("kubernetes", "kube-pod://builder")]
        public void Non_remote_builders_stay_unsupported(string driver, string endpoint)
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "chosen", driver, endpoint);

                var resolution = BuildxBuilderStore.Resolve(
                    BuildxBuilderStore.Read(directory, "chosen"));

                var unsupported = Assert.IsType<BuildxResolution.Unsupported>(resolution);
                Assert.Equal(driver, unsupported.Driver);
                Assert.False(string.IsNullOrWhiteSpace(unsupported.Reason));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Remote_developer_socket_stays_unsupported()
        {
            var builder = new BuildxBuilder(
                "remote",
                "remote",
                [new BuildxNode("n0", "unix:///var/run/docker.sock")]);

            var unsupported = Assert.IsType<BuildxResolution.Unsupported>(
                BuildxBuilderStore.Resolve(builder));

            Assert.Contains("developer", unsupported.Reason, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Named_builder_resolves_to_its_explicit_buildkitd()
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "chosen", "remote", "tcp://127.0.0.1:4321");

                var ready = Assert.IsType<BuildxResolution.Ready>(
                    BuildxBuilderStore.Resolve(directory, "chosen"));

                Assert.Equal("tcp://127.0.0.1:4321", ready.Endpoint.Address);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Named_builder_with_an_unsupported_driver_is_reported_not_started()
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "chosen", "docker-container", "docker-container://builder");

                var unsupported = Assert.IsType<BuildxResolution.Unsupported>(
                    BuildxBuilderStore.Resolve(directory, "chosen"));

                Assert.Equal("docker-container", unsupported.Driver);
                Assert.Contains("does not shell out", unsupported.Reason, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Listing_a_store_reports_every_builder_without_dialing_one()
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "remote-one", "remote", "tcp://127.0.0.1:1234");
                WriteBuilder(directory, "engine", "docker", "unix:///var/run/docker.sock");
                WriteBuilder(directory, "cluster", "kubernetes", "kube-pod://builder");

                var builders = BuildxBuilderStore.List(directory);

                Assert.Equal(
                    ["cluster", "engine", "remote-one"],
                    builders.Select(builder => builder.Name));
                Assert.Equal(
                    ["kubernetes", "docker", "remote"],
                    builders.Select(builder => builder.Driver));
                Assert.Equal("tcp://127.0.0.1:1234", builders[2].Nodes[0].Endpoint);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Listing_skips_a_file_that_is_not_builder_metadata()
        {
            var directory = NewInstances();
            try
            {
                WriteBuilder(directory, "remote-one", "remote", "tcp://127.0.0.1:1234");
                File.WriteAllText(Path.Combine(directory, "notes.txt"), "not json");
                File.WriteAllText(Path.Combine(directory, "broken"), "{ not json");

                var builders = BuildxBuilderStore.List(directory);

                Assert.Equal(["remote-one"], builders.Select(builder => builder.Name));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Listing_an_absent_store_is_empty()
        {
            var missing = Path.Combine(
                Path.GetTempPath(),
                "neotales-buildx-missing-" + Guid.NewGuid().ToString("N"));

            Assert.Empty(BuildxBuilderStore.List(missing));
        }

        private static string? ReadPlatformAttribute(byte[] payload)
            => Protobuf.ReadSubmessages(payload, 7)
                .Select(entry => new
                {
                    Key = Protobuf.ReadStringField(entry, 1)!,
                    Value = Protobuf.ReadStringField(entry, 2)!,
                })
                .Where(entry => entry.Key == "platform")
                .Select(entry => entry.Value)
                .SingleOrDefault();

        private static string NewInstances()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "neotales-buildx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void WriteBuilder(
            string directory,
            string name,
            string driver,
            string endpoint)
        {
            var json = JsonSerializer.Serialize(new
            {
                Name = name,
                Driver = driver,
                Nodes = new[]
                {
                    new { Name = "n0", Endpoint = endpoint },
                },
            });
            File.WriteAllText(Path.Combine(directory, name), json);
        }
    }
}
