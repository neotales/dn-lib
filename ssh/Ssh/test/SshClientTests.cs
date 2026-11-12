using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshClientTests
    {
        // Critical fail-closed check: an empty pin must throw before the client writes a packet.
        [Fact]
        public static async Task Missing_pin_fails_before_any_userauth_packet()
        {
            await using var stream = new MemoryStream();
            var error = await Assert.ThrowsAsync<ArgumentException>(() => SshClient.AuthenticateAsync(
                stream,
                "  ",
                "user",
                Ed25519PrivateKey.GeneratePrivateKeyPem(),
                TestContext.Current.CancellationToken));

            Assert.Equal("pinnedHostKey", error.ParamName);
            Assert.Equal(0, stream.Length);
        }

        // Critical fail-closed check: a different host key must not become a successful userauth.
        [Fact]
        public static async Task Mismatched_host_key_fails_closed()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            var hostPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var clientPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var clientKey = SshPrivateKey.Parse(clientPem);
            using var wrongHost = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accepted = listener.AcceptTcpClientAsync(cancellationToken);
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
            using var server = await accepted;
            var serverTask = SshServer.AuthenticatePublicKeyAsync(
                server.GetStream(),
                hostPem,
                "ssh-ed25519 " + Convert.ToBase64String(clientKey.PublicKeyBlob),
                cancellationToken);
            var error = await Assert.ThrowsAsync<CryptographicException>(() => SshClient.AuthenticateAsync(
                client.GetStream(),
                "ssh-ed25519 " + Convert.ToBase64String(wrongHost.PublicKeyBlob),
                "user",
                clientPem,
                cancellationToken));
            Assert.Contains("does not match the pin", error.Message, StringComparison.Ordinal);
            client.Close();

            var completed = await Task.WhenAny(serverTask, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            if (completed == serverTask)
            {
                try
                {
                    // A disconnect during key exchange is fail-closed. True would mean userauth ran.
                    Assert.False(await serverTask);
                }
                catch (EndOfStreamException)
                {
                }
                catch (IOException)
                {
                }
            }
        }

        [Fact]
        public static async Task Client_completes_userauth_with_the_reachable_peer()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            if (await TryStockSshdAsync(cancellationToken))
                return;

            await AuthenticateWithLibraryServerAsync(cancellationToken);
        }

        private static async Task<bool> TryStockSshdAsync(CancellationToken cancellationToken)
        {
            const string hostPub = "/etc/ssh/ssh_host_ed25519_key.pub";
            var authorizedKeys = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".ssh",
                "authorized_keys");
            if (!File.Exists(hostPub) || !File.Exists(authorizedKeys))
                return false;

            using var probe = new TcpClient();
            try
            {
                await probe.ConnectAsync(IPAddress.Loopback, 22, cancellationToken);
            }
            catch (SocketException)
            {
                return false;
            }

            var pin = (await File.ReadAllTextAsync(hostPub, cancellationToken)).Trim();
            var privateKey = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var publicLine = SshPrivateKey.PublicKeyLine(privateKey, "neotales-ssh4-test");
            var marker = publicLine.Split(' ')[1];
            await File.AppendAllTextAsync(authorizedKeys, publicLine + "\n", cancellationToken);
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, 22, cancellationToken);
                var authenticated = await SshClient.AuthenticateAsync(
                    client.GetStream(),
                    pin,
                    Environment.UserName,
                    privateKey,
                    cancellationToken);
                Assert.True(authenticated);
                return true;
            }
            finally
            {
                var lines = await File.ReadAllLinesAsync(authorizedKeys, cancellationToken);
                await File.WriteAllLinesAsync(
                    authorizedKeys,
                    lines.Where(line => !line.Contains(marker, StringComparison.Ordinal)),
                    cancellationToken);
                if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                    RestrictToOwner(authorizedKeys);
            }
        }

        private static async Task AuthenticateWithLibraryServerAsync(CancellationToken cancellationToken)
        {
            var hostPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var clientPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var hostKey = SshPrivateKey.Parse(hostPem);
            using var clientKey = SshPrivateKey.Parse(clientPem);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accepted = listener.AcceptTcpClientAsync(cancellationToken);
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
            using var server = await accepted;
            var serverTask = SshServer.AuthenticatePublicKeyAsync(
                server.GetStream(),
                hostPem,
                "ssh-ed25519 " + Convert.ToBase64String(clientKey.PublicKeyBlob),
                cancellationToken);
            var authenticated = await SshClient.AuthenticateAsync(
                client.GetStream(),
                "ssh-ed25519 " + Convert.ToBase64String(hostKey.PublicKeyBlob),
                "user",
                clientPem,
                cancellationToken);
            Assert.True(authenticated);
            Assert.True(await serverTask);
        }

        [SupportedOSPlatform("linux")]
        [SupportedOSPlatform("macos")]
        private static void RestrictToOwner(string path)
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
