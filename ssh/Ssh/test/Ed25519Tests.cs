namespace Neotales.Ssh.Tests
{

    public static class Ed25519Tests
    {
        [Fact]
        public static void Verify_Rfc8032Vector1_AcceptsValidSignature()
        {
            var publicKey = Convert.FromHexString("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a");
            var signature = Convert.FromHexString("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e06522490155" +
                "5fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b");

            Assert.True(Ed25519.Verify(signature, [], publicKey));
        }

        [Fact]
        public static void Verify_RejectsModifiedSignatureAndNonCanonicalPublicKey()
        {
            var publicKey = Convert.FromHexString("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a");
            var signature = Convert.FromHexString("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e06522490155" +
                "5fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b");
            signature[0] ^= 1;
            var nonCanonical = Enumerable.Repeat((byte)0xff, 32).ToArray();

            Assert.False(Ed25519.Verify(signature, [], publicKey));
            Assert.False(Ed25519.Verify(signature, [], nonCanonical));
        }
    }
}
