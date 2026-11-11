using System.Security.Cryptography;

namespace Neotales.Oci.Distribution.Tests
{

    [Trait(OciDistributionTestTraits.Kind, OciDistributionTestTraits.Unit)]
    public sealed class OciImageIndexTests
    {
        [Fact]
        public static void Create_is_deterministic_and_orders_platform_descriptors()
        {
            var arm = Descriptor("linux", "arm64");
            var amd = Descriptor("linux", "amd64");
            var annotations = new Dictionary<string, string> { ["org.example.source"] = "test" };

            var first = OciImageIndexBuilder.Create([arm, amd], annotations);
            var second = OciImageIndexBuilder.Create([amd, arm], annotations);

            Assert.Equal(first.Manifest, second.Manifest);
            Assert.Equal(
                "sha256:" + Convert.ToHexString(SHA256.HashData(first.Manifest)).ToLowerInvariant(),
                first.Digest);
            Assert.Equal("amd64", first.Manifests[0].Platform.Architecture);
        }

        [Fact]
        public static void Create_rejects_missing_platform_and_invalid_descriptor_digest()
        {
            Assert.Throws<OciDistributionException>(() => OciImageIndexBuilder.Create([]));

            Assert.Throws<OciDistributionException>(() => OciImageIndexBuilder.Create(
            [
                new OciManifestDescriptor(
                    OciImageIndexBuilder.ImageManifestMediaType,
                    "sha256:bad",
                    1,
                    new OciPlatform("linux", "amd64")),
            ]));
        }

        private static OciManifestDescriptor Descriptor(string os, string architecture)
        {
            return new OciManifestDescriptor(
                OciImageIndexBuilder.ImageManifestMediaType,
                "sha256:" + new string(architecture == "amd64" ? 'a' : 'b', 64),
                123,
                new OciPlatform(os, architecture));
        }
    }
}
