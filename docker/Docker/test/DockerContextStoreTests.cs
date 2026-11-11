using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerContextStoreTests
    {
        [Fact]
        public void Create_list_resolve_round_trip()
        {
            using TempConfig config = new();
            string ca = WriteFile(config.DirectoryPath, "ca.pem", "ca-bytes");
            string key = WriteFile(config.DirectoryPath, "key.pem", "key-bytes");

            DockerContextStore.Create(
                "remote",
                "tcp://docker.example:2376",
                "test daemon",
                skipTlsVerify: false,
                fromContext: null,
                tls: new DockerContextTlsFiles(ca, null, key),
                config.Options);

            string hash = ContextHash("remote");
            string meta = Path.Combine(
                config.DirectoryPath,
                "contexts",
                "meta",
                hash,
                "meta.json");
            Assert.True(File.Exists(meta));
            Assert.Equal(
                "ca-bytes",
                File.ReadAllText(Path.Combine(
                    config.DirectoryPath,
                    "contexts",
                    "tls",
                    hash,
                    "docker",
                    "ca.pem")));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(
                    UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    File.GetUnixFileMode(Path.Combine(
                        config.DirectoryPath,
                        "contexts",
                        "tls",
                        hash,
                        "docker",
                        "key.pem")));
            }

            DockerContext listed = Assert.Single(
                DockerContextResolver.List(config.Options));
            DockerEndpointResolution resolved = DockerContextResolver.Resolve(
                config.Options with
                {
                    ContextName = "remote"
                });

            Assert.Equal("remote", listed.Name);
            Assert.Equal("test daemon", listed.Description);
            Assert.Equal(new Uri("tcp://docker.example:2376"), listed.Endpoint);
            Assert.True(listed.UseTls);
            Assert.Equal(DockerEndpointSource.Context, resolved.Source);
            Assert.Equal(listed.Endpoint, resolved.Endpoint);
            Assert.Equal(listed.CertificatePath, resolved.CertificatePath);

            DockerContextStore.Update(
                "remote",
                endpoint: "ssh://alice@docker.example:2222",
                description: "updated",
                options: config.Options);
            DockerContext updated = Assert.Single(
                DockerContextResolver.List(config.Options));
            Assert.Equal("updated", updated.Description);
            Assert.Equal(
                new Uri("ssh://alice@docker.example:2222"),
                updated.Endpoint);

            DockerContextStore.Create(
                "copy",
                endpoint: null,
                description: null,
                skipTlsVerify: false,
                fromContext: "remote",
                tls: null,
                config.Options);
            DockerContext copy = DockerContextResolver.List(config.Options)
                .Single(item => item.Name == "copy");
            Assert.Equal("updated", copy.Description);
            Assert.Equal(updated.Endpoint, copy.Endpoint);
            Assert.True(copy.UseTls);
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(
                    UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    File.GetUnixFileMode(Path.Combine(copy.CertificatePath!, "key.pem")));
            }
        }

        [Fact]
        public void Use_preserves_unrelated_config_keys()
        {
            using TempConfig config = new();
            DockerContextStore.Create(
                "remote",
                "tcp://context.example:2376",
                "kept",
                false,
                null,
                null,
                config.Options);
            string path = Path.Combine(config.DirectoryPath, "config.json");
            string configJson =
                """
                {
                  "auths": {
                    "https://index.docker.io/v1/": { "auth": "abc" }
                  },
                  "custom": { "keep": true },
                  "currentContext": "other"
                }
                """;
            File.WriteAllText(path, configJson);

            DockerContextStore.Use("remote", config.Options);
            JsonObject used = ReadObject(path);
            Assert.Equal("remote", used["currentContext"]!.GetValue<string>());
            Assert.Equal(
                "abc",
                used["auths"]!["https://index.docker.io/v1/"]!["auth"]!
                    .GetValue<string>());
            Assert.True(used["custom"]!["keep"]!.GetValue<bool>());

            DockerContextStore.Use("default", config.Options);
            JsonObject cleared = ReadObject(path);
            Assert.False(cleared.ContainsKey("currentContext"));
            Assert.Equal(
                "abc",
                cleared["auths"]!["https://index.docker.io/v1/"]!["auth"]!
                    .GetValue<string>());
            Assert.True(cleared["custom"]!["keep"]!.GetValue<bool>());
            Assert.True(File.Exists(path));

            DockerEndpointResolution resolved = DockerContextResolver.Resolve(
                config.Options);
            Assert.Equal(DockerEndpointSource.Default, resolved.Source);
            Assert.True(
                resolved.ContextName is null || resolved.ContextName == "default");
        }

        [Fact]
        public void Remove_deletes_metadata_and_tls_and_refuses_default()
        {
            using TempConfig config = new();
            string ca = WriteFile(config.DirectoryPath, "ca.pem", "ca");
            DockerContextStore.Create(
                "remote",
                "tcp://context.example:2376",
                null,
                false,
                null,
                new DockerContextTlsFiles(ca, null, null),
                config.Options);
            string configPath = Path.Combine(config.DirectoryPath, "config.json");
            File.WriteAllText(configPath, """{"auths":{"x":{"auth":"keep"}}}""");
            string hash = ContextHash("remote");

            DockerContextStore.Remove("remote", config.Options);

            Assert.False(Directory.Exists(Path.Combine(
                config.DirectoryPath,
                "contexts",
                "meta",
                hash)));
            Assert.False(Directory.Exists(Path.Combine(
                config.DirectoryPath,
                "contexts",
                "tls",
                hash)));
            Assert.Empty(DockerContextResolver.List(config.Options));
            Assert.Equal(
                "keep",
                ReadObject(configPath)["auths"]!["x"]!["auth"]!.GetValue<string>());

            DockerConfigurationException rejected = Assert.Throws<
                DockerConfigurationException>(() =>
                    DockerContextStore.Remove("default", config.Options));
            Assert.Contains(
                "default",
                rejected.Message,
                StringComparison.Ordinal);
            Assert.True(File.Exists(configPath));
        }

        [Fact]
        public void Export_import_round_trip_and_rejects_skip_tls()
        {
            using TempConfig config = new();
            string ca = WriteFile(config.DirectoryPath, "ca.pem", "pem-data");
            string key = WriteFile(config.DirectoryPath, "key.pem", "key-data");
            DockerContextStore.Create(
                "remote",
                "tcp://context.example:2376",
                "exported",
                false,
                null,
                new DockerContextTlsFiles(ca, null, key),
                config.Options);

            using MemoryStream output = new();
            DockerContextStore.Export("remote", output, config.Options);
            DockerContextStore.Remove("remote", config.Options);
            using (MemoryStream stream = output)
            {
                DockerContextStore.Import("copied", stream, config.Options);
            }

            DockerContext imported = Assert.Single(
                DockerContextResolver.List(config.Options));
            DockerEndpointResolution resolved = DockerContextResolver.Resolve(
                config.Options with
                {
                    ContextName = "copied"
                });
            Assert.Equal("copied", imported.Name);
            Assert.Equal("exported", imported.Description);
            Assert.Equal(new Uri("tcp://context.example:2376"), resolved.Endpoint);
            Assert.Equal(
                "pem-data",
                File.ReadAllText(Path.Combine(
                    imported.CertificatePath!,
                    "ca.pem")));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(
                    UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    File.GetUnixFileMode(Path.Combine(
                        imported.CertificatePath!,
                        "key.pem")));
            }

            using MemoryStream zip = new();
            using (ZipArchive writer = new(zip, ZipArchiveMode.Create, true))
            {
                string metaJson =
                    """
                    {
                      "Name": "zipped",
                      "Endpoints": {
                        "docker": {
                          "Host": "tcp://host.example:2375",
                          "SkipTLSVerify": false
                        }
                      }
                    }
                    """;
                WriteZip(writer, "meta.json", metaJson);
                WriteZip(writer, "tls/docker/ca.pem", "zip-ca");
            }

            zip.Position = 0;
            DockerContextStore.Import("zipped", zip, config.Options);
            Assert.Contains(
                DockerContextResolver.List(config.Options),
                item => item.Name == "zipped");

            DockerConfigurationException skipped = Assert.Throws<
                DockerConfigurationException>(() =>
                    DockerContextStore.Create(
                        "unsafe",
                        "tcp://context.example:2376",
                        null,
                        skipTlsVerify: true,
                        fromContext: null,
                        tls: null,
                        config.Options));
            Assert.Contains(
                "SkipTLSVerify",
                skipped.Message,
                StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(
                config.DirectoryPath,
                "contexts",
                "meta",
                ContextHash("unsafe"),
                "meta.json")));
        }

        [Fact]
        public void Export_rejects_oversized_entries_and_archives()
        {
            using TempConfig config = new();
            DockerContextStore.Create(
                "remote",
                "tcp://context.example:2376",
                null,
                false,
                null,
                null,
                config.Options);
            string tls = Path.Combine(
                config.DirectoryPath,
                "contexts",
                "tls",
                ContextHash("remote"),
                "docker");
            Directory.CreateDirectory(tls);
            string oversized = Path.Combine(tls, "oversized.pem");
            using (FileStream stream = File.Create(oversized))
                stream.SetLength((10L * 1024L * 1024L) + 1L);

            using MemoryStream output = new();
            DockerConfigurationException entryError = Assert.Throws<
                DockerConfigurationException>(() =>
                    DockerContextStore.Export("remote", output, config.Options));
            Assert.Contains("entry", entryError.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("too large", entryError.Message, StringComparison.OrdinalIgnoreCase);
            File.Delete(oversized);

            for (int index = 0; index < 6; index++)
            {
                using FileStream stream = File.Create(
                    Path.Combine(tls, $"certificate-{index}.pem"));
                stream.SetLength(10L * 1024L * 1024L);
            }

            DockerConfigurationException archiveError = Assert.Throws<
                DockerConfigurationException>(() =>
                    DockerContextStore.Export("remote", output, config.Options));
            Assert.Contains("archive is too large", archiveError.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Import_streams_tls_and_cleans_up_after_oversized_entry()
        {
            using TempConfig config = new();
            using MemoryStream archive = new();
            using (ZipArchive writer = new(archive, ZipArchiveMode.Create, true))
            {
                string metadata =
                    "{\"Name\":\"bad\",\"Endpoints\":{\"docker\":"
                    + "{\"Host\":\"tcp://context.example:2376\"}}}";
                WriteZip(writer, "meta.json", metadata);
                WriteZip(writer, "tls/docker/ca.pem", "written-before-failure");
                WriteZip(
                    writer,
                    "tls/docker/large.pem",
                    (10L * 1024L * 1024L) + 1L);
            }

            archive.Position = 0;
            DockerConfigurationException error = Assert.Throws<
                DockerConfigurationException>(() =>
                    DockerContextStore.Import("bad", archive, config.Options));

            Assert.Contains("too large", error.Message, StringComparison.OrdinalIgnoreCase);
            string hash = ContextHash("bad");
            Assert.False(Directory.Exists(Path.Combine(
                config.DirectoryPath,
                "contexts",
                "meta",
                hash)));
            Assert.False(Directory.Exists(Path.Combine(
                config.DirectoryPath,
                "contexts",
                "tls",
                hash)));
        }

        [Fact]
        public void Import_rejects_invalid_ssh_endpoint()
        {
            using TempConfig config = new();
            byte[] archive = RawTar(
                ("meta.json", "{\"Name\":\"bad\",\"Endpoints\":{\"docker\":{\"Host\":\"ssh://user:secret@docker.example\"}}}"));

            using MemoryStream stream = new(archive);
            DockerConfigurationException error = Assert.Throws<DockerConfigurationException>(
                () => DockerContextStore.Import("bad", stream, config.Options));

            Assert.Contains("password", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DockerContextResolver.List(config.Options));
        }

        [Fact]
        public void Import_rejects_path_traversal()
        {
            using TempConfig config = new();
            string slipped = Path.Combine(
                Path.GetDirectoryName(config.DirectoryPath)!,
                "escape.txt");
            string metaJson =
                "{\"Name\":\"bad\",\"Endpoints\":{\"docker\":"
                + "{\"Host\":\"tcp://escape.example:2376\"}}}";
            byte[] archive = RawTar(
                ("meta.json", metaJson),
                ("../escape.txt", "pwned"),
                ("tls/../../escape.txt", "pwned"));

            try
            {
                using MemoryStream stream = new(archive);
                DockerConfigurationException rejected = Assert.Throws<
                    DockerConfigurationException>(() =>
                        DockerContextStore.Import("bad", stream, config.Options));
                Assert.Contains(
                    "not a safe path",
                    rejected.Message,
                    StringComparison.Ordinal);
                Assert.False(File.Exists(slipped));
                Assert.False(File.Exists(Path.Combine(
                    config.DirectoryPath,
                    "contexts",
                    "meta",
                    ContextHash("bad"),
                    "meta.json")));
            }
            finally
            {
                if (File.Exists(slipped))
                    File.Delete(slipped);
            }
        }

        private static JsonObject ReadObject(string path)
        {
            return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        }

        private static string WriteFile(
            string directory,
            string name,
            string contents)
        {
            string path = Path.Combine(directory, name);
            File.WriteAllText(path, contents);
            return path;
        }

        private static string ContextHash(string name)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static void WriteZip(ZipArchive archive, string name, string text)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);
            using StreamWriter writer = new(entry.Open());
            writer.Write(text);
        }

        private static void WriteZip(
            ZipArchive archive,
            string name,
            long length)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);
            using Stream output = entry.Open();
            byte[] buffer = new byte[81920];
            long remaining = length;
            while (remaining > 0)
            {
                int count = (int)Math.Min(buffer.Length, remaining);
                output.Write(buffer, 0, count);
                remaining -= count;
            }
        }

        private static byte[] RawTar(params (string name, string text)[] files)
        {
            using MemoryStream output = new();
            foreach ((string name, string text) in files)
            {
                byte[] data = Encoding.UTF8.GetBytes(text);
                byte[] header = new byte[512];
                Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
                WriteOctal(header, 100, 420, 8);
                WriteOctal(header, 108, 0, 8);
                WriteOctal(header, 116, 0, 8);
                WriteOctal(header, 124, data.Length, 12);
                WriteOctal(header, 136, 0, 12);
                header[156] = (byte)'0';
                Encoding.ASCII.GetBytes("ustar\0").CopyTo(header, 257);
                Encoding.ASCII.GetBytes("00").CopyTo(header, 263);
                Array.Fill<byte>(header, (byte)' ', 148, 8);
                int sum = 0;
                foreach (byte item in header)
                    sum += item;

                WriteOctal(header, 148, sum, 7);
                header[155] = (byte)' ';
                output.Write(header);
                output.Write(data);
                int remainder = data.Length % 512;
                if (remainder != 0)
                    output.Write(new byte[512 - remainder]);
            }

            output.Write(new byte[1024]);
            return output.ToArray();
        }

        private static void WriteOctal(
            byte[] header,
            int offset,
            int value,
            int width)
        {
            string text = Convert.ToString(value, 8).PadLeft(width - 1, '0');
            Encoding.ASCII.GetBytes(text).CopyTo(header, offset);
        }

        private sealed class TempConfig : IDisposable
        {
            public TempConfig()
            {
                this.DirectoryPath = Path.Combine(
                    Path.GetTempPath(),
                    "ndocker-context-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(this.DirectoryPath);
                this.Options = new DockerContextResolverOptions
                {
                    ConfigDirectory = this.DirectoryPath,
                    UseEnvironment = false,
                };
            }

            public string DirectoryPath
            {
                get;
            }

            public DockerContextResolverOptions Options
            {
                get;
            }

            public void Dispose()
            {
                if (Directory.Exists(this.DirectoryPath))
                    Directory.Delete(this.DirectoryPath, recursive: true);
            }
        }
    }
}
