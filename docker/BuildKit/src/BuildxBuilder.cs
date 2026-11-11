using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Buildx builder metadata read from an instance file. This type does not dial it.
    /// </summary>
    public sealed record BuildxBuilder(string Name, string Driver, IReadOnlyList<BuildxNode> Nodes);

    /// <summary>One node stored in a Buildx builder instance.</summary>
    public sealed record BuildxNode(string Name, string Endpoint);

    /// <summary>The result of resolving Buildx metadata to an explicit buildkitd address.</summary>
    public abstract record BuildxResolution
    {
        private BuildxResolution()
        {
        }

        /// <summary>A remote driver whose nodes are explicit buildkitd addresses.</summary>
        public sealed record Ready(
            BuildKitEndpoint Endpoint,
            IReadOnlyList<BuildKitEndpoint> Endpoints) : BuildxResolution;

        /// <summary>A driver or endpoint this client will not dial.</summary>
        public sealed record Unsupported(string Driver, string Reason) : BuildxResolution;
    }

    /// <summary>
    /// Reads Buildx instance JSON and resolves only a remote <c>tcp://</c> or
    /// <c>unix://</c> buildkitd. Docker, docker-container, and kubernetes drivers
    /// stay unsupported. Nothing here shells out to <c>docker buildx</c>.
    /// </summary>
    public static class BuildxBuilderStore
    {
        private static readonly JsonSerializerOptions jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>Reads one builder instance file.</summary>
        /// <param name="instancesDirectory">The Buildx <c>instances</c> directory.</param>
        /// <param name="name">The builder name. This is a single path segment.</param>
        /// <returns>The parsed builder.</returns>
        public static BuildxBuilder Read(string instancesDirectory, string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(instancesDirectory);
            if (!IsBuilderName(name))
            {
                throw new BuildKitConfigurationException(
                    $"Buildx builder name '{name}' is not a single instance file name.");
            }

            var root = Path.GetFullPath(instancesDirectory);
            var path = Path.GetFullPath(Path.Combine(root, name));
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new BuildKitConfigurationException(
                    $"Buildx builder name '{name}' escapes the instance directory.");
            }

            if (!File.Exists(path))
            {
                throw new BuildKitConfigurationException(
                    $"Buildx builder '{name}' was not found in '{root}'.");
            }

            return Parse(name, File.ReadAllText(path));
        }

        /// <summary>
        /// Lists the builders a Buildx store knows about, without contacting a
        /// daemon. A file that is not builder instance JSON is skipped, because one
        /// unreadable file must not hide the builders beside it.
        /// </summary>
        /// <param name="instancesDirectory">The Buildx <c>instances</c> directory.</param>
        /// <returns>The builders, ordered by name. Empty when the store is absent.</returns>
        public static IReadOnlyList<BuildxBuilder> List(string instancesDirectory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(instancesDirectory);

            var root = Path.GetFullPath(instancesDirectory);
            if (!Directory.Exists(root))
                return [];

            var builders = new List<BuildxBuilder>();
            foreach (var path in Directory.EnumerateFiles(root).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(path);
                if (!IsBuilderName(name))
                    continue;

                try
                {
                    builders.Add(Parse(name, File.ReadAllText(path)));
                }
                catch (BuildKitConfigurationException)
                {
                    // Not a builder this client can describe. Listing the others
                    // still tells the caller what the store holds.
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            return builders;
        }

        /// <summary>Resolves a named builder to the buildkitd addresses it names.</summary>
        /// <param name="instancesDirectory">The Buildx <c>instances</c> directory.</param>
        /// <param name="name">The builder name. This is a single path segment.</param>
        /// <returns>
        /// A ready endpoint when the builder is a remote driver with explicit
        /// <c>tcp://</c> or <c>unix://</c> nodes. Every other driver is unsupported.
        /// </returns>
        public static BuildxResolution Resolve(string instancesDirectory, string name)
            => Resolve(Read(instancesDirectory, name));

        /// <summary>
        /// Resolves a builder to buildkitd endpoints. Only the remote driver can
        /// succeed, and only when every node parses as an explicit buildkitd address.
        /// </summary>
        /// <param name="builder">Builder metadata.</param>
        /// <returns>A ready endpoint or an unsupported driver.</returns>
        public static BuildxResolution Resolve(BuildxBuilder builder)
        {
            ArgumentNullException.ThrowIfNull(builder);
            if (!builder.Driver.Equals("remote", StringComparison.OrdinalIgnoreCase))
            {
                return new BuildxResolution.Unsupported(
                    builder.Driver,
                    Reason(builder.Driver));
            }

            if (builder.Nodes.Count == 0)
            {
                return new BuildxResolution.Unsupported(
                    builder.Driver,
                    "The remote driver has no buildkitd nodes.");
            }

            var endpoints = new List<BuildKitEndpoint>(builder.Nodes.Count);
            foreach (var node in builder.Nodes)
            {
                try
                {
                    endpoints.Add(BuildKitEndpoint.Parse(node.Endpoint));
                }
                catch (BuildKitConfigurationException exception)
                {
                    return new BuildxResolution.Unsupported(builder.Driver, exception.Message);
                }
            }

            return new BuildxResolution.Ready(endpoints[0], endpoints);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Buildx metadata is deserialized only into the internal, statically known BuilderFile model.")]
        private static BuildxBuilder Parse(string name, string json)
        {
            BuilderFile? file;
            try
            {
                file = JsonSerializer.Deserialize<BuilderFile>(json, jsonOptions);
            }
            catch (JsonException)
            {
                throw new BuildKitConfigurationException(
                    $"Buildx builder '{name}' is not valid instance JSON.");
            }

            if (file is null || string.IsNullOrWhiteSpace(file.Driver))
            {
                throw new BuildKitConfigurationException(
                    $"Buildx builder '{name}' has no driver.");
            }

            var nodes = new List<BuildxNode>();
            foreach (var node in file.Nodes ?? [])
            {
                if (string.IsNullOrWhiteSpace(node.Endpoint))
                {
                    throw new BuildKitConfigurationException(
                        $"Buildx builder '{name}' has a node without an endpoint.");
                }

                nodes.Add(new BuildxNode(node.Name ?? string.Empty, node.Endpoint));
            }

            return new BuildxBuilder(file.Name ?? name, file.Driver, nodes);
        }

        private static bool IsBuilderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
                return false;

            foreach (var character in name)
            {
                var ok = char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '-';
                if (!ok)
                    return false;
            }

            return true;
        }

        private static string Reason(string driver)
        {
            if (driver.Equals("docker", StringComparison.OrdinalIgnoreCase))
            {
                return "The docker driver uses the Engine, not an explicit buildkitd endpoint.";
            }

            if (driver.Equals("docker-container", StringComparison.OrdinalIgnoreCase))
            {
                return "The docker-container driver dials a Buildx-managed container. " +
                    "This client does not shell out to docker.";
            }

            if (driver.Equals("kubernetes", StringComparison.OrdinalIgnoreCase))
                return "The kubernetes driver is not supported.";

            return $"Buildx driver '{driver}' is not supported.";
        }

        private sealed class BuilderFile
        {
            public string? Name
            {
                get;
                set;
            }

            public string? Driver
            {
                get;
                set;
            }

            public List<NodeFile>? Nodes
            {
                get;
                set;
            }
        }

        private sealed class NodeFile
        {
            public string? Name
            {
                get;
                set;
            }

            public string? Endpoint
            {
                get;
                set;
            }
        }
    }
}
