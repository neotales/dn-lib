using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Neotales.Oci.Distribution
{

    /// <summary>Platform metadata for an OCI image manifest descriptor.</summary>
    /// <param name="Os">The operating system, in the form the image index uses, for example <c>linux</c>.</param>
    /// <param name="Architecture">The architecture, for example <c>amd64</c> or <c>arm64</c>.</param>
    /// <param name="Variant">
    /// The architecture variant, for example <c>v7</c> for a 32 bit arm, or <see langword="null"/>
    /// when the architecture does not need one.
    /// </param>
    public sealed record OciPlatform(string Os, string Architecture, string? Variant = null);

    /// <summary>A verified manifest descriptor used to compose an OCI image index.</summary>
    /// <param name="MediaType">
    /// The descriptor's media type. The builder accepts only
    /// <see cref="OciImageIndexBuilder.ImageManifestMediaType"/>, because an image index lists
    /// image manifests and nothing else.
    /// </param>
    /// <param name="Digest">
    /// The digest of the referenced manifest, as <c>sha256:</c> and 64 lowercase hex characters.
    /// </param>
    /// <param name="Size">The size of the referenced manifest in bytes.</param>
    /// <param name="Platform">The platform the manifest provides.</param>
    /// <param name="Annotations">
    /// Annotations to carry into the composed index, or <see langword="null"/> for none. They are
    /// written in ordinal key order, so they do not make the index non-deterministic.
    /// </param>
    public sealed record OciManifestDescriptor(
        string MediaType,
        string Digest,
        long Size,
        OciPlatform Platform,
        IReadOnlyDictionary<string, string>? Annotations = null);

    /// <summary>Deterministic OCI image-index bytes ready for explicit registry publication.</summary>
    /// <param name="Manifest">The serialised index document.</param>
    /// <param name="Digest">The digest of <paramref name="Manifest"/>, computed rather than supplied.</param>
    /// <param name="Manifests">
    /// The descriptors in the order they were written, which is the order a consumer matching
    /// on platform should search.
    /// </param>
    public sealed record OciImageIndex(byte[] Manifest, string Digest, IReadOnlyList<OciManifestDescriptor> Manifests);

    /// <summary>
    /// Composes OCI image indexes; it has no BuildKit, Bake, or Engine builder behavior.
    /// </summary>
    /// <remarks>
    /// The builder is deterministic on purpose. The same descriptors in any order produce
    /// byte-identical output, because the document keys and the descriptor list are both put
    /// in ordinal order. That is what makes the index's digest a stable reference, and it is
    /// why <see cref="Create(IEnumerable{OciManifestDescriptor}, IReadOnlyDictionary{string, string})"/>
    /// sorts rather than preserving the caller's order.
    /// </remarks>
    public static class OciImageIndexBuilder
    {
        /// <summary>The media type of an OCI image index, as the specification names it.</summary>
        public const string MediaType = "application/vnd.oci.image.index.v1+json";

        /// <summary>
        /// The media type of an OCI image manifest. An image index lists manifests of this
        /// media type, and the builder rejects a descriptor that names any other.
        /// </summary>
        public const string ImageManifestMediaType = "application/vnd.oci.image.manifest.v1+json";

        private static readonly Regex digestPattern = new("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant);

        /// <summary>Composes an image index from already published manifest descriptors.</summary>
        /// <param name="manifests">
        /// The descriptors to list. Order does not matter: they are sorted by operating system,
        /// then architecture, then variant, all ordinally.
        /// </param>
        /// <param name="annotations">
        /// Index level annotations, or <see langword="null"/> for none. The key is written as
        /// <c>annotations</c> and is omitted from the document when this is <see langword="null"/>.
        /// </param>
        /// <returns>
        /// The serialised index, its digest, and the descriptors in the order they were written.
        /// Nothing is published: the caller decides when and how to send the bytes.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="manifests"/> is <see langword="null"/>.</exception>
        /// <exception cref="OciDistributionException">
        /// <paramref name="manifests"/> is empty, or a descriptor names a media type that is
        /// not <see cref="ImageManifestMediaType"/>, or carries a digest that is not
        /// <c>sha256:</c> and 64 lowercase hex characters, or a negative size, or a platform
        /// with no operating system or no architecture.
        /// </exception>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The serialized index is a closed, internally constructed tree of dictionaries, arrays, strings, and integers; no caller-defined types are serialized.")]
        public static OciImageIndex Create(
            IEnumerable<OciManifestDescriptor> manifests,
            IReadOnlyDictionary<string, string>? annotations = null)
        {
            ArgumentNullException.ThrowIfNull(manifests);

            var ordered = manifests
                .OrderBy(item => item.Platform.Os, StringComparer.Ordinal)
                .ThenBy(item => item.Platform.Architecture, StringComparer.Ordinal)
                .ThenBy(item => item.Platform.Variant, StringComparer.Ordinal)
                .ToArray();

            if (ordered.Length == 0)
            {
                throw new OciDistributionException("OCI image index requires at least one manifest descriptor.");
            }

            foreach (var descriptor in ordered)
            {
                Validate(descriptor);
            }

            // Every object in the document is a SortedDictionary rather than the framework's
            // anonymous type serialiser, because serialisation order is what makes the digest
            // reproducible and the default order is not.
            var document = new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["annotations"] = Sorted(annotations),
                ["manifests"] = ordered.Select(Descriptor).ToArray(),
                ["mediaType"] = MediaType,
                ["schemaVersion"] = 2,
            };

            var bytes = JsonSerializer.SerializeToUtf8Bytes(document);
            return new OciImageIndex(bytes, Digest(bytes), ordered);
        }

        private static object Descriptor(OciManifestDescriptor descriptor)
        {
            return new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["annotations"] = Sorted(descriptor.Annotations),
                ["digest"] = descriptor.Digest,
                ["mediaType"] = descriptor.MediaType,
                ["platform"] = new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["architecture"] = descriptor.Platform.Architecture,
                    ["os"] = descriptor.Platform.Os,
                    ["variant"] = descriptor.Platform.Variant,
                },
                ["size"] = descriptor.Size,
            };
        }

        private static SortedDictionary<string, string>? Sorted(IReadOnlyDictionary<string, string>? values)
        {
            return values is null
                ? null
                : new SortedDictionary<string, string>(
                    values.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                    StringComparer.Ordinal);
        }

        private static void Validate(OciManifestDescriptor descriptor)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            ArgumentNullException.ThrowIfNull(descriptor.Platform);

            if (descriptor.MediaType != ImageManifestMediaType)
            {
                throw new OciDistributionException(
                    "OCI image index accepts only OCI image manifest descriptors.");
            }

            if (!digestPattern.IsMatch(descriptor.Digest) || descriptor.Size < 0)
            {
                throw new OciDistributionException("OCI image index descriptor has an invalid digest or size.");
            }

            if (string.IsNullOrWhiteSpace(descriptor.Platform.Os)
                || string.IsNullOrWhiteSpace(descriptor.Platform.Architecture))
            {
                throw new OciDistributionException("OCI image index descriptor requires OS and architecture.");
            }
        }

        private static string Digest(byte[] value)
        {
            return "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        }
    }
}
