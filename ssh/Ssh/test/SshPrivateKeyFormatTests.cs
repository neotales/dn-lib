using System.Security.Cryptography;
using System.Text;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{

    public static class SshPrivateKeyFormatTests
    {
        [Theory]
        [InlineData(256, "ecdsa-sha2-nistp256", "nistp256", 32)]
        [InlineData(384, "ecdsa-sha2-nistp384", "nistp384", 48)]
        [InlineData(521, "ecdsa-sha2-nistp521", "nistp521", 66)]
        public static void EcdsaPkcs8AndSec1_RoundTrip(
            int bits,
            string algorithm,
            string curveName,
            int coordinateLength)
        {
            using var source = ECDsa.Create(GetCurve(bits));
            var data = "ecdsa-format-test"u8.ToArray();
            var hash = GetHash(bits);

            using var pkcs8 = SshPrivateKey.Parse(source.ExportPkcs8PrivateKeyPem());
            using var sec1 = SshPrivateKey.Parse(source.ExportECPrivateKeyPem());
            Assert.Equal(algorithm, pkcs8.Algorithm);
            Assert.Equal(algorithm, sec1.Algorithm);
            Assert.Equal(pkcs8.PublicKeyBlob, sec1.PublicKeyBlob);
            AssertEcdsaPublicBlob(pkcs8.PublicKeyBlob, algorithm, curveName, coordinateLength);
            AssertEcdsaSignature(pkcs8.Sign(data), source, data, hash, coordinateLength);
            AssertEcdsaSignature(sec1.Sign(data), source, data, hash, coordinateLength);
        }

        [Fact]
        public static void Ed25519Pkcs8_RoundTrip()
        {
            var pem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var seed = Ed25519PrivateKey.ImportPrivateKeyPem(pem);
            var publicKey = Ed25519.PublicKeyFromSeed(seed);
            var message = "ed25519-format-test"u8.ToArray();
            using var key = SshPrivateKey.Parse(pem);
            var reader = new SshBinaryReader(key.PublicKeyBlob);
            Assert.Equal("ssh-ed25519", reader.ReadString());
            Assert.Equal(32, reader.ReadStringBytes().Length);
            Assert.True(reader.Remaining.IsEmpty);

            var signatureReader = new SshBinaryReader(key.Sign(message));
            Assert.Equal("ssh-ed25519", signatureReader.ReadString());
            var signature = signatureReader.ReadStringBytes();
            Assert.True(signatureReader.Remaining.IsEmpty);
            Assert.True(Ed25519.Verify(signature, message, publicKey));
        }

        [Fact]
        public static void EncryptedPkcs8_LoadsRsaAndEcdsa()
        {
            var parameters = new PbeParameters(
                PbeEncryptionAlgorithm.Aes256Cbc,
                HashAlgorithmName.SHA256,
                1_000);
            using var rsa = RSA.Create(2048);
            using (var key = SshPrivateKey.Parse(
                rsa.ExportEncryptedPkcs8PrivateKeyPem("secret", parameters),
                "secret"))
            {
                Assert.Equal("rsa-sha2-256", key.Algorithm);
            }

            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using (var key = SshPrivateKey.Parse(
                ecdsa.ExportEncryptedPkcs8PrivateKeyPem("secret", parameters),
                "secret"))
            {
                Assert.Equal("ecdsa-sha2-nistp256", key.Algorithm);
            }
        }

        [Fact]
        public static void OpenSshMultiKeyFile_LoadsEveryEntry()
        {
            using var first = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var second = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            var firstEntry = CreateEcdsaEntry(first, "ecdsa-sha2-nistp256", "nistp256", 32);
            var secondEntry = CreateEcdsaEntry(second, "ecdsa-sha2-nistp384", "nistp384", 48);
            var privateBlob = AddPadding(
                SshBinaryWriter.Concat(
                    SshBinaryWriter.UInt32(0x12345678),
                    SshBinaryWriter.UInt32(0x12345678),
                    firstEntry.privateEntry,
                    secondEntry.privateEntry));
            var body = SshBinaryWriter.Concat(
                Encoding.ASCII.GetBytes("openssh-key-v1\0"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String([]),
                SshBinaryWriter.UInt32(2),
                SshBinaryWriter.String(firstEntry.publicKeyBlob),
                SshBinaryWriter.String(secondEntry.publicKeyBlob),
                SshBinaryWriter.String(privateBlob));
            var pem = $"-----BEGIN OPENSSH PRIVATE KEY-----\n{Convert.ToBase64String(body)}\n" +
                "-----END OPENSSH PRIVATE KEY-----";

            var keys = SshPrivateKey.ParseAll(pem);
            try
            {
                Assert.Equal(2, keys.Count);
                Assert.Equal("ecdsa-sha2-nistp256", keys[0].Algorithm);
                Assert.Equal("ecdsa-sha2-nistp384", keys[1].Algorithm);
                Assert.Throws<NotSupportedException>(() => SshPrivateKey.Parse(pem));
            }
            finally
            {
                foreach (var key in keys)
                    key.Dispose();
            }
        }

        [Fact]
        public static void OpenSshAesCbc_LoadsEncryptedEntry()
        {
            using var source = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var entry = CreateEcdsaEntry(source, "ecdsa-sha2-nistp256", "nistp256", 32);
            var plain = AddPadding(
                SshBinaryWriter.Concat(
                    SshBinaryWriter.UInt32(0x12345678),
                    SshBinaryWriter.UInt32(0x12345678),
                    entry.privateEntry));
            var salt = new byte[16];
            var password = Encoding.UTF8.GetBytes("secret");
            var material = new byte[48];
            OpenSshBcryptPbkdfKeyDeriver deriver = new(16);
            deriver.DeriveKey(
                password,
                salt,
                material,
                TestContext.Current.CancellationToken);
            var encrypted = AesCbc.Encrypt(
                plain,
                material.AsSpan(0, 32),
                material.AsSpan(32, 16),
                PaddingMode.None);
            var body = SshBinaryWriter.Concat(
                Encoding.ASCII.GetBytes("openssh-key-v1\0"),
                SshBinaryWriter.String("aes256-cbc"),
                SshBinaryWriter.String("bcrypt"),
                SshBinaryWriter.String(
                    SshBinaryWriter.Concat(
                        SshBinaryWriter.String(salt),
                        SshBinaryWriter.UInt32(16))),
                SshBinaryWriter.UInt32(1),
                SshBinaryWriter.String(entry.publicKeyBlob),
                SshBinaryWriter.String(encrypted));
            var pem = $"-----BEGIN OPENSSH PRIVATE KEY-----\n{Convert.ToBase64String(body)}\n" +
                "-----END OPENSSH PRIVATE KEY-----";

            using var key = SshPrivateKey.Parse(pem, "secret");
            Assert.Equal("ecdsa-sha2-nistp256", key.Algorithm);
        }

        private static ECCurve GetCurve(int bits)
        {
            return bits switch
            {
                256 => ECCurve.NamedCurves.nistP256,
                384 => ECCurve.NamedCurves.nistP384,
                521 => ECCurve.NamedCurves.nistP521,
                _ => throw new ArgumentOutOfRangeException(nameof(bits)),
            };
        }

        private static HashAlgorithmName GetHash(int bits)
        {
            return bits switch
            {
                256 => HashAlgorithmName.SHA256,
                384 => HashAlgorithmName.SHA384,
                521 => HashAlgorithmName.SHA512,
                _ => throw new ArgumentOutOfRangeException(nameof(bits)),
            };
        }

        private static void AssertEcdsaPublicBlob(
            byte[] blob,
            string algorithm,
            string curveName,
            int coordinateLength)
        {
            var reader = new SshBinaryReader(blob);
            Assert.Equal(algorithm, reader.ReadString());
            Assert.Equal(curveName, reader.ReadString());
            var point = reader.ReadStringBytes();
            Assert.Equal(1 + (coordinateLength * 2), point.Length);
            Assert.Equal(4, point[0]);
            Assert.True(reader.Remaining.IsEmpty);
        }

        private static void AssertEcdsaSignature(
            byte[] signatureBlob,
            ECDsa source,
            byte[] data,
            HashAlgorithmName hash,
            int coordinateLength)
        {
            var reader = new SshBinaryReader(signatureBlob);
            var algorithm = reader.ReadString();
            var signature = reader.ReadStringBytes();
            Assert.True(reader.Remaining.IsEmpty);
            var signatureReader = new SshBinaryReader(signature);
            var r = signatureReader.ReadMpintBytes();
            var s = signatureReader.ReadMpintBytes();
            Assert.True(signatureReader.Remaining.IsEmpty);
            var fixedSignature = SshBinaryWriter.Concat(
                Pad(r, coordinateLength),
                Pad(s, coordinateLength));
            Assert.True(source.VerifyData(
                data,
                fixedSignature,
                hash,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
            Assert.StartsWith("ecdsa-sha2-", algorithm, StringComparison.Ordinal);
        }

#pragma warning disable SA1202
        [Fact]
        public static void PuttyV2AndV3Ed25519_LoadAndSign()
        {
            var message = "putty-ed25519-format-test"u8.ToArray();
            var seed = Convert.FromHexString(
                "6bef22997c8f2aa7f17b9f930eafdc59c41ad5c5dca5b0e7900fdff006101a58");
            var publicKey = Ed25519.PublicKeyFromSeed(seed);

            using var v2 = SshPrivateKey.Parse(PuttyV2Ed25519Clear);
            using var v3 = SshPrivateKey.Parse(PuttyV3Ed25519Encrypted, "test-passphrase");
            foreach (var key in new[] { v2, v3 })
            {
                Assert.Equal("ssh-ed25519", key.Algorithm);
                var signature = ReadSignature(key.Sign(message));
                Assert.True(Ed25519.Verify(signature, message, publicKey));
            }
        }

        [Fact]
        public static void PuttyV2AndV3_LoadSupportedKeyTypes()
        {
            var message = "putty-key-format-test"u8.ToArray();
            using var rsa = RSA.Create(2048);
            var rsaParameters = rsa.ExportParameters(true);
            var rsaBlobs = CreateRsaBlobs(rsaParameters);
            foreach (var version in new[] { 2, 3 })
            {
                foreach (var encrypted in new[] { false, true })
                {
                    var text = CreatePutty(
                        version,
                        "ssh-rsa",
                        rsaBlobs.publicBlob,
                        rsaBlobs.privateBlob,
                        encrypted,
                        encrypted ? "secret" : null);
                    using var key = SshPrivateKey.Parse(
                        text,
                        encrypted ? "secret" : null);
                    Assert.Equal("rsa-sha2-256", key.Algorithm);
                    AssertRsaSignature(key.Sign(message), rsa, message);
                }
            }

            foreach (var bits in new[] { 256, 384, 521 })
            {
                using var ecdsa = ECDsa.Create(GetCurve(bits));
                var ecdsaBlobs = CreateEcdsaBlobs(ecdsa.ExportParameters(true), bits);
                var algorithm = ecdsaBlobs.algorithm;
                foreach (var version in new[] { 2, 3 })
                {
                    foreach (var encrypted in new[] { false, true })
                    {
                        var text = CreatePutty(
                            version,
                            algorithm,
                            ecdsaBlobs.publicBlob,
                            ecdsaBlobs.privateBlob,
                            encrypted,
                            encrypted ? "secret" : null);
                        using var key = SshPrivateKey.Parse(
                            text,
                            encrypted ? "secret" : null);
                        Assert.Equal(algorithm, key.Algorithm);
                        AssertEcdsaSignature(
                            key.Sign(message),
                            ecdsa,
                            message,
                            GetHash(bits),
                            bits == 521 ? 66 : bits / 8);
                    }
                }
            }

            var edSeed = Enumerable.Range(0, 32)
                .Select(static value => (byte)value)
                .ToArray();
            var edBlobs = CreateEd25519Blobs(edSeed);
            foreach (var version in new[] { 2, 3 })
            {
                foreach (var encrypted in new[] { false, true })
                {
                    var text = CreatePutty(
                        version,
                        "ssh-ed25519",
                        edBlobs.publicBlob,
                        edBlobs.privateBlob,
                        encrypted,
                        encrypted ? "secret" : null);
                    using var key = SshPrivateKey.Parse(
                        text,
                        encrypted ? "secret" : null);
                    Assert.Equal("ssh-ed25519", key.Algorithm);
                    var signature = ReadSignature(key.Sign(message));
                    Assert.True(Ed25519.Verify(
                        signature,
                        message,
                        Ed25519.PublicKeyFromSeed(edSeed)));
                }
            }
        }

        [Fact]
        public static void PuttyRejectsWrongPasswordMacAndMalformedRecords()
        {
            var encrypted = PuttyV3Ed25519Encrypted;
            var wrongPassword = Assert.Throws<CryptographicException>(
                () => SshPrivateKey.Parse(encrypted, "wrong-passphrase"));
            Assert.Contains("MAC", wrongPassword.Message, StringComparison.OrdinalIgnoreCase);

            var badMac = encrypted.Replace(
                "6f5e588e",
                "0f5e588e",
                StringComparison.Ordinal);
            var badMacException = Assert.Throws<CryptographicException>(
                () => SshPrivateKey.Parse(badMac, "test-passphrase"));
            Assert.Contains("MAC", badMacException.Message, StringComparison.OrdinalIgnoreCase);

            var truncated = encrypted[..encrypted.IndexOf(
                "Private-Lines:",
                StringComparison.Ordinal)];
            Assert.Throws<FormatException>(() => SshPrivateKey.Parse(truncated));

            var unsupported = encrypted.Replace(
                "PuTTY-User-Key-File-3: ssh-ed25519",
                "PuTTY-User-Key-File-3: ssh-ed448",
                StringComparison.Ordinal);
            Assert.Throws<NotSupportedException>(
                () => SshPrivateKey.Parse(unsupported, "test-passphrase"));
        }

        [Fact]
        public static void PuttyRejectsPublicPrivateMismatch()
        {
            var privateSeed = Enumerable.Repeat((byte)1, 32).ToArray();
            var publicSeed = Enumerable.Repeat((byte)2, 32).ToArray();
            var publicBlob = CreateEd25519Blobs(publicSeed).publicBlob;
            var privateBlob = SshBinaryWriter.String(privateSeed);
            var text = CreatePutty(
                3,
                "ssh-ed25519",
                publicBlob,
                privateBlob,
                false,
                null);
            var exception = Assert.Throws<CryptographicException>(
                () => SshPrivateKey.Parse(text));
            Assert.Contains("match", exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public static void PuttyV3Argon2Variants_Load()
        {
            var seed = Enumerable.Repeat((byte)3, 32).ToArray();
            var blobs = CreateEd25519Blobs(seed);
            foreach (var variant in new[]
            {
                Argon2Variant.Argon2d,
                Argon2Variant.Argon2i,
                Argon2Variant.Argon2id,
            })
            {
                var text = CreatePutty(
                    3,
                    "ssh-ed25519",
                    blobs.publicBlob,
                    blobs.privateBlob,
                    true,
                    "secret",
                    variant);
                using var key = SshPrivateKey.Parse(text, "secret");
                Assert.Equal("ssh-ed25519", key.Algorithm);
            }
        }

        private const string PuttyV2Ed25519Clear = """
            PuTTY-User-Key-File-2: ssh-ed25519
            Encryption: none
            Comment: ed25519-key-20200105
            Public-Lines: 2
            AAAAC3NzaC1lZDI1NTE5AAAAIHJCszOHaI9X/yGLtjn22f0hO6VPMQDVtctkym6F
            JH1W
            Private-Lines: 1
            AAAAIGvvIpl8jyqn8Xufkw6v3FnEGtXF3KWw55AP3/AGEBpY
            Private-MAC: 2a629acfcfbe28488a1ba9b6948c36406bc28422
            """;

        private const string PuttyV3Ed25519Encrypted = """
            PuTTY-User-Key-File-3: ssh-ed25519
            Encryption: aes256-cbc
            Comment: ed25519-key-20200105
            Public-Lines: 2
            AAAAC3NzaC1lZDI1NTE5AAAAIHJCszOHaI9X/yGLtjn22f0hO6VPMQDVtctkym6F
            JH1W
            Key-Derivation: Argon2id
            Argon2-Memory: 8192
            Argon2-Passes: 13
            Argon2-Parallelism: 1
            Argon2-Salt: 37c3911bfefc8c1d11ec579627d2b3d9
            Private-Lines: 1
            amviz4sVUBN64jLO3gt4HGXJosUArghc4Soi7aVVLb2Tir5Baj0OQClorycuaPRd
            Private-MAC: 6f5e588e475e55434106ec2c3569695b03f423228b44993a9e97d52ffe7be5a8
            """;

#pragma warning restore SA1202

        private static byte[] Pad(byte[] value, int length)
        {
            Assert.InRange(value.Length, 1, length);
            var output = new byte[length];
            value.CopyTo(output, length - value.Length);
            return output;
        }

        private static (byte[] publicKeyBlob, byte[] privateEntry) CreateEcdsaEntry(
            ECDsa source,
            string algorithm,
            string curveName,
            int coordinateLength)
        {
            var parameters = source.ExportParameters(true);
            var point = new byte[1 + (coordinateLength * 2)];
            point[0] = 4;
            CopyCoordinate(parameters.Q.X!, point.AsSpan(1, coordinateLength));
            CopyCoordinate(
                parameters.Q.Y!,
                point.AsSpan(1 + coordinateLength, coordinateLength));
            var publicKeyBlob = SshBinaryWriter.Concat(
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(curveName),
                SshBinaryWriter.String(point));
            var privateEntry = SshBinaryWriter.Concat(
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(curveName),
                SshBinaryWriter.String(point),
                SshBinaryWriter.Mpint(parameters.D!),
                SshBinaryWriter.String("test"));
            return (publicKeyBlob, privateEntry);
        }

        private static void CopyCoordinate(
            ReadOnlySpan<byte> source,
            Span<byte> destination)
        {
            var offset = 0;
            while (offset < source.Length - 1 && source[offset] == 0)
                offset++;

            var length = source.Length - offset;
            Assert.InRange(length, 1, destination.Length);
            source.Slice(offset).CopyTo(destination.Slice(destination.Length - length));
        }

        private static byte[] AddPadding(byte[] value)
        {
            var length = 16 - (value.Length % 16);
            var padding = Enumerable.Range(1, length)
                .Select(static item => (byte)item)
                .ToArray();
            return SshBinaryWriter.Concat(value, padding);
        }

        private static (byte[] publicBlob, byte[] privateBlob) CreateRsaBlobs(
            RSAParameters parameters)
        {
            var publicBlob = SshBinaryWriter.Concat(
                SshBinaryWriter.String("ssh-rsa"),
                SshBinaryWriter.Mpint(parameters.Exponent!),
                SshBinaryWriter.Mpint(parameters.Modulus!));
            var privateBlob = SshBinaryWriter.Concat(
                SshBinaryWriter.Mpint(parameters.D!),
                SshBinaryWriter.Mpint(parameters.P!),
                SshBinaryWriter.Mpint(parameters.Q!),
                SshBinaryWriter.Mpint(parameters.InverseQ!));
            return (publicBlob, privateBlob);
        }

        private static (string algorithm, byte[] publicBlob, byte[] privateBlob) CreateEcdsaBlobs(
            ECParameters parameters,
            int bits)
        {
            var algorithm = bits switch
            {
                256 => "ecdsa-sha2-nistp256",
                384 => "ecdsa-sha2-nistp384",
                521 => "ecdsa-sha2-nistp521",
                _ => throw new ArgumentOutOfRangeException(nameof(bits)),
            };
            var curveName = bits switch
            {
                256 => "nistp256",
                384 => "nistp384",
                521 => "nistp521",
                _ => throw new ArgumentOutOfRangeException(nameof(bits)),
            };
            var coordinateLength = bits == 521 ? 66 : bits / 8;
            var point = new byte[1 + (coordinateLength * 2)];
            point[0] = 4;
            CopyCoordinate(parameters.Q.X!, point.AsSpan(1, coordinateLength));
            CopyCoordinate(
                parameters.Q.Y!,
                point.AsSpan(1 + coordinateLength, coordinateLength));
            var publicBlob = SshBinaryWriter.Concat(
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(curveName),
                SshBinaryWriter.String(point));
            return (algorithm, publicBlob, SshBinaryWriter.Mpint(parameters.D!));
        }

        private static (byte[] publicBlob, byte[] privateBlob) CreateEd25519Blobs(byte[] seed)
        {
            var publicBlob = SshBinaryWriter.Concat(
                SshBinaryWriter.String("ssh-ed25519"),
                SshBinaryWriter.String(Ed25519.PublicKeyFromSeed(seed)));
            return (publicBlob, SshBinaryWriter.String(seed));
        }

        private static string CreatePutty(
            int version,
            string algorithm,
            byte[] publicBlob,
            byte[] privateBlob,
            bool encrypted,
            string? passphrase,
            Argon2Variant? argonVariant = null)
        {
            var password = Encoding.UTF8.GetBytes(passphrase ?? string.Empty);
            var plainPrivate = privateBlob;
            var storedPrivate = privateBlob;
            byte[] material;
            if (encrypted)
            {
                var paddedLength = checked((privateBlob.Length + 15) / 16 * 16);
                var padded = new byte[paddedLength];
                privateBlob.CopyTo(padded, 0);
                for (var index = privateBlob.Length; index < padded.Length; index++)
                    padded[index] = 0xA5;
                plainPrivate = padded;
                material = version == 3
                    ? CreatePuttyV3Material(
                        password,
                        argonVariant ?? Argon2Variant.Argon2id)
                    : CreatePuttyV2Material(password);
                storedPrivate = AesCbc.Encrypt(
                    plainPrivate,
                    material.AsSpan(0, 32),
                    material.AsSpan(32, 16),
                    PaddingMode.None);
            }
            else
            {
                material = version == 3
                    ? []
                    : CreatePuttyV2Material(password);
            }

            var macData = SshBinaryWriter.Concat(
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(encrypted ? "aes256-cbc" : "none"),
                SshBinaryWriter.String("test"),
                SshBinaryWriter.String(publicBlob),
                SshBinaryWriter.String(plainPrivate));
            var mac = version == 2
                ? HMACSHA1.HashData(material.AsSpan(48, 20), macData)
                : HMACSHA256.HashData(
                    encrypted ? material.AsSpan(48, 32) : ReadOnlySpan<byte>.Empty,
                    macData);
            return FormatPutty(
                version,
                algorithm,
                encrypted,
                publicBlob,
                storedPrivate,
                mac,
                argonVariant ?? Argon2Variant.Argon2id);
        }

        private static byte[] CreatePuttyV2Material(byte[] password)
        {
            var material = new byte[68];
            var first = SHA1.HashData(
                SshBinaryWriter.Concat(SshBinaryWriter.UInt32(0), password));
            var second = SHA1.HashData(
                SshBinaryWriter.Concat(SshBinaryWriter.UInt32(1), password));
            first.AsSpan(0, 20).CopyTo(material.AsSpan(0, 20));
            second.AsSpan(0, 12).CopyTo(material.AsSpan(20, 12));
            var macKey = SHA1.HashData(
                SshBinaryWriter.Concat(
                    Encoding.ASCII.GetBytes("putty-private-key-file-mac-key"),
                    password));
            macKey.CopyTo(material.AsSpan(48, 20));
            return material;
        }

        private static byte[] CreatePuttyV3Material(
            byte[] password,
            Argon2Variant variant)
        {
            using var parameters = new Argon2Parameters
            {
                Variant = variant,
                Iterations = 1,
                MemorySizeKiB = 32,
                DegreeOfParallelism = 1,
                TagLength = 80,
                MaximumIterations = 10,
                MaximumMemorySizeKiB = 64 * 1024,
                MaximumTagLength = 80,
                MaximumInputBytes = 4096,
            };
            return Argon2.DeriveKey(
                password,
                Convert.FromHexString("00112233445566778899aabbccddeeff"),
                parameters);
        }

        private static string FormatPutty(
            int version,
            string algorithm,
            bool encrypted,
            byte[] publicBlob,
            byte[] privateBlob,
            byte[] mac,
            Argon2Variant argonVariant)
        {
            var publicLines = SplitBase64(publicBlob);
            var privateLines = SplitBase64(privateBlob);
            var lines = new List<string>
            {
                $"PuTTY-User-Key-File-{version}: {algorithm}",
                $"Encryption: {(encrypted ? "aes256-cbc" : "none")}",
                "Comment: test",
                $"Public-Lines: {publicLines.Count}",
            };
            lines.AddRange(publicLines);
            if (version == 3 && encrypted)
            {
                lines.Add($"Key-Derivation: {argonVariant}");
                lines.Add("Argon2-Memory: 32");
                lines.Add("Argon2-Passes: 1");
                lines.Add("Argon2-Parallelism: 1");
                lines.Add("Argon2-Salt: 00112233445566778899aabbccddeeff");
            }

            lines.Add($"Private-Lines: {privateLines.Count}");
            lines.AddRange(privateLines);
            lines.Add($"Private-MAC: {Convert.ToHexString(mac).ToLowerInvariant()}");
            return string.Join("\n", lines) + "\n";
        }

        private static List<string> SplitBase64(byte[] value)
        {
            var encoded = Convert.ToBase64String(value);
            var lines = new List<string>();
            for (var offset = 0; offset < encoded.Length; offset += 64)
            {
                lines.Add(encoded.Substring(
                    offset,
                    Math.Min(64, encoded.Length - offset)));
            }

            return lines;
        }

        private static void AssertRsaSignature(
            byte[] signatureBlob,
            RSA source,
            byte[] data)
        {
            var reader = new SshBinaryReader(signatureBlob);
            Assert.Equal("rsa-sha2-256", reader.ReadString());
            var signature = reader.ReadStringBytes();
            Assert.True(reader.Remaining.IsEmpty);
            Assert.True(source.VerifyData(
                data,
                signature,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1));
        }

        private static byte[] ReadSignature(byte[] signatureBlob)
        {
            var reader = new SshBinaryReader(signatureBlob);
            reader.ReadString();
            var signature = reader.ReadStringBytes();
            Assert.True(reader.Remaining.IsEmpty);
            return signature;
        }
    }
}
