namespace Neotales.Docker.BuildKit.Tests
{

    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.Unit)]
    public sealed class HpackDecoderTests
    {
        [Fact]
        public void Decode_reads_the_rfc7541_huffman_request()
        {
            byte[] block =
            [
                0x82, 0x86, 0x84, 0x41, 0x8c, 0xf1, 0xe3, 0xc2, 0xe5, 0xf2, 0x3a, 0x6b, 0xa0, 0xab, 0x90, 0xf4,
                0xff,
            ];

            var headers = new HpackDecoder().Decode(block);

            Assert.Equal(
                [
                    (":method", "GET"),
                    (":scheme", "http"),
                    (":path", "/"),
                    (":authority", "www.example.com"),
                ],
                headers);
        }
    }
}
