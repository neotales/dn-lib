using Neotales.Docker.Bake;

namespace Neotales.Docker.Bake.Tests
{

    [Trait(BakeTestTraits.Kind, BakeTestTraits.Unit)]
    public sealed class ComposeBuildSupportTests
    {
        [Fact]
        public static void ExplainGap_names_the_missing_buildx_pieces()
        {
            var gap = ComposeBuildSupport.ExplainGap();

            Assert.Equal(
                ["Buildx secrets", "SSH mounts", "cache export"],
                gap);
        }
    }
}
