using System.Formats.Tar;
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
        string ManifestDigest);

    /// <summary>Builds the safe, deterministic artifact payload later consumed by an OCI registry client.</summary>
    public static class ComposeOciArtifactBuilder
    {

        /// <summary>
        /// The artifact type recorded in the manifest.
        /// </summary>
        public const string ArtifactMediaType = "application/vnd.neotales.compose.application.v1";

        /// <summary>
        /// The media type of the config blob.
        /// </summary>
        public const string ConfigMediaType = "application/vnd.neotales.compose.config.v1+json";

        /// <summary>
        /// The media type of the source layer blob.
        /// </summary>
        public const string LayerMediaType = "application/vnd.neotales.compose.source.v1+tar";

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

            var config = Encoding.UTF8.GetBytes(ComposeConfigRenderer.Render(project));
            var layer = CreateLayer(config);
            var configDigest = Digest(config);
            var layerDigest = Digest(layer);
            var manifest = Encoding.UTF8.GetBytes(
                $"{{\"schemaVersion\":2,\"mediaType\":\"{ManifestMediaType}\",\"artifactType\":\"{ArtifactMediaType}\",\"config\":{{\"mediaType\":\"{ConfigMediaType}\",\"digest\":\"{configDigest}\",\"size\":{config.Length}}},\"layers\":[{{\"mediaType\":\"{LayerMediaType}\",\"digest\":\"{layerDigest}\",\"size\":{layer.Length}}}]}}");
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

        private static byte[] CreateLayer(byte[] config)
        {
            using var output = new MemoryStream();
            using (var tar = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true))
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, "compose.json")
                {
                    DataStream = new MemoryStream(config, writable: false),
                    ModificationTime = DateTimeOffset.UnixEpoch,
                    Uid = 0,
                    Gid = 0,
                    Mode = (UnixFileMode)Convert.ToInt32("644", 8),
                };
                tar.WriteEntry(entry);
            }

            return output.ToArray();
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
        /// Validates media types, descriptor digests, and the deterministic layer shape, then returns
        /// the canonical config bytes. This method deliberately has no registry transport or credential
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
                artifact.ConfigMediaType != ComposeOciArtifactBuilder.ConfigMediaType ||
                artifact.LayerMediaType != ComposeOciArtifactBuilder.LayerMediaType)
                throw new DockerConfigurationException("OCI Compose artifact has unsupported media types.");
            VerifyDigest("config", artifact.Config, artifact.ConfigDigest);
            VerifyDigest("layer", artifact.Layer, artifact.LayerDigest);
            VerifyDigest("manifest", artifact.Manifest, artifact.ManifestDigest);
            VerifyManifest(artifact);
            VerifyLayer(artifact);
            return artifact.Config.ToArray();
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
            var config = Encoding.UTF8.GetString(Verify(artifact));
            var documents = new List<ComposeDocument> { ComposeDocument.Parse(config) };
            if (localOverrides is not null)
                documents.AddRange(localOverrides);
            var resolved = ComposeResolver.Resolve(documents, options);
            return ComposeProject.Resolve(resolved, options);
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
                    root.GetProperty("artifactType").GetString() != artifact.ArtifactType)
                    throw new DockerConfigurationException("OCI Compose artifact manifest has unsupported identity fields.");
                VerifyDescriptor(root.GetProperty("config"), artifact.ConfigMediaType, artifact.ConfigDigest, artifact.Config.Length);
                var layers = root.GetProperty("layers");
                if (layers.GetArrayLength() != 1)
                    throw new DockerConfigurationException("OCI Compose artifact manifest must contain exactly one source layer.");
                VerifyDescriptor(layers[0], artifact.LayerMediaType, artifact.LayerDigest, artifact.Layer.Length);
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
        }

        private static void VerifyLayer(ComposeOciArtifact artifact)
        {
            try
            {
                using var input = new MemoryStream(artifact.Layer, writable: false);
                using var tar = new TarReader(input, leaveOpen: false);
                var entry = tar.GetNextEntry(copyData: true);
                if (entry is null || entry.Name != "compose.json" || entry.EntryType != TarEntryType.RegularFile || entry.DataStream is null || tar.GetNextEntry() is not null)
                    throw new DockerConfigurationException("OCI Compose artifact layer must contain exactly one compose.json file.");
                using var content = new MemoryStream();
                entry.DataStream.CopyTo(content);
                if (!content.ToArray().AsSpan().SequenceEqual(artifact.Config))
                    throw new DockerConfigurationException("OCI Compose artifact layer does not match its config payload.");
            }
            catch (InvalidDataException)
            {
                throw new DockerConfigurationException("OCI Compose artifact layer is malformed.");
            }
        }

        private static void VerifyDigest(string name, byte[] value, string expected)
        {
            var actual = "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
                throw new DockerConfigurationException($"OCI Compose artifact {name} digest does not match its payload.");
        }
    }
}
