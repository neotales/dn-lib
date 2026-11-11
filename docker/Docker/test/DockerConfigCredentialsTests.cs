using System.Text;
using System.Text.Json.Nodes;

namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerConfigCredentialsTests : IDisposable
    {
        private readonly string directory;

        public DockerConfigCredentialsTests()
        {
            this.directory = Directory.CreateTempSubdirectory("docker-config-").FullName;
        }

        public void Dispose()
        {
            Directory.Delete(this.directory, recursive: true);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("docker.io")]
        [InlineData("DOCKER.IO")]
        [InlineData("index.docker.io")]
        [InlineData("registry-1.docker.io")]
        [InlineData("https://index.docker.io/v1/")]
        [InlineData("https://index.docker.io/v1")]
        [InlineData("http://index.docker.io/v1/")]
        public void Docker_hub_names_share_one_config_key(string? server)
        {
            Assert.Equal(
                "https://index.docker.io/v1/",
                DockerConfigCredentials.RegistryKey(server));
        }

        [Fact]
        public void Store_and_get_round_trip_base64_auth()
        {
            const string username = "octocat";
            const string secret = "s3cret:päss";
            DockerConfigCredentials credentials = this.Create();

            credentials.Store("ghcr.io", username, secret);

            string expected = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(username + ":" + secret));
            Assert.DoesNotContain('\n', expected);
            Assert.DoesNotContain('\r', expected);
            JsonObject root = this.ReadConfig();
            string? auth = root["auths"]?["ghcr.io"]?["auth"]?.GetValue<string>();
            Assert.Equal(expected, auth);
            string text = File.ReadAllText(credentials.ConfigPath);
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            DockerConfigCredential stored = credentials.Get("ghcr.io")!;
            Assert.Equal("ghcr.io", stored.Server);
            Assert.Equal(username, stored.Username);
            Assert.Equal(secret, stored.Secret);
        }

        [Fact]
        public void Store_preserves_unrelated_config_keys_and_email()
        {
            DockerConfigCredentials credentials = this.Create();
            string original = """
                {
                  "currentContext": "remote",
                  "plugins": { "debug": "enabled" },
                  "auths": {
                    "ghcr.io": {
                      "auth": "b2xk",
                      "email": "dev@example.com"
                    },
                    "quay.io": { "auth": "cXVheQ==" }
                  }
                }
                """;
            File.WriteAllText(credentials.ConfigPath, original);

            credentials.Store("ghcr.io", "octocat", "s3cret");

            JsonObject root = this.ReadConfig();
            Assert.Equal("remote", root["currentContext"]!.GetValue<string>());
            Assert.Equal(
                "enabled",
                root["plugins"]!["debug"]!.GetValue<string>());
            JsonObject ghcr = root["auths"]!["ghcr.io"]!.AsObject();
            Assert.Equal("dev@example.com", ghcr["email"]!.GetValue<string>());
            Assert.False(ghcr.ContainsKey("password"));
            Assert.Equal(
                "cXVheQ==",
                root["auths"]!["quay.io"]!["auth"]!.GetValue<string>());
            Assert.DoesNotContain(
                "s3cret",
                File.ReadAllText(credentials.ConfigPath),
                StringComparison.Ordinal);
        }

        [Fact]
        public void Logout_removes_the_server_and_keeps_other_auths()
        {
            DockerConfigCredentials credentials = this.Create();
            credentials.Store("ghcr.io", "octocat", "s3cret");
            credentials.Store("quay.io", "other", "kept");

            DockerConfigLogoutResult result = credentials.Logout("ghcr.io");

            Assert.Equal("ghcr.io", result.Server);
            Assert.True(result.HadEntry);
            Assert.False(result.HadHelper);
            Assert.Null(result.Warning);
            Assert.Null(credentials.Get("ghcr.io"));
            Assert.Equal("other", credentials.Get("quay.io")!.Username);
            JsonObject root = this.ReadConfig();
            Assert.False(root["auths"]!.AsObject().ContainsKey("ghcr.io"));
            Assert.True(root["auths"]!.AsObject().ContainsKey("quay.io"));
        }

        [Fact]
        public void Docker_io_maps_to_the_docker_hub_key()
        {
            DockerConfigCredentials credentials = this.Create();

            credentials.Store("docker.io", "octocat", "s3cret");

            JsonObject auths = this.ReadConfig()["auths"]!.AsObject();
            Assert.True(auths.ContainsKey("https://index.docker.io/v1/"));
            Assert.False(auths.ContainsKey("docker.io"));
            Assert.Equal(
                "octocat",
                credentials.Get("docker.io")!.Username);
            Assert.Equal(
                "s3cret",
                credentials.Get(null)!.Secret);
            DockerConfigLogoutResult result = credentials.Logout("docker.io");
            Assert.Equal("docker.io", result.Server);
            Assert.True(result.HadEntry);
            Assert.Null(credentials.Get("https://index.docker.io/v1/"));
            Assert.False(
                this.ReadConfig()["auths"]!.AsObject().ContainsKey(
                    "https://index.docker.io/v1/"));
        }

        [Fact]
        public void Logout_of_a_missing_entry_reports_nothing_stored()
        {
            DockerConfigCredentials credentials = this.Create();
            string original = """
                { "currentContext": "remote" }
                """;
            File.WriteAllText(credentials.ConfigPath, original);
            string before = File.ReadAllText(credentials.ConfigPath);

            DockerConfigLogoutResult result = credentials.Logout("ghcr.io");

            Assert.Equal("ghcr.io", result.Server);
            Assert.False(result.HadEntry);
            Assert.False(result.HadHelper);
            Assert.Null(result.Warning);
            Assert.Equal(before, File.ReadAllText(credentials.ConfigPath));
        }

        [Fact]
        public void Missing_helper_warns_without_a_not_logged_in_result()
        {
            DockerConfigCredentials credentials = this.Create();
            string original = """
                {
                  "credsStore": "missing-helper",
                  "currentContext": "remote"
                }
                """;
            File.WriteAllText(credentials.ConfigPath, original);

            DockerConfigLogoutResult result = credentials.Logout("ghcr.io");

            Assert.False(result.HadEntry);
            Assert.True(result.HadHelper);
            Assert.Contains(
                "docker-credential-missing-helper",
                result.Warning,
                StringComparison.Ordinal);
            Assert.Equal(
                "remote",
                this.ReadConfig()["currentContext"]!.GetValue<string>());
        }

        [Fact]
        public void Credential_helper_store_get_and_erase()
        {
            string bin = Path.Combine(this.directory, "bin");
            Directory.CreateDirectory(bin);
            string script = Path.Combine(bin, "docker-credential-fake");
            string program = """
                #!/bin/sh
                set -eu
                cmd="${1:-}"
                dest="$(CDPATH= cd -- "$(dirname "$0")" && pwd)/data"
                mkdir -p "$dest"
                case "$cmd" in
                  store)
                    cat > "$dest/store.json"
                    ;;
                  get)
                    if [ ! -f "$dest/store.json" ]; then
                      echo "credentials not found in native keychain" >&2
                      exit 1
                    fi
                    cat "$dest/store.json"
                    ;;
                  erase)
                    cat > "$dest/erase.txt"
                    rm -f "$dest/store.json"
                    ;;
                  *)
                    echo "unknown command" >&2
                    exit 1
                    ;;
                esac
                """;
            File.WriteAllText(script, program);
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                Assert.Skip("credential helper script requires Unix permissions");

            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                UnixFileMode mode = UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute;
                File.SetUnixFileMode(script, mode);
            }

            DockerConfigCredentials credentials = new(
                this.directory,
                [bin]);
            string original = """
                {
                  "currentContext": "remote",
                  "credsStore": "not-used",
                  "credHelpers": { "ghcr.io": "fake" }
                }
                """;
            File.WriteAllText(credentials.ConfigPath, original);

            credentials.Store("ghcr.io", "octocat", "s3cret");

            JsonObject root = this.ReadConfig();
            Assert.Equal("remote", root["currentContext"]!.GetValue<string>());
            JsonObject entry = root["auths"]!["ghcr.io"]!.AsObject();
            Assert.False(entry.ContainsKey("auth"));
            Assert.DoesNotContain(
                "s3cret",
                File.ReadAllText(credentials.ConfigPath),
                StringComparison.Ordinal);
            JsonObject stored = JsonNode.Parse(
                File.ReadAllText(Path.Combine(bin, "data", "store.json")))!
                .AsObject();
            Assert.Equal("ghcr.io", stored["ServerURL"]!.GetValue<string>());
            Assert.Equal("octocat", stored["Username"]!.GetValue<string>());
            Assert.Equal("s3cret", stored["Secret"]!.GetValue<string>());
            Assert.Equal("octocat", credentials.Get("ghcr.io")!.Username);
            Assert.Equal("s3cret", credentials.Get("ghcr.io")!.Secret);

            DockerConfigLogoutResult result = credentials.Logout("ghcr.io");

            Assert.True(result.HadHelper);
            Assert.True(result.HadEntry);
            Assert.Null(result.Warning);
            Assert.Equal(
                "ghcr.io",
                File.ReadAllText(Path.Combine(bin, "data", "erase.txt")));
            Assert.False(
                this.ReadConfig()["auths"]!.AsObject().ContainsKey("ghcr.io"));
            Assert.Null(credentials.Get("ghcr.io"));
        }

        [Fact]
        public void Credential_helper_timeout_is_bounded()
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                Assert.Skip("credential helper script requires Unix permissions");

            string bin = Path.Combine(this.directory, "bin");
            Directory.CreateDirectory(bin);
            string script = Path.Combine(bin, "docker-credential-slow");
            File.WriteAllText(script, "#!/bin/sh\nsleep 5\n");
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                UnixFileMode mode = UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute;
                File.SetUnixFileMode(script, mode);
            }

            DockerConfigCredentials credentials = new(
                this.directory,
                [bin],
                helperTimeoutMilliseconds: 100);
            File.WriteAllText(
                credentials.ConfigPath,
                "{\"credHelpers\":{\"ghcr.io\":\"slow\"}}");

            DockerConfigurationException exception = Assert.Throws<DockerConfigurationException>(
                () => credentials.Get("ghcr.io"));

            Assert.Contains("did not exit within 100 ms", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Explicit_directory_is_used_as_given()
        {
            string resolved = DockerConfigCredentials.ResolveDirectory(this.directory);
            Assert.Equal(this.directory, resolved);
            Assert.Equal(
                Path.Combine(this.directory, "config.json"),
                this.Create().ConfigPath);
        }

        private DockerConfigCredentials Create()
            => new(this.directory);

        private JsonObject ReadConfig()
        {
            return JsonNode.Parse(File.ReadAllText(
                Path.Combine(this.directory, "config.json")))!.AsObject();
        }
    }
}
