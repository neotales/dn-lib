using System.Formats.Tar;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.BuildKit.Tests
{

    /// <summary>
    /// Exercises the real BuildKit protocol against a buildkitd supplied by the
    /// caller. Set <c>BUILDKIT_E2E_ADDR</c>, for example
    /// <c>tcp://127.0.0.1:1234</c>. Unlike the disposable fixture this needs no
    /// Docker daemon, so it can run anywhere a buildkitd is reachable.
    /// </summary>
    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.E2E)]
    [Trait(BuildKitTestTraits.LongRunning, "true")]
    [Trait(BuildKitTestTraits.Requirement, "BuildKitDaemon")]
    public sealed class BuildKitExternalE2ETests
    {
        [Fact]
        public async Task Dockerfile_solve_exports_a_loadable_docker_tar_over_the_session()
        {
            var address = Environment.GetEnvironmentVariable("BUILDKIT_E2E_ADDR");
            if (string.IsNullOrWhiteSpace(address))
            {
                Assert.Skip("Set BUILDKIT_E2E_ADDR to run against a real buildkitd.");
                return;
            }

            using var client = BuildKitClient.Connect(BuildKitEndpoint.Parse(address));
            var capability = await ProbeUntilReadyAsync(client, TestContext.Current.CancellationToken);
            Assert.False(string.IsNullOrWhiteSpace(capability.Version));

            var root = Path.Combine(Path.GetTempPath(), "ndocker-e2e-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(
                    Path.Combine(root, "Dockerfile"),
                    "FROM scratch\nCOPY data.txt /data.txt\n");
                File.WriteAllText(Path.Combine(root, "data.txt"), "payload");

                var dockerfile = Encoding.UTF8.GetBytes("FROM scratch\nCOPY data.txt /data.txt\n");
                var files = new BuildKitLocalFiles();
                files.Add("dockerfile", "Dockerfile", dockerfile);
                files.Add("context", "Dockerfile", dockerfile);
                files.Add("context", "data.txt", Encoding.UTF8.GetBytes("payload"));
                var capture = new BuildKitExportCapture();
                var options = new BuildKitSessionOptions
                {
                    Files = files,
                    ExportCapture = capture,
                };
                await using var session = await client.OpenSessionAsync(
                    options,
                    TestContext.Current.CancellationToken);

                using var statusCancel = CancellationTokenSource.CreateLinkedTokenSource(
                    TestContext.Current.CancellationToken);
                var status = CollectStatusAsync(client, statusCancel.Token);
                var solved = await client.SolveDockerfileAsync(
                    session,
                    new BuildKitSolveOptions
                    {
                        ImageExports = [BuildKitImageExport.Docker("app:e2e")],
                    },
                    TestContext.Current.CancellationToken);
                await statusCancel.CancelAsync();

                Assert.False(string.IsNullOrWhiteSpace(solved.Reference));
                Assert.Contains("containerimage.digest", solved.ExporterResponse.Keys, StringComparer.Ordinal);

                var archive = await capture.WaitForArchiveAsync(
                    cancellationToken: TestContext.Current.CancellationToken);
                Assert.True(archive.Length > 0, "The docker exporter returned an empty archive.");
                AssertDockerArchive(archive);
                Assert.False(session.Completion.IsCompleted);
                await status;
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task A_multi_platform_solve_exports_an_index_and_keeps_the_session()
        {
            var address = Environment.GetEnvironmentVariable("BUILDKIT_E2E_ADDR");
            if (string.IsNullOrWhiteSpace(address))
            {
                Assert.Skip("Set BUILDKIT_E2E_ADDR to run against a real buildkitd.");
                return;
            }

            using var client = BuildKitClient.Connect(BuildKitEndpoint.Parse(address));
            await ProbeUntilReadyAsync(client, TestContext.Current.CancellationToken);

            // No RUN step, so the foreign architecture needs no emulation. The
            // frontend still solves twice and the exporter still writes an index.
            var dockerfile = Encoding.UTF8.GetBytes(
                "FROM --platform=$TARGETPLATFORM alpine:3.20\nCOPY data.txt /data.txt\n");
            var files = new BuildKitLocalFiles();
            files.Add("dockerfile", "Dockerfile", dockerfile);
            files.Add("context", "Dockerfile", dockerfile);
            files.Add("context", "data.txt", Encoding.UTF8.GetBytes("payload"));
            var capture = new BuildKitExportCapture();
            var options = new BuildKitSessionOptions
            {
                Files = files,
                ExportCapture = capture,
            };
            await using var session = await client.OpenSessionAsync(
                options,
                TestContext.Current.CancellationToken);

            var platforms = BuildKitPlatform.ParseList("linux/amd64,linux/arm64");
            var solved = await client.SolveDockerfileAsync(
                session,
                new BuildKitSolveOptions
                {
                    Platforms = platforms,
                    ImageExports = [BuildKitImageExport.Oci("app:e2e-index")],
                },
                TestContext.Current.CancellationToken);

            Assert.Equal(platforms, solved.Platforms);

            var archive = await capture.WaitForArchiveAsync(
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(archive.Length > 0, "The index exporter returned an empty archive.");

            // The index names both platforms, and the session is still serving.
            Assert.Equal(2, await CountIndexPlatforms(archive));
            Assert.False(session.Completion.IsCompleted);
        }

        [Fact]
        public async Task Dockerfile_solve_accepts_pull_and_cache_from_attributes()
        {
            var address = Environment.GetEnvironmentVariable("BUILDKIT_E2E_ADDR");
            if (string.IsNullOrWhiteSpace(address))
            {
                Assert.Skip("Set BUILDKIT_E2E_ADDR to run against a real buildkitd.");
                return;
            }

            var root = Path.Combine(Path.GetTempPath(), "ndocker-cache-" + Guid.NewGuid().ToString("N"));
            var cache = Path.Combine(root, "cache");
            Directory.CreateDirectory(cache);
            try
            {
                using var client = BuildKitClient.Connect(BuildKitEndpoint.Parse(address));
                await using var session = await client.OpenSessionAsync(
                new()
                {
                    Files = BuildKitLocalFiles.Dockerfile("FROM scratch\n")
                },
                TestContext.Current.CancellationToken);

                var solved = await client.SolveDockerfileAsync(
                    session,
                    new BuildKitSolveOptions
                    {
                        FrontendAttributes = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["filename"] = "Dockerfile",
                            ["image-resolve-mode"] = "pull",
                            ["cache-from"] = $"type=local,src={cache.Replace('\\', '/')}",
                        },
                    },
                    TestContext.Current.CancellationToken);

                Assert.False(string.IsNullOrWhiteSpace(solved.Reference));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        /// <summary>
        /// Checks the archive the docker exporter produces. BuildKit writes an OCI
        /// layout that also carries the docker load manifest, so both must be
        /// present for <c>docker load</c> to accept it.
        /// </summary>
        /// <param name="archive">The captured exporter archive.</param>
        private static void AssertDockerArchive(byte[] archive)
        {
            using var stream = new MemoryStream(archive, writable: false);
            using var reader = new TarReader(stream);
            var names = new List<string>();
            while (reader.GetNextEntry() is { } entry)
                names.Add(entry.Name);

            Assert.Contains("manifest.json", names, StringComparer.Ordinal);
            Assert.Contains("index.json", names, StringComparer.Ordinal);
            Assert.Contains("oci-layout", names, StringComparer.Ordinal);
            Assert.Contains(names, name => name.StartsWith("blobs/sha256/", StringComparison.Ordinal));
        }

        private static async Task<int> CountIndexPlatforms(byte[] archive)
        {
            using var stream = new MemoryStream(archive, writable: false);
            using var reader = new TarReader(stream);
            var blobs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            byte[]? index = null;
            while (reader.GetNextEntry() is { } entry)
            {
                if (!entry.Name.Equals("index.json", StringComparison.Ordinal)
                    && !entry.Name.StartsWith("blobs/sha256/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (entry.DataStream is null)
                    continue;

                var contents = new byte[entry.DataStream.Length];
                await entry.DataStream.ReadExactlyAsync(contents, TestContext.Current.CancellationToken);
                if (entry.Name.Equals("index.json", StringComparison.Ordinal))
                    index = contents;
                else
                    blobs[entry.Name["blobs/".Length..]] = contents;
            }

            Assert.NotNull(index);
            var platforms = new List<string>();
            CollectPlatforms(index!, blobs, platforms);
            Assert.Contains("linux/amd64", platforms, StringComparer.Ordinal);
            Assert.Contains("linux/arm64", platforms, StringComparer.Ordinal);
            return platforms.Count;
        }

        private static void CollectPlatforms(
            byte[] index,
            IReadOnlyDictionary<string, byte[]> blobs,
            List<string> platforms)
        {
            using var document = JsonDocument.Parse(index);
            foreach (var manifest in document.RootElement.GetProperty("manifests").EnumerateArray())
            {
                // A manifest without a platform is an attestation, and one with an
                // index media type is a nested index to follow.
                if (manifest.TryGetProperty("platform", out var platform)
                    && platform.TryGetProperty("os", out var os)
                    && platform.TryGetProperty("architecture", out var architecture))
                {
                    var name = string.Create(
                        CultureInfo.InvariantCulture,
                        $"{os.GetString()}/{architecture.GetString()}");
                    if (!platforms.Contains(name, StringComparer.Ordinal))
                        platforms.Add(name);

                    continue;
                }

                // A digest is written with a colon; a blob path uses a slash.
                if (manifest.TryGetProperty("digest", out var digest)
                    && blobs.TryGetValue(
                        digest.GetString()!.Replace(':', '/'),
                        out var nested))
                {
                    CollectPlatforms(nested, blobs, platforms);
                }
            }
        }

        private static async Task CollectStatusAsync(BuildKitClient client, CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var update in client.WatchStatusAsync("pending", cancellationToken))
                {
                    _ = update;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (BuildKitException)
            {
            }
        }

        private static async Task<BuildKitCapability> ProbeUntilReadyAsync(
            BuildKitClient client,
            CancellationToken cancellationToken)
        {
            Exception? last = null;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    return await client.ProbeAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (BuildKitException exception)
                {
                    last = exception;
                    await Task.Delay(200, cancellationToken).ConfigureAwait(false);
                }
            }

            throw new TimeoutException($"buildkitd did not answer Info. {last?.Message}");
        }
    }
}
