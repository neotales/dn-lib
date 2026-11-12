using System.Text.Json;

using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose
{

    /// <summary>Publishes and fetches verified Compose OCI artifacts through the separate OCI Distribution transport.</summary>
    public static class ComposeOciArtifactRegistry
    {
        /// <summary>
        /// Validates an `oci://` reference and policy before fetching the artifact.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="reference">
        /// The explicit OCI reference, tag or digest. It is never inferred from a local path.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static Task<ComposeOciArtifact> PullAsync(
            OciDistributionClient client,
            ComposeOciArtifactReference reference,
            ComposeOciArtifactPolicy policy,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(reference);
            ArgumentNullException.ThrowIfNull(policy);
            if (!string.Equals(client.Registry.Authority, reference.Registry, StringComparison.OrdinalIgnoreCase))
                throw new DockerConfigurationException("OCI Compose reference registry does not match the configured distribution client.");
            policy.Validate(reference);
            return PullAsync(client, reference.Repository, reference.Reference, cancellationToken, progress: null);
        }

        /// <summary>
        /// Uploads config and source layer content by digest, then publishes the artifact manifest.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="repository">
        /// The OCI repository name, without a registry authority or a tag.
        /// </param>
        /// <param name="reference">
        /// The explicit OCI reference, tag or digest. It is never inferred from a local path.
        /// </param>
        /// <param name="artifact">
        /// The artifact to publish, whose digests are verified before anything is uploaded.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <param name="progress">
        /// Receives transfer progress. Null discards it.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static async Task PublishAsync(
            OciDistributionClient client,
            string repository,
            string reference,
            ComposeOciArtifact artifact,
            CancellationToken cancellationToken = default,
            IProgress<OciTransferProgress>? progress = null)
        {
            ArgumentNullException.ThrowIfNull(client);
            ComposeOciArtifactVerifier.Verify(artifact);
            var configDigest = await client.UploadBlobAsync(repository, artifact.Config, artifact.ConfigDigest, progress, cancellationToken).ConfigureAwait(false);
            var layerDigest = await client.UploadBlobAsync(repository, artifact.Layer, artifact.LayerDigest, progress, cancellationToken).ConfigureAwait(false);
            if (configDigest != artifact.ConfigDigest || layerDigest != artifact.LayerDigest)
                throw new DockerConfigurationException("OCI registry returned an unexpected Compose artifact blob digest.");
            foreach (var file in artifact.AdditionalLayers)
                await client.UploadBlobAsync(repository, file.Content, file.Digest, progress, cancellationToken).ConfigureAwait(false);
            await client.PutManifestAsync(
                repository,
                reference,
                artifact.Manifest,
                ComposeOciArtifactBuilder.ManifestMediaType,
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Validates an `oci://` reference and policy before fetching the artifact.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="repository">
        /// The OCI repository name, without a registry authority or a tag.
        /// </param>
        /// <param name="reference">
        /// The explicit OCI reference, tag or digest. It is never inferred from a local path.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <param name="progress">
        /// Receives transfer progress. Null discards it.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static async Task<ComposeOciArtifact> PullAsync(
            OciDistributionClient client,
            string repository,
            string reference,
            CancellationToken cancellationToken,
            IProgress<OciTransferProgress>? progress)
        {
            ArgumentNullException.ThrowIfNull(client);
            var (manifest, mediaType, manifestDigest) = await client.GetManifestAsync(repository, reference, [ComposeOciArtifactBuilder.ManifestMediaType], cancellationToken).ConfigureAwait(false);
            if (mediaType != ComposeOciArtifactBuilder.ManifestMediaType)
                throw new DockerConfigurationException("OCI registry returned an unsupported Compose artifact manifest media type.");
            if (reference.StartsWith("sha256:", StringComparison.Ordinal) && reference != manifestDigest)
                throw new DockerConfigurationException("OCI Compose manifest does not match the requested digest.");
            return await ReadArtifactAsync(client, repository, manifest, manifestDigest, progress, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<ComposeOciArtifact> ReadArtifactAsync(OciDistributionClient client, string repository, byte[] manifest, string manifestDigest, IProgress<OciTransferProgress>? progress, CancellationToken cancellationToken)
        {
            try
            {
                using var document = JsonDocument.Parse(manifest);
                var root = document.RootElement;
                var config = root.GetProperty("config");
                var layers = root.GetProperty("layers");
                var configType = config.GetProperty("mediaType").GetString()!;
                var configSize = config.GetProperty("size").GetInt64();
                if (configType is not (ComposeOciArtifactBuilder.ConfigMediaType or ComposeOciArtifactBuilder.LegacyConfigMediaType) || configSize != 2)
                    throw new DockerConfigurationException("OCI Compose artifact requires an empty JSON config descriptor.");
                var identity = root.TryGetProperty("artifactType", out var type) ? type.GetString() : null;
                if ((identity is not null && identity != ComposeOciArtifactBuilder.ArtifactMediaType)
                    || (identity is null && configType != ComposeOciArtifactBuilder.LegacyConfigMediaType)
                    || layers.GetArrayLength() is < 1 or > 64)
                    throw new DockerConfigurationException("OCI reference is not a supported Docker Compose project artifact.");
                var configDigest = config.GetProperty("digest").GetString()!;
                var files = new List<ComposeOciLayer>();
                long total = configSize;
                foreach (var descriptor in layers.EnumerateArray())
                {
                    var layerType = descriptor.GetProperty("mediaType").GetString()!;
                    if (layerType is not (ComposeOciArtifactBuilder.LayerMediaType or ComposeOciArtifactBuilder.EnvFileMediaType))
                        throw new DockerConfigurationException("OCI Compose artifact contains an unsupported file layer.");
                    var size = descriptor.GetProperty("size").GetInt64();
                    if (size < 0 || size > 16 * 1024 * 1024 || total > (16 * 1024 * 1024) - size)
                        throw new DockerConfigurationException("OCI Compose files exceed the artifact size limit.");
                    total += size;
                    var annotations = descriptor.GetProperty("annotations");
                    var key = layerType == ComposeOciArtifactBuilder.EnvFileMediaType ? "com.docker.compose.envfile" : "com.docker.compose.file";
                    var name = annotations.GetProperty(key).GetString()!;
                    ComposeOciArtifactVerifier.ValidateFileName(name);
                    files.Add(new(layerType, name, [], descriptor.GetProperty("digest").GetString()!, annotations.TryGetProperty("com.docker.compose.extends", out _)));
                }

                if (files[0].MediaType != ComposeOciArtifactBuilder.LayerMediaType || files[0].IsExtends)
                    throw new DockerConfigurationException("OCI Compose artifact must begin with a main Compose file.");
                var configBytes = await client.GetBlobAsync(repository, configDigest, progress, cancellationToken).ConfigureAwait(false);
                for (var index = 0; index < files.Count; index++)
                {
                    files[index] = files[index] with
                    {
                        Content = await client.GetBlobAsync(repository, files[index].Digest, progress, cancellationToken).ConfigureAwait(false),
                    };
                }

                var first = files[0];
                var artifact = new ComposeOciArtifact(ComposeOciArtifactBuilder.ArtifactMediaType, configType, first.MediaType, configBytes, first.Content, configDigest, first.Digest, manifest, manifestDigest)
                {
                    FileName = first.FileName,
                    AdditionalLayers = files.Skip(1).ToArray(),
                };
                ComposeOciArtifactVerifier.Verify(artifact);
                return artifact;
            }
            catch (JsonException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is malformed.");
            }
            catch (KeyNotFoundException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is missing required descriptors.");
            }
            catch (InvalidOperationException)
            {
                throw new DockerConfigurationException("OCI Compose artifact manifest is missing required descriptors.");
            }
        }
    }
}
