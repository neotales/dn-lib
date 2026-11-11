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
            var descriptors = ParseManifest(manifest);
            var config = await client.GetBlobAsync(repository, descriptors.configDigest, progress, cancellationToken).ConfigureAwait(false);
            var layer = await client.GetBlobAsync(repository, descriptors.layerDigest, progress, cancellationToken).ConfigureAwait(false);
            var artifact = new ComposeOciArtifact(descriptors.artifactType, descriptors.configMediaType, descriptors.layerMediaType, config, layer, descriptors.configDigest, descriptors.layerDigest, manifest, manifestDigest);
            ComposeOciArtifactVerifier.Verify(artifact);
            return artifact;
        }

        private static (
            string artifactType,
            string configMediaType,
            string configDigest,
            string layerMediaType,
            string layerDigest) ParseManifest(byte[] manifest)
        {
            try
            {
                using var document = JsonDocument.Parse(manifest);
                var root = document.RootElement;
                var config = root.GetProperty("config");
                var layers = root.GetProperty("layers");
                if (layers.GetArrayLength() != 1)
                    throw new DockerConfigurationException("OCI Compose artifact manifest must contain one source layer.");
                var layer = layers[0];
                return (
                    root.GetProperty("artifactType").GetString() ?? throw new DockerConfigurationException("OCI Compose artifact manifest has no artifact type."),
                    config.GetProperty("mediaType").GetString() ?? throw new DockerConfigurationException("OCI Compose artifact manifest config has no media type."),
                    config.GetProperty("digest").GetString() ?? throw new DockerConfigurationException("OCI Compose artifact manifest config has no digest."),
                    layer.GetProperty("mediaType").GetString() ?? throw new DockerConfigurationException("OCI Compose artifact manifest layer has no media type."),
                    layer.GetProperty("digest").GetString() ?? throw new DockerConfigurationException("OCI Compose artifact manifest layer has no digest."));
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
