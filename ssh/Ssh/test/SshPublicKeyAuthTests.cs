using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshPublicKeyAuthTests
    {
        // Critical protocol codec: the none probe is the method advertisement, and a
        // comma or a second name would offer an authentication method this server refuses.
        [Fact]
        public static void None_probe_advertises_publickey_only()
        {
            var reply = SshUserAuth.Reply(Request("none"), Authorized(), Session());
            AssertFailureListsPublicKeyOnly(reply);
        }

        // Critical signature codec: the query must not complete authentication, and the
        // signed request verifies only the RFC 4252 session-bound payload.
        [Fact]
        public static void Pinned_key_query_is_accepted_and_its_signature_verifies()
        {
            var pem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var key = SshPrivateKey.Parse(pem);
            var blob = key.PublicKeyBlob;
            var session = Session();
            var query = SshUserAuth.Reply(PublicKeyRequest(blob, signed: false, signature: null), blob, session);
            Assert.False(query.authenticated);
            var accepted = new SshBinaryReader(query.packet);
            Assert.Equal(60, accepted.ReadByte());
            Assert.Equal("ssh-ed25519", accepted.ReadString());
            Assert.Equal(blob, accepted.ReadStringBytes());
            Assert.True(accepted.Remaining.IsEmpty);

            var signature = key.Sign(SignedPayload(session, blob));
            var signed = SshUserAuth.Reply(PublicKeyRequest(blob, signed: true, signature), blob, session);
            Assert.True(signed.authenticated);
            Assert.Equal(new byte[] { 52 }, signed.packet);

            var wrongSession = session.ToArray();
            wrongSession[0] ^= 1;
            var rebound = SshUserAuth.Reply(
                PublicKeyRequest(blob, signed: true, signature),
                blob,
                wrongSession);
            AssertFailureListsPublicKeyOnly(rebound);
        }

        // Critical authorization branch: a well-formed signature for another key is still refused.
        [Fact]
        public static void Different_Ed25519_key_is_rejected()
        {
            using var pinned = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            using var offered = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            var session = Session();
            var query = SshUserAuth.Reply(
                PublicKeyRequest(offered.PublicKeyBlob, signed: false, signature: null),
                pinned.PublicKeyBlob,
                session);
            AssertFailureListsPublicKeyOnly(query);

            var signature = offered.Sign(SignedPayload(session, offered.PublicKeyBlob));
            var signed = SshUserAuth.Reply(
                PublicKeyRequest(offered.PublicKeyBlob, signed: true, signature),
                pinned.PublicKeyBlob,
                session);
            AssertFailureListsPublicKeyOnly(signed);
        }

        // Critical method branch: disallowed methods are refused without joining the advertisement.
        [Theory]
        [InlineData("password")]
        [InlineData("keyboard-interactive")]
        [InlineData("hostbased")]
        [InlineData("gssapi-with-mic")]
        public static void Disallowed_method_is_rejected(string method)
        {
            var payload = SshBinaryWriter.Concat(
                Request(method),
                [0],
                SshBinaryWriter.String("not-advertised"));
            AssertFailureListsPublicKeyOnly(SshUserAuth.Reply(payload, Authorized(), Session()));
        }

        [Fact]
        public static async Task OpenSsh_accepts_the_pinned_Ed25519_key()
        {
            var result = await RunOpenSshAsync(offerPinnedKey: true);
            Assert.True(result.Authenticated);
            Assert.Contains("Authenticated to ", result.Debug, StringComparison.Ordinal);
            Assert.Contains("using \"publickey\"", result.Debug, StringComparison.Ordinal);
            Assert.Contains(
                "Authentications that can continue: publickey",
                result.Debug,
                StringComparison.Ordinal);
            Assert.DoesNotContain("Authentications that can continue: publickey,", result.Debug, StringComparison.Ordinal);
            Assert.Contains("Server accepts key", result.Debug, StringComparison.Ordinal);
            Assert.DoesNotContain("Permission denied", result.Debug, StringComparison.Ordinal);
            AssertNoKeyExchangeFailure(result.Debug);
        }

        [Fact]
        public static async Task OpenSsh_rejects_a_different_Ed25519_key()
        {
            var result = await RunOpenSshAsync(offerPinnedKey: false);
            Assert.False(result.Authenticated);
            Assert.Contains("Permission denied (publickey).", result.Debug, StringComparison.Ordinal);
            Assert.DoesNotContain("Authentication succeeded", result.Debug, StringComparison.Ordinal);
            Assert.DoesNotContain("Server accepts key", result.Debug, StringComparison.Ordinal);
            AssertNoKeyExchangeFailure(result.Debug);
        }

        private static async Task<(bool Authenticated, string Debug)> RunOpenSshAsync(bool offerPinnedKey)
        {
            Assert.SkipWhen(!File.Exists("/usr/bin/ssh"), "OpenSSH integration requires /usr/bin/ssh, which is missing.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            var hostPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var hostKey = SshPrivateKey.Parse(hostPem);
            using var pinned = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            using var other = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            var offered = offerPinnedKey ? pinned : other;
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var knownHosts = Path.GetTempFileName();
            var identity = Path.GetTempFileName();
            try
            {
                await File.WriteAllTextAsync(
                    knownHosts,
                    $"[127.0.0.1]:{port} ssh-ed25519 {Convert.ToBase64String(hostKey.PublicKeyBlob)}\n",
                    cancellationToken);
                await File.WriteAllTextAsync(identity, offered.ToOpenSshPrivateKeyPem("client"), cancellationToken);
                if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                    RestrictToOwner(identity);
                var start = new ProcessStartInfo("/usr/bin/ssh")
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                };
                start.Environment.Remove("SSH_AUTH_SOCK");
                string[] arguments =
                [
                    "-F", "none", "-vvv", "-p", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "-i", identity,
                    "-o", "BatchMode=yes",
                    "-o", "IdentitiesOnly=yes",
                    "-o", "IdentityAgent=none",
                    "-o", "PreferredAuthentications=publickey",
                    "-o", "StrictHostKeyChecking=yes",
                    "-o", "UserKnownHostsFile=" + knownHosts,
                    "-o", "GlobalKnownHostsFile=none",
                    "-o", "ConnectTimeout=10",
                    "auth-test@127.0.0.1", "false",
                ];
                foreach (var argument in arguments)
                    start.ArgumentList.Add(argument);

                using var client = Process.Start(start) ?? throw new InvalidOperationException("Could not start OpenSSH.");
                var debugTask = client.StandardError.ReadToEndAsync(cancellationToken);
                var stdoutTask = client.StandardOutput.ReadToEndAsync(cancellationToken);
                try
                {
                    using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
                    var authorized = "ssh-ed25519 " + Convert.ToBase64String(pinned.PublicKeyBlob);
                    var authenticated = await SshServer.AuthenticatePublicKeyAsync(
                        connection.GetStream(),
                        hostPem,
                        authorized,
                        cancellationToken);
                    if (authenticated)
                        connection.Client.Shutdown(SocketShutdown.Send);

                    await client.WaitForExitAsync(cancellationToken);
                    var debug = await debugTask;
                    _ = await stdoutTask;
                    Assert.NotEqual(0, client.ExitCode);
                    return (authenticated, debug);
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
                File.Delete(identity);
            }
        }

        [SupportedOSPlatform("linux")]
        [SupportedOSPlatform("macos")]
        private static void RestrictToOwner(string path)
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        private static void AssertNoKeyExchangeFailure(string debug)
        {
            Assert.DoesNotContain("no matching", debug, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("incorrect signature", debug, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("kex_exchange_identification", debug, StringComparison.Ordinal);
        }

        private static void AssertFailureListsPublicKeyOnly((bool authenticated, byte[] packet) reply)
        {
            Assert.False(reply.authenticated);
            var reader = new SshBinaryReader(reply.packet);
            Assert.Equal(51, reader.ReadByte());
            Assert.Equal("publickey", reader.ReadString());
            Assert.False(reader.ReadBoolean());
            Assert.True(reader.Remaining.IsEmpty);
        }

        private static byte[] Request(string method)
        {
            return SshBinaryWriter.Concat(
                [50],
                SshBinaryWriter.String("user"),
                SshBinaryWriter.String("ssh-connection"),
                SshBinaryWriter.String(method));
        }

        private static byte[] PublicKeyRequest(byte[] blob, bool signed, byte[]? signature)
        {
            var payload = SshBinaryWriter.Concat(
                Request("publickey"),
                [signed ? (byte)1 : (byte)0],
                SshBinaryWriter.String("ssh-ed25519"),
                SshBinaryWriter.String(blob));
            return signature is null ? payload : SshBinaryWriter.Concat(payload, SshBinaryWriter.String(signature));
        }

        private static byte[] SignedPayload(byte[] session, byte[] blob)
        {
            return SshBinaryWriter.Concat(
                SshBinaryWriter.String(session),
                [50],
                SshBinaryWriter.String("user"),
                SshBinaryWriter.String("ssh-connection"),
                SshBinaryWriter.String("publickey"),
                [1],
                SshBinaryWriter.String("ssh-ed25519"),
                SshBinaryWriter.String(blob));
        }

        private static byte[] Authorized()
        {
            using var key = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            return key.PublicKeyBlob;
        }

        private static byte[] Session()
        {
            var session = new byte[32];
            session[31] = 9;
            return session;
        }
    }
}
