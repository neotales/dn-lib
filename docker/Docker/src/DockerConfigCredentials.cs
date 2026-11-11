using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Neotales.Docker
{

    /// <summary>
    /// Reads and writes Docker CLI credentials in <c>config.json</c>.
    /// </summary>
    public sealed class DockerConfigCredentials
    {
        /// <summary>
        /// The config key Docker uses for Docker Hub credentials.
        /// </summary>
        public const string DockerHubRegistry = "https://index.docker.io/v1/";

        private const string ConfigFileName = "config.json";
        private const int DefaultHelperTimeoutMilliseconds = 30_000;

        private static readonly JsonSerializerOptions jsonOptions = new()
        {
            WriteIndented = true,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        private readonly string[]? helperDirectories;
        private readonly int helperTimeoutMilliseconds;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerConfigCredentials"/> class.
        /// Creates a credential store for the Docker config directory.
        /// </summary>
        /// <param name="configDirectory">
        /// Directory that contains <c>config.json</c>. When omitted, the store
        /// uses <c>DOCKER_CONFIG</c> and then <c>~/.docker</c>.
        /// </param>
        public DockerConfigCredentials(string? configDirectory = null)
            : this(configDirectory, helperDirectories: null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerConfigCredentials"/> class. Creates a
        /// credential store that looks for helpers in <paramref name="helperDirectories"/> instead of
        /// <c>PATH</c>.
        /// </summary>
        /// <param name="configDirectory">
        /// The directory relative env_file and include paths are resolved against. Null resolves them
        /// against each source's own directory.
        /// </param>
        /// <param name="helperDirectories">
        /// The directories searched for a credential helper binary.
        /// </param>
        /// <param name="helperTimeoutMilliseconds">
        /// How long a credential helper may run before the store gives up on it and reads the config
        /// directly.
        /// </param>
        internal DockerConfigCredentials(
            string? configDirectory,
            IEnumerable<string>? helperDirectories,
            int helperTimeoutMilliseconds = DefaultHelperTimeoutMilliseconds)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
                helperTimeoutMilliseconds,
                0);
            this.ConfigDirectory = ResolveDirectory(configDirectory);
            this.helperTimeoutMilliseconds = helperTimeoutMilliseconds;
            if (helperDirectories is not null)
                this.helperDirectories = [.. helperDirectories];
        }

        /// <summary>
        /// Gets the directory that contains <c>config.json</c>.
        /// </summary>
        public string ConfigDirectory
        {
            get;
        }

        /// <summary>
        /// Gets the path of <c>config.json</c>.
        /// </summary>
        public string ConfigPath
            => Path.Combine(this.ConfigDirectory, ConfigFileName);

        /// <summary>
        /// Resolves the Docker config directory.
        /// </summary>
        /// <param name="configDirectory">
        /// Explicit directory. When set, environment variables are not read.
        /// </param>
        /// <returns>
        /// <paramref name="configDirectory"/>, <c>DOCKER_CONFIG</c>, or
        /// <c>~/.docker</c>.
        /// </returns>
        public static string ResolveDirectory(string? configDirectory)
        {
            if (!string.IsNullOrWhiteSpace(configDirectory))
                return configDirectory;

            string? fromEnvironment = Environment.GetEnvironmentVariable(
                "DOCKER_CONFIG");
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
                return fromEnvironment;

            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".docker");
        }

        /// <summary>
        /// Returns the <c>auths</c> key for <paramref name="server"/>.
        /// </summary>
        /// <param name="server">
        /// Registry name typed by the user. Empty means Docker Hub.
        /// </param>
        /// <returns>
        /// <see cref="DockerHubRegistry"/> for Docker Hub names, otherwise the
        /// trimmed server.
        /// </returns>
        public static string RegistryKey(string? server)
        {
            if (string.IsNullOrWhiteSpace(server))
                return DockerHubRegistry;

            string trimmed = server.Trim();
            if (IsDockerHub(trimmed))
                return DockerHubRegistry;

            return trimmed;
        }

        /// <summary>
        /// Returns the server name printed by logout.
        /// </summary>
        /// <param name="server">Registry name typed by the user.</param>
        /// <returns>
        /// The trimmed server, or <see cref="DockerHubRegistry"/> when the
        /// server was omitted.
        /// </returns>
        public static string DisplayServer(string? server)
        {
            if (string.IsNullOrWhiteSpace(server))
                return DockerHubRegistry;

            return server.Trim();
        }

        /// <summary>
        /// Stores credentials for <paramref name="server"/>.
        /// </summary>
        /// <param name="server">
        /// The registry server, or null for the Docker Hub default.
        /// </param>
        /// <param name="username">
        /// The registry user name.
        /// </param>
        /// <param name="secret">
        /// The password or identity token. It is written to the Docker config and is never logged or
        /// returned.
        /// </param>
        public void Store(string? server, string username, string secret)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(username);
            ArgumentNullException.ThrowIfNull(secret);
            string registryKey = RegistryKey(server);
            JsonObject root = this.Load();
            string? helper = ResolveHelper(root, registryKey, server);
            if (helper is not null)
            {
                this.StoreWithHelper(helper, registryKey, username, secret);
                MarkHelperAuth(root, registryKey);
            }
            else
            {
                WriteFileAuth(root, registryKey, username, secret);
            }

            this.Save(root);
        }

        /// <summary>
        /// Reads credentials for <paramref name="server"/>.
        /// </summary>
        /// <param name="server">
        /// Registry name. Empty reads Docker Hub credentials.
        /// </param>
        /// <returns>
        /// The stored credential, or <see langword="null"/> when nothing is
        /// stored.
        /// </returns>
        public DockerConfigCredential? Get(string? server)
        {
            string registryKey = RegistryKey(server);
            JsonObject root = this.Load();
            string? helper = ResolveHelper(root, registryKey, server);
            if (helper is not null)
                return this.GetFromHelper(helper, registryKey);

            return ReadFileAuth(root, registryKey);
        }

        /// <summary>
        /// Removes stored credentials for <paramref name="server"/>.
        /// </summary>
        /// <param name="server">
        /// Registry name. Empty removes Docker Hub credentials.
        /// </param>
        /// <returns>What logout removed or failed to erase.</returns>
        public DockerConfigLogoutResult Logout(string? server)
        {
            string registryKey = RegistryKey(server);
            JsonObject root = this.Load();
            string? helper = ResolveHelper(root, registryKey, server);
            bool hadEntry = RemoveAuth(root, registryKey, server);
            string? warning = null;
            if (helper is not null)
                warning = this.TryErase(helper, registryKey);

            if (hadEntry && File.Exists(this.ConfigPath))
                this.Save(root);

            return new DockerConfigLogoutResult(
                DisplayServer(server),
                hadEntry,
                helper is not null,
                warning);
        }

        private static string? ResolveHelper(
            JsonObject root,
            string registryKey,
            string? server)
        {
            if (root["credHelpers"] is JsonObject helpers)
            {
                string? named = ReadString(helpers, registryKey);
                if (named is null && !string.IsNullOrWhiteSpace(server))
                    named = ReadString(helpers, server.Trim());

                if (!string.IsNullOrWhiteSpace(named))
                    return named.Trim();
            }

            string? store = ReadString(root, "credsStore");
            if (string.IsNullOrWhiteSpace(store))
                return null;

            return store.Trim();
        }

        private static string? ReadString(JsonObject obj, string name)
        {
            if (obj[name] is not JsonValue value)
                return null;

            if (!value.TryGetValue(out string? text))
                return null;

            return text;
        }

        private static void WriteFileAuth(
            JsonObject root,
            string registryKey,
            string username,
            string secret)
        {
            JsonObject auths = Auths(root);
            JsonObject entry = Entry(auths, registryKey);
            entry.Remove("username");
            entry.Remove("password");
            entry["auth"] = Encode(username, secret);
        }

        private static void MarkHelperAuth(JsonObject root, string registryKey)
        {
            JsonObject auths = Auths(root);
            JsonObject entry = Entry(auths, registryKey);
            entry.Remove("auth");
            entry.Remove("username");
            entry.Remove("password");
        }

        private static JsonObject Auths(JsonObject root)
        {
            if (root["auths"] is null)
            {
                JsonObject created = new();
                root["auths"] = created;
                return created;
            }

            if (root["auths"] is JsonObject auths)
                return auths;

            throw new DockerConfigurationException(
                "Docker config.json auths must be a JSON object.");
        }

        private static JsonObject Entry(JsonObject auths, string registryKey)
        {
            if (auths[registryKey] is JsonObject existing)
                return existing;

            JsonObject created = new();
            auths[registryKey] = created;
            return created;
        }

        private static bool RemoveAuth(
            JsonObject root,
            string registryKey,
            string? server)
        {
            if (root["auths"] is null)
                return false;

            if (root["auths"] is not JsonObject auths)
            {
                throw new DockerConfigurationException(
                    "Docker config.json auths must be a JSON object.");
            }

            bool removed = auths.Remove(registryKey);
            if (string.IsNullOrWhiteSpace(server))
                return removed;

            string trimmed = server.Trim();
            if (string.Equals(trimmed, registryKey, StringComparison.Ordinal))
                return removed;

            bool removedAlias = auths.Remove(trimmed);
            return removed || removedAlias;
        }

        private static DockerConfigCredential? ReadFileAuth(
            JsonObject root,
            string registryKey)
        {
            if (root["auths"] is not JsonObject auths)
                return null;

            if (auths[registryKey] is not JsonObject entry)
                return null;

            string? encoded = ReadString(entry, "auth");
            if (string.IsNullOrWhiteSpace(encoded))
                return null;

            (string username, string secret) = Decode(registryKey, encoded);
            return new DockerConfigCredential(registryKey, username, secret);
        }

        private static string Encode(string username, string secret)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(username + ":" + secret);
            return Convert.ToBase64String(bytes);
        }

        private static (string username, string secret) Decode(
            string registryKey,
            string encoded)
        {
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(encoded);
            }
            catch (FormatException)
            {
                throw new DockerConfigurationException(
                    $"Docker config auth for '{registryKey}' is not valid base64.");
            }

            string text = Encoding.UTF8.GetString(bytes);
            int split = text.IndexOf(':');
            if (split <= 0)
            {
                throw new DockerConfigurationException(
                    $"Docker config auth for '{registryKey}' is missing a username.");
            }

            return (text[..split], text[(split + 1)..]);
        }

        private static DockerConfigCredential ParseHelperGet(
            string helper,
            string registryKey,
            string output)
        {
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(output);
            }
            catch (JsonException)
            {
                throw new DockerConfigurationException(
                    "Credential helper '"
                    + HelperProgram(helper)
                    + "' get returned invalid JSON.");
            }

            if (node is not JsonObject obj)
            {
                throw new DockerConfigurationException(
                    "Credential helper '"
                    + HelperProgram(helper)
                    + "' get returned invalid JSON.");
            }

            string? username = ReadString(obj, "Username");
            string? secret = ReadString(obj, "Secret");
            if (username is null || secret is null)
            {
                throw new DockerConfigurationException(
                    "Credential helper '"
                    + HelperProgram(helper)
                    + "' get did not return Username and Secret.");
            }

            return new DockerConfigCredential(registryKey, username, secret);
        }

        private static string HelperProgram(string helper)
            => "docker-credential-" + helper;

        private static bool IsSafeHelperName(string helper)
        {
            if (helper.Length is 0 or > 128)
                return false;

            if (helper.Contains("..", StringComparison.Ordinal))
                return false;

            foreach (char character in helper)
            {
                if (char.IsAsciiLetterOrDigit(character))
                    continue;

                if (character is '.' or '_' or '-')
                    continue;

                return false;
            }

            return true;
        }

        private static bool IsDockerHub(string server)
        {
            if (server.Equals("docker.io", StringComparison.OrdinalIgnoreCase))
                return true;

            if (server.Equals(
                "index.docker.io",
                StringComparison.OrdinalIgnoreCase))
                return true;

            if (server.Equals(
                "registry-1.docker.io",
                StringComparison.OrdinalIgnoreCase))
                return true;

            if (server.Equals(
                DockerHubRegistry,
                StringComparison.OrdinalIgnoreCase))
                return true;

            if (server.Equals(
                "https://index.docker.io/v1",
                StringComparison.OrdinalIgnoreCase))
                return true;

            if (server.Equals(
                "http://index.docker.io/v1/",
                StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private static bool IsCredentialNotFound(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            if (text.Contains(
                "credentials not found",
                StringComparison.OrdinalIgnoreCase))
                return true;

            return text.Contains(
                "not found in native keychain",
                StringComparison.OrdinalIgnoreCase);
        }

        private static void RestrictDirectory(string path)
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                return;

            UnixFileMode mode = UnixFileMode.UserRead
                | UnixFileMode.UserWrite
                | UnixFileMode.UserExecute;
            File.SetUnixFileMode(path, mode);
        }

        private static void RestrictToUser(string path)
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                return;

            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        private JsonObject Load()
        {
            if (!File.Exists(this.ConfigPath))
                return new();

            string text = File.ReadAllText(this.ConfigPath);
            if (string.IsNullOrWhiteSpace(text))
                return new();

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(text);
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"Docker config '{this.ConfigPath}' is not valid JSON: "
                    + exception.Message);
            }

            if (node is JsonObject root)
                return root;

            throw new DockerConfigurationException(
                $"Docker config '{this.ConfigPath}' must be a JSON object.");
        }

        private void Save(JsonObject root)
        {
            bool created = !Directory.Exists(this.ConfigDirectory);
            Directory.CreateDirectory(this.ConfigDirectory);
            if (created)
                RestrictDirectory(this.ConfigDirectory);

            string temporary = this.ConfigPath
                + "."
                + Guid.NewGuid().ToString("N")
                + ".tmp";
            string text = root.ToJsonString(jsonOptions) + Environment.NewLine;
            try
            {
                File.WriteAllText(temporary, text);
                RestrictToUser(temporary);
                File.Move(temporary, this.ConfigPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);

                throw;
            }
        }

        private void StoreWithHelper(
            string helper,
            string registryKey,
            string username,
            string secret)
        {
            JsonObject payload = new()
            {
                ["ServerURL"] = registryKey,
                ["Username"] = username,
                ["Secret"] = secret,
            };
            this.RunHelper(helper, "store", payload.ToJsonString());
        }

        private DockerConfigCredential? GetFromHelper(
            string helper,
            string registryKey)
        {
            string output;
            try
            {
                output = this.RunHelper(helper, "get", registryKey);
            }
            catch (DockerConfigurationException exception)
                when (IsCredentialNotFound(exception.Message))
            {
                return null;
            }

            return ParseHelperGet(helper, registryKey, output);
        }

        private string? TryErase(string helper, string registryKey)
        {
            try
            {
                this.RunHelper(helper, "erase", registryKey);
                return null;
            }
            catch (DockerConfigurationException exception)
                when (IsCredentialNotFound(exception.Message))
            {
                return null;
            }
            catch (DockerConfigurationException exception)
            {
                return exception.Message;
            }
        }

        private string RunHelper(string helper, string operation, string input)
        {
            string program = this.FindHelper(helper);
            ProcessStartInfo start = new()
            {
                FileName = program,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardInputEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add(operation);
            using Process process = new()
            {
                StartInfo = start,
            };
            try
            {
                process.Start();
            }
            catch (Exception exception)
            {
                throw new DockerConfigurationException(
                    $"Credential helper '{HelperProgram(helper)}' could not be started: "
                    + exception.Message);
            }

            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();
            try
            {
                process.StandardInput.Write(input);
                process.StandardInput.Close();
            }
            catch (IOException exception)
            {
                throw new DockerConfigurationException(
                    $"Credential helper '{HelperProgram(helper)}' closed before accepting input: "
                    + exception.Message);
            }

            if (!process.WaitForExit(this.helperTimeoutMilliseconds))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process exited between the timeout and the kill request.
                }

                process.WaitForExit(1_000);
                try
                {
                    Task.WhenAll(stdoutTask, stderrTask).Wait(1_000);
                }
                catch (AggregateException)
                {
                    // The helper was terminated while its redirected streams were closing.
                }

                throw new DockerConfigurationException(
                    $"Credential helper '{HelperProgram(helper)}' did not exit within "
                    + $"{this.helperTimeoutMilliseconds} ms.");
            }

            string stdout = stdoutTask.GetAwaiter().GetResult();
            string stderr = stderrTask.GetAwaiter().GetResult();
            if (process.ExitCode == 0)
                return stdout;

            if (IsCredentialNotFound(stderr))
            {
                throw new DockerConfigurationException(
                    "credentials not found in native keychain");
            }

            throw new DockerConfigurationException(
                "Credential helper '"
                + HelperProgram(helper)
                + "' "
                + operation
                + " failed (exit "
                + process.ExitCode
                + ").");
        }

        private string FindHelper(string helper)
        {
            if (!IsSafeHelperName(helper))
            {
                throw new DockerConfigurationException(
                    $"Credential helper name '{helper}' is not valid.");
            }

            string fileName = HelperProgram(helper);
            foreach (string directory in this.HelperSearchPath())
            {
                string candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                    return candidate;

                if (!OperatingSystem.IsWindows())
                    continue;

                string windows = candidate + ".exe";
                if (File.Exists(windows))
                    return windows;
            }

            throw new DockerConfigurationException(
                $"Credential helper '{fileName}' was not found on PATH.");
        }

        private string[] HelperSearchPath()
        {
            if (this.helperDirectories is not null)
                return this.helperDirectories;

            string? path = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(path))
                return [];

            return path.Split(
                Path.PathSeparator,
                StringSplitOptions.RemoveEmptyEntries);
        }
    }

    /// <summary>
    /// A username and secret read from the Docker config.
    /// </summary>
    public sealed class DockerConfigCredential
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DockerConfigCredential"/> class.
        /// Creates a credential for <paramref name="server"/>.
        /// </summary>
        /// <param name="server">Config key for the registry.</param>
        /// <param name="username">Registry user name.</param>
        /// <param name="secret">Password or identity token.</param>
        public DockerConfigCredential(
            string server,
            string username,
            string secret)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(server);
            ArgumentNullException.ThrowIfNull(username);
            ArgumentNullException.ThrowIfNull(secret);
            this.Server = server;
            this.Username = username;
            this.Secret = secret;
        }

        /// <summary>Gets the registry config key.</summary>
        public string Server
        {
            get;
        }

        /// <summary>Gets the registry user name.</summary>
        public string Username
        {
            get;
        }

        /// <summary>Gets the password or identity token.</summary>
        public string Secret
        {
            get;
        }

        /// <summary>
        /// Returns the registry key without the secret.
        /// </summary>
        /// <returns>A display string that omits the secret.</returns>
        public override string ToString()
            => "Docker config credential for '" + this.Server + "'";
    }

    /// <summary>
    /// Describes a logout against the Docker config.
    /// </summary>
    public sealed class DockerConfigLogoutResult
    {

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerConfigLogoutResult"/> class. Creates a
        /// logout result.
        /// </summary>
        /// <param name="server">
        /// The registry server, or null for the Docker Hub default.
        /// </param>
        /// <param name="hadEntry">
        /// Whether the Docker config held an entry for this server before the logout.
        /// </param>
        /// <param name="hadHelper">
        /// Whether a credential helper was configured for this server.
        /// </param>
        /// <param name="warning">
        /// What the logout could not remove, or null when it removed everything.
        /// </param>
        public DockerConfigLogoutResult(
            string server,
            bool hadEntry,
            bool hadHelper,
            string? warning)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(server);
            this.Server = server;
            this.HadEntry = hadEntry;
            this.HadHelper = hadHelper;
            this.Warning = warning;
        }

        /// <summary>Gets the server name printed by logout.</summary>
        public string Server
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether <c>auths</c> contained the server.
        /// </summary>
        public bool HadEntry
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether a credential helper is configured.
        /// </summary>
        public bool HadHelper
        {
            get;
        }

        /// <summary>
        /// Gets helper failure text that should be shown as a warning.
        /// </summary>
        public string? Warning
        {
            get;
        }
    }
}
