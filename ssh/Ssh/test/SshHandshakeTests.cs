using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshHandshakeTests
    {
        // Critical wire codec: ChaCha's published all-zero key/nonce block starts
        // 76b8e0ada0f13d90405d6ae55386bd28. SSH encrypts length separately at counter 0.
        [Fact]
        public static void Length_encryption_uses_the_second_key_and_counter_zero()
        {
            var key = new byte[64];
            key.AsSpan(0, 32).Fill(0xA5);
            using var cipher = new SshChaCha20Poly1305(key);
            byte[] packet = [0, 0, 0, 8, 4, 5, 0, 0, 0, 0, 0, 0];
            var encrypted = cipher.Encrypt(0, packet);
            Assert.Equal(Convert.FromHexString("76B8E0A5"), encrypted[..4]);
            Assert.Equal(8U, cipher.DecryptLength(0, encrypted[..4]));
            Assert.Equal(packet, cipher.Decrypt(0, encrypted));
        }

        // Critical authenticated codec: sequence number is a network-order 64-bit
        // nonce, and authentication covers both ciphertext sections without AEAD framing.
        [Fact]
        public static void Length_nonce_and_tag_follow_the_OpenSsh_construction()
        {
            var key = Enumerable.Range(0, 64).Select(index => (byte)index).ToArray();
            byte[] packet = [0, 0, 0, 8, 4, 5, 0, 0, 0, 0, 0, 0];
            using var cipher = new SshChaCha20Poly1305(key);
            const uint sequence = 0x01020304;
            var wire = cipher.Encrypt(sequence, packet);
            var nonce = new byte[12];
            BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), sequence);
            var header = packet[..4];
            using (var headerCipher = new ChaCha20StreamCipher(key.AsSpan(32), nonce))
                headerCipher.Transform(header);
            Assert.Equal(header, wire[..4]);
            var oneTimeKey = new byte[32];
            using (var bodyCipher = new ChaCha20StreamCipher(key.AsSpan(0, 32), nonce))
                bodyCipher.Transform(oneTimeKey);
            Assert.Equal(Poly1305.ComputeTag(oneTimeKey, wire.AsSpan(0, wire.Length - 16)), wire[^16..]);
            Assert.Equal(packet, cipher.Decrypt(sequence, wire));
            Assert.Throws<CryptographicException>(() => cipher.Decrypt(sequence + 1, wire));
            wire[0] ^= 1;
            Assert.Throws<CryptographicException>(() => cipher.Decrypt(sequence, wire));
            wire[0] ^= 1;
            wire[5] ^= 1;
            Assert.Throws<CryptographicException>(() => cipher.Decrypt(sequence, wire));
        }

        // Critical transcript codec: build the reference without the SSH writer so
        // omitting message numbers, adding CRLF, or misencoding mpint changes the hash.
        [Theory]
        [InlineData("008001", "00000003008001")]
        [InlineData("000001", "0000000101")]
        public static void Exchange_hash_contains_the_exact_Rfc8731_fields(string secretHex, string mpintHex)
        {
            using var expected = new MemoryStream();
            byte[][] fields = ["SSH-2.0-client"u8.ToArray(), "SSH-2.0-Neotales"u8.ToArray(), [20, 1], [20, 2], [3], [4], [5]];
            foreach (var field in fields)
            {
                var length = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
                expected.Write(length);
                expected.Write(field);
            }

            expected.Write(Convert.FromHexString(mpintHex));
            Assert.Equal(
                SHA256.HashData(expected.ToArray()),
                SshKeyExchange.ComputeHash("SSH-2.0-client", "SSH-2.0-Neotales", [20, 1], [20, 2], [3], [4], [5], Convert.FromHexString(secretHex)));
        }

        // Private state transition with branching: no network is needed to prove
        // each direction resets only after its own NEWKEYS boundary.
        [Theory]
        [InlineData(true, 0U)]
        [InlineData(false, 1U)]
        public static async Task Newkeys_resets_each_strict_sequence_independently(bool strict, uint expected)
        {
            using var stream = new MemoryStream();
            using var transport = new SshPacketTransport(stream);
            await transport.WriteAsync([21], TestContext.Current.CancellationToken);
            stream.Position = 0;
            Assert.Equal(new byte[] { 21 }, await transport.ReadAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1U, transport.SendSequence);
            Assert.Equal(1U, transport.ReceiveSequence);
            transport.ActivateSend(new byte[64], strict);
            Assert.Equal(expected, transport.SendSequence);
            Assert.Equal(1U, transport.ReceiveSequence);
            transport.ActivateReceive(new byte[64], strict);
            Assert.Equal(expected, transport.ReceiveSequence);
        }

        [Fact]
        public static async Task OpenSsh_finishes_kex_and_accepts_the_userauth_service()
        {
            Assert.SkipWhen(!File.Exists("/usr/bin/ssh"), "OpenSSH integration requires /usr/bin/ssh, which is missing.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            var pem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var hostKey = SshPrivateKey.Parse(pem);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var knownHosts = Path.GetTempFileName();
            try
            {
                await File.WriteAllTextAsync(
                    knownHosts,
                    $"[127.0.0.1]:{port} ssh-ed25519 {Convert.ToBase64String(hostKey.PublicKeyBlob)}\n",
                    cancellationToken);
                var start = new ProcessStartInfo("/usr/bin/ssh")
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                };
                string[] arguments = ["-F", "none", "-vvv", "-p", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes", "-o", "UserKnownHostsFile=" + knownHosts,
                    "-o", "GlobalKnownHostsFile=none", "-o", "PreferredAuthentications=none", "-o", "ConnectTimeout=10",
                    "handshake-test@127.0.0.1", "false"];
                foreach (var argument in arguments)
                    start.ArgumentList.Add(argument);
                using var client = Process.Start(start) ?? throw new InvalidOperationException("Could not start OpenSSH.");
                var debugTask = client.StandardError.ReadToEndAsync(cancellationToken);
                var stdoutTask = client.StandardOutput.ReadToEndAsync(cancellationToken);
                try
                {
                    using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
                    await SshServer.HandshakeAsync(connection.GetStream(), pem, cancellationToken);
                    // A graceful send shutdown leaves the encrypted service accept readable
                    // while the client sends its first (unsupported) auth request.
                    connection.Client.Shutdown(SocketShutdown.Send);
                    await client.WaitForExitAsync(cancellationToken);
                    var debug = await debugTask;
                    _ = await stdoutTask;
                    Assert.NotEqual(0, client.ExitCode);
                    Assert.Contains("SSH2_MSG_NEWKEYS received", debug, StringComparison.Ordinal);
                    Assert.Contains("SSH2_MSG_SERVICE_ACCEPT received", debug, StringComparison.Ordinal);
                    Assert.Contains("server-sig-algs=<ssh-ed25519>", debug, StringComparison.Ordinal);
                    Assert.DoesNotContain("no matching", debug, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("incorrect signature", debug, StringComparison.OrdinalIgnoreCase);
                }
                finally
                {
                    if (!client.HasExited)
                    {
                        client.Kill(entireProcessTree: true);
                        await client.WaitForExitAsync(CancellationToken.None);
                    }
                }
            }
            finally
            {
                File.Delete(knownHosts);
            }
        }
    }
}
