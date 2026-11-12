using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshSessionTests
    {
        // Critical wire codec: pty-req must come out as SshTerminalOptions, including modes.
        [Fact]
        public static void Pty_request_decodes_through_terminal_options()
        {
            var modes = new byte[] { 1, 0, 0, 0, 3, 0 };
            var body = SshBinaryWriter.Concat(
                SshBinaryWriter.String("xterm-256color"),
                SshBinaryWriter.UInt32(80),
                SshBinaryWriter.UInt32(24),
                SshBinaryWriter.UInt32(640),
                SshBinaryWriter.UInt32(480),
                SshBinaryWriter.String(modes));
            var terminal = SshSessionProtocol.DecodePty(new SshBinaryReader(body));

            Assert.Equal("xterm-256color", terminal.TerminalType);
            Assert.Equal(80, terminal.Columns);
            Assert.Equal(24, terminal.Rows);
            Assert.Equal(640, terminal.WidthPixels);
            Assert.Equal(480, terminal.HeightPixels);
            Assert.Equal((byte)1, terminal.Modes[0].Opcode);
            Assert.Equal(3u, terminal.Modes[0].Value);
        }

        // Critical authorization branch: these requests stay refused even when a shell is allowed.
        [Theory]
        [InlineData("exec")]
        [InlineData("subsystem")]
        [InlineData("direct-tcpip")]
        [InlineData("forwarded-tcpip")]
        [InlineData("auth-agent-req@openssh.com")]
        public static async Task Exec_subsystem_forwarding_and_agent_are_refused(string type)
        {
            Assert.False(SshSessionProtocol.IsAccepted(type, shellAllowed: true));
            Assert.Equal(100, SshSessionProtocol.RequestReply(4, accepted: false)[0]);
            Assert.False(await DenySessionPolicy.Instance.AuthorizeAsync(
                new SshServerSessionRequest(type, type, null, null, new Dictionary<string, string>(), null),
                TestContext.Current.CancellationToken));
        }

        // Critical state transition: window-change replaces the recorded size and keeps the PTY identity.
        [Fact]
        public static void Window_change_updates_the_recorded_size()
        {
            var modes = new[] { new SshTerminalMode(1, 3) };
            var current = new SshTerminalOptions("vt100", 80, 24, 640, 480, modes);
            var body = SshBinaryWriter.Concat(
                SshBinaryWriter.UInt32(100),
                SshBinaryWriter.UInt32(40),
                SshBinaryWriter.UInt32(800),
                SshBinaryWriter.UInt32(600));
            var updated = SshSessionProtocol.Resize(current, new SshBinaryReader(body));

            Assert.Equal("vt100", updated.TerminalType);
            Assert.Equal(100, updated.Columns);
            Assert.Equal(40, updated.Rows);
            Assert.Equal(800, updated.WidthPixels);
            Assert.Equal(600, updated.HeightPixels);
            Assert.Equal((byte)1, updated.Modes[0].Opcode);
            Assert.Equal(3u, updated.Modes[0].Value);
        }

        [Fact]
        public static async Task OpenSsh_pty_shell_round_trips_callback_bytes()
        {
            Assert.SkipWhen(!File.Exists("/usr/bin/ssh"), "OpenSSH integration requires /usr/bin/ssh, which is missing.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            var hostPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var hostKey = SshPrivateKey.Parse(hostPem);
            using var clientKey = SshPrivateKey.Parse(Ed25519PrivateKey.GeneratePrivateKeyPem());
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
                await File.WriteAllTextAsync(identity, clientKey.ToOpenSshPrivateKeyPem("client"), cancellationToken);
                if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                    RestrictToOwner(identity);

                var start = new ProcessStartInfo("/usr/bin/ssh")
                {
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                start.Environment.Remove("SSH_AUTH_SOCK");
                string[] arguments =
                [
                    "-F", "none", "-tt", "-vvv",
                    "-p", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "-i", identity,
                    "-o", "BatchMode=yes",
                    "-o", "IdentitiesOnly=yes",
                    "-o", "IdentityAgent=none",
                    "-o", "RequestTTY=yes",
                    "-o", "StrictHostKeyChecking=yes",
                    "-o", "UserKnownHostsFile=" + knownHosts,
                    "-o", "GlobalKnownHostsFile=none",
                    "-o", "ConnectTimeout=10",
                    "shell-test@127.0.0.1",
                ];
                foreach (var argument in arguments)
                    start.ArgumentList.Add(argument);

                using var client = Process.Start(start) ?? throw new InvalidOperationException("Could not start OpenSSH.");
                var stdoutTask = client.StandardOutput.ReadToEndAsync(cancellationToken);
                var stderrTask = client.StandardError.ReadToEndAsync(cancellationToken);
                string? received = null;
                try
                {
                    using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
                    var serve = SshServer.ServeShellAsync(
                        connection.GetStream(),
                        hostPem,
                        "ssh-ed25519 " + Convert.ToBase64String(clientKey.PublicKeyBlob),
                        async (session, token) =>
                        {
                            var text = new StringBuilder();
                            while (await session.ReadAsync(token) is byte[] chunk)
                            {
                                text.Append(Encoding.UTF8.GetString(chunk));
                                if (text.ToString().Contains("ping"))
                                    break;
                            }

                            received = text.ToString();
                            await session.WriteAsync("pong\n"u8.ToArray(), token);
                        },
                        cancellationToken);
                    await client.StandardInput.WriteAsync("ping\n".AsMemory(), cancellationToken);
                    client.StandardInput.Close();
                    Assert.True(await serve);
                    await client.WaitForExitAsync(cancellationToken);
                    var stdout = await stdoutTask;
                    var stderr = await stderrTask;
                    Assert.Contains("ping", received);
                    Assert.Contains("pong", stdout);
                    Assert.Contains("pty-req", stderr, StringComparison.Ordinal);
                    Assert.DoesNotContain("no matching", stderr, StringComparison.OrdinalIgnoreCase);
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
    }
}
