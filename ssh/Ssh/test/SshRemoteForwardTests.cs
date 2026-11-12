using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshRemoteForwardTests
    {
        // Critical request codec: the global request is tcpip-forward, not a made-up channel type.
        [Fact]
        public static void Tcpip_forward_request_matches_rfc4254()
        {
            var request = SshForwardRequest.TcpIpForward("127.0.0.1", 0);
            var reader = new SshBinaryReader(request);
            Assert.Equal(80, reader.ReadByte());
            Assert.Equal("tcpip-forward", reader.ReadString());
            Assert.True(reader.ReadBoolean());
            Assert.Equal("127.0.0.1", reader.ReadString());
            Assert.Equal(0u, reader.ReadUInt32());
            Assert.True(reader.Remaining.IsEmpty);

            var cancel = SshForwardRequest.Cancel("127.0.0.1", 4022);
            var cancelReader = new SshBinaryReader(cancel);
            Assert.Equal(80, cancelReader.ReadByte());
            Assert.Equal("cancel-tcpip-forward", cancelReader.ReadString());
            Assert.True(cancelReader.ReadBoolean());
            Assert.Equal("127.0.0.1", cancelReader.ReadString());
            Assert.Equal(4022u, cancelReader.ReadUInt32());
            Assert.True(cancelReader.Remaining.IsEmpty);
        }

        [Fact]
        public static async Task Stock_sshd_forwards_one_remote_port_to_the_local_port()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            const string hostPub = "/etc/ssh/ssh_host_ed25519_key.pub";
            var authorizedKeys = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".ssh",
                "authorized_keys");
            Assert.True(File.Exists(hostPub), "Stock sshd host public key is missing.");
            var pin = (await File.ReadAllTextAsync(hostPub, cancellationToken)).Trim();
            var privateKey = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var publicLine = SshPrivateKey.PublicKeyLine(privateKey, "neotales-ssh6-test");
            var marker = publicLine.Split(' ')[1];
            await File.AppendAllTextAsync(authorizedKeys, publicLine + "\n", cancellationToken);
            try
            {
                using var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                var localEndPoint = (IPEndPoint)listener.LocalEndpoint;
                using var ssh = new TcpClient();
                await ssh.ConnectAsync(IPAddress.Loopback, 22, cancellationToken);
                await using var forward = await SshClient.ForwardRemoteAsync(
                    ssh.GetStream(),
                    pin,
                    Environment.UserName,
                    privateKey,
                    "127.0.0.1",
                    0,
                    localEndPoint,
                    cancellationToken);
                Assert.InRange(forward.BoundPort, 1, 65535);

                var accepted = listener.AcceptTcpClientAsync(cancellationToken);
                using var remote = new TcpClient();
                await remote.ConnectAsync(IPAddress.Loopback, forward.BoundPort, cancellationToken);
                await remote.GetStream().WriteAsync("forwarded"u8.ToArray(), cancellationToken);
                using var local = await accepted;
                var buffer = new byte[9];
                await local.GetStream().ReadExactlyAsync(buffer, cancellationToken);
                Assert.Equal("forwarded", Encoding.UTF8.GetString(buffer));

                await forward.DisposeAsync();
                using var again = new TcpClient();
                await Assert.ThrowsAnyAsync<SocketException>(async () =>
                    await again.ConnectAsync(IPAddress.Loopback, forward.BoundPort, cancellationToken));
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

        [SupportedOSPlatform("linux")]
        [SupportedOSPlatform("macos")]
        private static void RestrictToOwner(string path)
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
