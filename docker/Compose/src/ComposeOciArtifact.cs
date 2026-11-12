using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Neotales.Docker.Compose
{

    /// <summary>A deterministic, transport-neutral OCI Compose application artifact.</summary>
    public sealed record ComposeOciArtifact(
        string ArtifactType,
        string ConfigMediaType,
        string LayerMediaType,
        byte[] Config,
        byte[] Layer,
        string ConfigDigest,
        string LayerDigest,
        byte[] Manifest,
        string ManifestDigest)
    {
        /// <summary>Gets the primary source filename annotation.</summary>
        public string FileName { get; init; } = "compose.yaml";

        /// <summary>Gets subsequent Compose, extends, and env-file layers in manifest order.</summary>
        public IReadOnlyList<ComposeOciLayer> AdditionalLayers { get; init; } = [];
    }

    /// <summary>An additional file layer in the Docker Compose publish layout.</summary>
    /// <param name="MediaType">Compose YAML or env-file media type.</param>
    /// <param name="FileName">The basename from the Compose file/envfile annotation.</param>
    /// <param name="Content">Raw file bytes, not an archive.</param>
    /// <param name="Digest">The SHA-256 digest of Content.</param>
    /// <param name="IsExtends">Whether this is an auxiliary extends source, rather than a top-level override.</param>
    public sealed record ComposeOciLayer(string MediaType, string FileName, byte[] Content, string Digest, bool IsExtends = false);

    /// <summary>Builds the safe, deterministic artifact payload later consumed by an OCI registry client.</summary>
    public static class ComposeOciArtifactBuilder
    {

        /// <summary>
        /// The artifact type recorded in the manifest.
        /// </summary>
        public const string ArtifactMediaType = "application/vnd.docker.compose.project";

        /// <summary>
        /// The media type of the config blob.
        /// </summary>
        public const string ConfigMediaType = "application/vnd.oci.empty.v1+json";

        /// <summary>
        /// The media type of the source layer blob.
        /// </summary>
        public const string LayerMediaType = "application/vnd.docker.compose.file+yaml";

        /// <summary>The OCI 1.0 Compose identity fallback used by docker compose publish.</summary>
        public const string LegacyConfigMediaType = "application/vnd.docker.compose.config.empty.v1+json";

        /// <summary>The raw env-file layer media type used by docker compose publish.</summary>
        public const string EnvFileMediaType = "application/vnd.docker.compose.envfile";

        /// <summary>
        /// OCI 1.1 image manifest. Distribution registries reject the withdrawn
        /// <c>application/vnd.oci.artifact.manifest.v1+json</c> document.
        /// </summary>
        public const string ManifestMediaType = "application/vnd.oci.image.manifest.v1+json";

        private static readonly Regex sensitiveName = new(
            "(?:password|passwd|secret|token|credential|api[_-]?key|auth)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Creates deterministic config, layer, and manifest bytes without performing registry I/O. The
        /// initial profile deliberately accepts only a self-contained project: no secrets, bind mounts,
        /// or sensitive environment/label values can enter artifact bytes.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeOciArtifact Create(ComposeProject project)
        {
            ArgumentNullException.ThrowIfNull(project);
            if (project.Diagnostics.Any(diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error))
                throw new DockerConfigurationException("Compose project contains validation errors and cannot be packaged as an OCI artifact.");
            ValidateSafeProject(project);

            var config = "{}"u8.ToArray();
            var layer = ComposePublishSource.Write(project);
            var configDigest = Digest(config);
            var layerDigest = Digest(layer);
            var manifest = Encoding.UTF8.GetBytes(
                $"{{\"schemaVersion\":2,\"mediaType\":\"{ManifestMediaType}\",\"artifactType\":\"{ArtifactMediaType}\",\"config\":{{\"mediaType\":\"{ConfigMediaType}\",\"digest\":\"{configDigest}\",\"size\":{config.Length},\"data\":\"e30=\"}},\"layers\":[{{\"mediaType\":\"{LayerMediaType}\",\"digest\":\"{layerDigest}\",\"size\":{layer.Length},\"annotations\":{{\"com.docker.compose.file\":\"compose.yaml\"}}}}]}}");
            return new(ArtifactMediaType, ConfigMediaType, LayerMediaType, config, layer, configDigest, layerDigest, manifest, Digest(manifest));
        }

        private static void ValidateSafeProject(ComposeProject project)
        {
            if (project.Secrets.Count > 0 || project.Services.Values.Any(service => service.Secrets.Count > 0))
                throw new DockerConfigurationException("OCI Compose artifacts do not package secrets in the initial profile.");
            if (project.Configs.Values.Any(resource => resource.File is not null || resource.Environment is not null || resource.Content is not null))
                throw new DockerConfigurationException("OCI Compose artifacts do not package file- or environment-backed configs in the initial profile.");
            var resources = project.Networks.Values
                .Concat(project.Volumes.Values)
                .Concat(project.Configs.Values)
                .Concat(project.Secrets.Values);
            if (resources.Any(resource => resource.Labels.Keys.Any(sensitiveName.IsMatch)))
                throw new DockerConfigurationException("OCI Compose artifacts do not package resources with sensitive labels in the initial profile.");
            foreach (var service in project.Services.Values)
            {
                if (service.Mounts.Any(mount => mount.Type == ComposeMountType.Bind))
                    throw new DockerConfigurationException($"OCI Compose artifact service '{service.Name}' contains a host bind mount.");
                if (service.Environment.Keys.Any(sensitiveName.IsMatch)
                    || service.Labels.Keys.Any(sensitiveName.IsMatch)
                    || service.Annotations.Keys.Any(sensitiveName.IsMatch))
                    throw new DockerConfigurationException($"OCI Compose artifact service '{service.Name}' contains a sensitive environment variable or label.");
                if (service.Build is not null
                    || service.UseApiSocket
                    || service.EnvFiles.Count > 0
                    || service.LabelFiles.Count > 0
                    || service.Privileged
                    || service.Devices.Count > 0
                    || service.Gpus.Count > 0
                    || service.CapAdd.Count > 0
                    || service.SecurityOpt.Any(option =>
                        option.Contains("unconfined", StringComparison.OrdinalIgnoreCase))
                    || ComposeProject.IsHostNamespace(service.NetworkMode)
                    || ComposeProject.IsHostNamespace(service.Ipc)
                    || ComposeProject.IsHostNamespace(service.Pid)
                    || ComposeProject.IsHostNamespace(service.UsernsMode)
                    || ComposeProject.IsHostNamespace(service.Uts)
                    || service.ContainerName is not null)
                    throw new DockerConfigurationException($"OCI Compose artifact service '{service.Name}' uses a field not represented by the initial artifact profile.");
            }
        }

        private static string Digest(byte[] value)
            => "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    }

    /// <summary>
    /// Re-verifies an artifact's untrusted bytes after they cross a network boundary.
    /// </summary>
    public static class ComposeOciArtifactVerifier
    {

        /// <summary>
        /// Validates media types, descriptor digests, and the Docker Compose publish layout, then returns
        /// the primary Compose file bytes (the OCI config is now empty JSON). This method has no registry transport or credential
        /// behavior.
        /// </summary>
        /// <param name="artifact">
        /// The artifact to publish, whose digests are verified before anything is uploaded.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static byte[] Verify(ComposeOciArtifact artifact)
        {
            ArgumentNullException.ThrowIfNull(artifact);
            if (artifact.ArtifactType != ComposeOciArtifactBuilder.ArtifactMediaType ||
                artifact.ConfigMediaType is not (ComposeOciArtifactBuilder.ConfigMediaType or ComposeOciArtifactBuilder.LegacyConfigMediaType) ||
                artifact.LayerMediaType != ComposeOciArtifactBuilder.LayerMediaType)
                throw new DockerConfigurationException("OCI Compose artifact has unsupported media types.");
            VerifyDigest("config", artifact.Config, artifact.ConfigDigest);
            VerifyDigest("layer", artifact.Layer, artifact.LayerDigest);
            VerifyDigest("manifest", artifact.Manifest, artifact.ManifestDigest);
            if (!artifact.Config.AsSpan().SequenceEqual("{}"u8))
                throw new DockerConfigurationException("OCI Compose config must be empty JSON.");
            VerifyManifest(artifact);
            ValidateFileName(artifact.FileName);
            foreach (var layer in artifact.AdditionalLayers)
            {
                ValidateFileName(layer.FileName);
                VerifyDigest("layer", layer.Content, layer.Digest);
                if (layer.MediaType is not (ComposeOciArtifactBuilder.LayerMediaType or ComposeOciArtifactBuilder.EnvFileMediaType))
                    throw new DockerConfigurationException("OCI Compose source has an unsupported layer media type.");
            }

            return artifact.Layer.ToArray();
        }

        /// <summary>
        /// Resolves the digest a reference names, refusing a tag that was never pinned.
        /// </summary>
        /// <param name="artifact">
        /// The artifact to publish, whose digests are verified before anything is uploaded.
        /// </param>
        /// <param name="localOverrides">
        /// Local override documents merged over the base document, in the order they were supplied.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeProject Resolve(
            ComposeOciArtifact artifact,
            IReadOnlyList<ComposeDocument>? localOverrides = null,
            ComposeResolveOptions? options = null)
        {
            Verify(artifact);
            var files = ComposeRemoteIncludes.Materialize(artifact, ComposeRemoteIncludes.DefaultCacheDirectory());
            var documents = files.Select(file => ComposeDocument.Parse(File.ReadAllText(file), file)).ToList();
            if (localOverrides is not null)
                documents.AddRange(localOverrides);
            var resolved = ComposeResolver.Resolve(documents, options);
            return ComposeProject.Resolve(resolved, options);
        }

        /// <summary>Refuses filenames that could escape or reinterpret the artifact cache root.</summary>
        /// <param name="name">The untrusted layer filename.</param>
        internal static void ValidateFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(['/', '\\', ':', '\0']) >= 0)
                throw new DockerConfigurationException("OCI Compose layer filenames must be safe basenames.");
        }

        private static void VerifyManifest(ComposeOciArtifact artifact)
        {
            try
            {
                using var document = JsonDocument.Parse(artifact.Manifest);
                var root = document.RootElement;
                if (root.GetProperty("schemaVersion").GetInt32() != 2 ||
                    root.GetProperty("mediaType").GetString() !=
                        ComposeOciArtifactBuilder.ManifestMediaType ||
                    (root.TryGetProperty("artifactType", out var identity) ? identity.GetString() != artifact.ArtifactType : artifact.ConfigMediaType != ComposeOciArtifactBuilder.LegacyConfigMediaType))
                    throw new DockerConfigurationException("OCI Compose artifact manifest has unsupported identity fields.");
                VerifyDescriptor(root.GetProperty("config"), artifact.ConfigMediaType, artifact.ConfigDigest, artifact.Config.Length);
                var layers = root.GetProperty("layers");
                if (layers.GetArrayLength() != 1 + artifact.AdditionalLayers.Count)
                    throw new DockerConfigurationException("OCI Compose artifact layer descriptors do not match its files.");
                VerifyDescriptor(layers[0], artifact.LayerMediaType, artifact.LayerDigest, artifact.Layer.Length);
                VerifyAnnotations(layers[0], artifact.LayerMediaType, artifact.FileName, false);
                for (var index = 0; index < artifact.AdditionalLayers.Count; index++)
                {
                    var file = artifact.AdditionalLayers[index];
                    VerifyDescriptor(layers[index + 1], file.MediaType, file.Digest, file.Content.Length);
                    VerifyAnnotations(layers[index + 1], file.MediaType, file.FileName, file.IsExtends);
                }
            }
            catch (JsonException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is malformed.");
            }
            catch (KeyNotFoundException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is missing a required descriptor.");
            }
            catch (InvalidOperationException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is missing a required descriptor.");
            }
        }

        private static void VerifyDescriptor(JsonElement descriptor, string mediaType, string digest, int size)
        {
            if (descriptor.GetProperty("mediaType").GetString() != mediaType ||
                descriptor.GetProperty("digest").GetString() != digest ||
                descriptor.GetProperty("size").GetInt64() != size)
                throw new DockerConfigurationException("OCI Compose artifact manifest descriptor does not match its payload.");
            if (descriptor.TryGetProperty("data", out var inline))
            {
                try
                {
                    var bytes = Convert.FromBase64String(inline.GetString()!);
                    if (bytes.Length != size)
                        throw new DockerConfigurationException("OCI Compose inline descriptor data has an invalid size.");
                    VerifyDigest("inline descriptor", bytes, digest);
                }
                catch (FormatException)
                {
                    throw new DockerConfigurationException("OCI Compose inline descriptor data is malformed.");
                }
            }
        }

        private static void VerifyAnnotations(JsonElement descriptor, string mediaType, string fileName, bool extends)
        {
            var annotations = descriptor.GetProperty("annotations");
            var key = mediaType == ComposeOciArtifactBuilder.EnvFileMediaType ? "com.docker.compose.envfile" : "com.docker.compose.file";
            if (annotations.GetProperty(key).GetString() != fileName || annotations.TryGetProperty("com.docker.compose.extends", out _) != extends)
                throw new DockerConfigurationException("OCI Compose file annotations do not match the source layer.");
        }

        private static void VerifyDigest(string name, byte[] value, string expected)
        {
            var actual = "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
                throw new DockerConfigurationException($"OCI Compose artifact {name} digest does not match its payload.");
        }
    }
}
