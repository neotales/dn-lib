using System.Security.Cryptography;
using System.Text;

namespace Neotales.ClearScript.Tests
{


    /// <summary>
    /// The host objects the shim binds: the environment, the standard streams and the
    /// filesystem. These are the surfaces a bundle touches first, and the ones where a
    /// silent difference is most expensive, because a bundle that cannot see an environment
    /// variable does not fail — it takes a different path.
    /// </summary>
    public sealed class HostObjectTests
    {
        private static readonly string[] platforms = ["linux", "darwin", "win32"];

        [Fact]
        public void The_environment_host_reads_and_writes_the_real_process_environment()
        {
            var name = $"NEOTALES_TEST_{Guid.NewGuid():N}";
            var environment = new NeotalesEnvironment();
            try
            {
                environment.Set(name, "expected");

                Assert.Equal("expected", environment.Get(name));
                Assert.True(environment.Has(name));
                Assert.Contains(name, environment.Keys());
            }
            finally
            {
                environment.Delete(name);
            }

            Assert.Null(environment.Get(name));
            Assert.False(environment.Has(name));
        }

        [Fact]
        public void The_environment_keys_are_ordinal_ordered()
        {
            var keys = new NeotalesEnvironment().Keys();

            Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), keys);
        }

        [Fact]
        public async Task Process_env_reflects_the_live_process_environment()
        {
            Native.RequireEngine();
            var name = $"NEOTALES_JS_{Guid.NewGuid():N}";
            var environment = new NeotalesEnvironment();
            environment.Set(name, "from-the-host");
            try
            {
                using var engine = NeotalesScriptEngine.Create();

                Assert.Equal("from-the-host", engine.Evaluate($"process.env[{name.ToScriptLiteral()}]"));
                Assert.Equal(true, engine.Evaluate($"({name.ToScriptLiteral()} in process.env)"));
            }
            finally
            {
                environment.Delete(name);
            }
        }

        [Fact]
        public async Task Console_output_reaches_the_host_stream()
        {
            Native.RequireEngine();
            var original = Console.Out;
            var captured = new StringWriter();
            try
            {
                Console.SetOut(captured);
                using var engine = NeotalesScriptEngine.Create();

                await engine.RunAsync("console.log('through the host');");

                Assert.Contains("through the host", captured.ToString(), StringComparison.Ordinal);
                Assert.True(engine.StandardOutput.WriteCount > 0);
            }
            finally
            {
                Console.SetOut(original);
            }
        }

        [Fact]
        public async Task Console_error_reaches_the_host_error_stream()
        {
            Native.RequireEngine();
            var original = Console.Error;
            var captured = new StringWriter();
            try
            {
                Console.SetError(captured);
                using var engine = NeotalesScriptEngine.Create();

                await engine.RunAsync("console.error('to stderr');");

                Assert.Contains("to stderr", captured.ToString(), StringComparison.Ordinal);
                Assert.True(engine.StandardError.WriteCount > 0);
            }
            finally
            {
                Console.SetError(original);
            }
        }

        [Fact]
        public void The_system_host_reports_the_platform_and_the_process()
        {
            var system = new NeotalesSystem();

            Assert.Contains(system.Platform, platforms);
            Assert.Equal(Environment.ProcessId, system.Pid);
            Assert.Equal(Environment.MachineName, system.HostName);
            Assert.Equal(Environment.UserName, system.UserName);
            Assert.True(system.Uptime >= 0);
            Assert.Equal(OperatingSystem.IsWindows(), system.IsWindows);
            Assert.Equal(OperatingSystem.IsMacOS(), system.IsMacOS);
        }

        [Fact]
        public void The_system_host_reports_minus_one_for_the_unix_identity_on_windows()
        {
            var system = new NeotalesSystem();

            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(-1, system.Uid);
                Assert.Equal(-1, system.EUid);
                Assert.Equal(-1, system.Gid);
                Assert.Equal(-1, system.EGid);
            }
            else
            {
                Assert.True(system.Uid >= 0);
            }
        }

        [Fact]
        public void The_system_host_reports_the_parent_process_on_linux()
        {
            var system = new NeotalesSystem();

            if (OperatingSystem.IsLinux())
            {
                Assert.True(system.Ppid > 0, $"the parent process id is {system.Ppid}.");
            }
            else
            {
                Assert.Equal(-1, system.Ppid);
            }
        }

        [Fact]
        public void The_standard_stream_writes_through_to_the_writer_it_wraps()
        {
            var writer = new StringWriter();
            var stream = new NeotalesStandardStream(writer, "stdout", isTerm: true);

            stream.Write("one");
            stream.WriteLine(" two");

            Assert.Equal(2, stream.WriteCount);
            Assert.Equal("one two" + Environment.NewLine, writer.ToString());
            Assert.Equal("stdout", stream.Name);
            Assert.True(stream.IsTerm);
        }

        [Fact]
        public void The_standard_stream_reports_no_terminal_size_when_it_is_not_a_terminal()
        {
            var stream = new NeotalesStandardStream(new StringWriter(), "stdout", isTerm: false);

            Assert.Equal(0, stream.Columns);
            Assert.Equal(0, stream.Rows);
        }

        [Fact]
        public void The_crypto_host_produces_random_bytes_and_a_uuid()
        {
            var crypto = new NeotalesCrypto();

            var first = Convert.FromBase64String(crypto.GetRandomValues(32));
            var second = Convert.FromBase64String(crypto.GetRandomValues(32));

            Assert.Equal(32, first.Length);
            Assert.NotEqual(first, second);
            Assert.True(Guid.TryParse(crypto.RandomUuid(), out _));
        }

        [Fact]
        public void The_crypto_host_round_trips_an_aes_gcm_message()
        {
            var crypto = new NeotalesCrypto();
            var key = Convert.ToBase64String(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
            var iv = Convert.ToBase64String(new byte[12]);
            var handle = crypto.ImportKey("raw", key, "AES-GCM", null);
            var plaintext = Convert.ToBase64String(Encoding.UTF8.GetBytes("the quick brown fox"));

            var ciphertext = crypto.Encrypt("AES-GCM", iv, null, handle, plaintext);
            var decrypted = crypto.Decrypt("AES-GCM", iv, null, handle, ciphertext);

            Assert.Equal(plaintext, decrypted);
            Assert.NotEqual(plaintext, ciphertext);
        }

        [Fact]
        public void The_crypto_host_digests_with_the_algorithms_web_crypto_offers()
        {
            var crypto = new NeotalesCrypto();
            var data = Convert.ToBase64String(Encoding.UTF8.GetBytes("abc"));

            Assert.Equal(Convert.ToBase64String(SHA256.HashData("abc"u8.ToArray())), crypto.Digest("SHA-256", data));
            Assert.Throws<NotSupportedException>(() => crypto.Digest("MD5", data));
        }

        [Fact]
        public void The_crypto_host_refuses_a_key_format_it_does_not_implement()
        {
            var crypto = new NeotalesCrypto();

            Assert.Throws<NotSupportedException>(
                () => crypto.ImportKey("jwk", Convert.ToBase64String([1, 2, 3]), "AES-GCM", null));
        }

        [Fact]
        public void The_child_process_host_runs_a_command_and_captures_its_output()
        {
            var child = new NeotalesChildProcess(Environment.CurrentDirectory);
            var shell = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
            string[] arguments = OperatingSystem.IsWindows() ? ["/c", "echo neotales"] : ["-c", "echo neotales"];

            var result = child.RunSync(shell, arguments, null, inheritEnvironment: true, timeoutMs: 30_000);

            Assert.Null(result.Error);
            Assert.Equal(0, result.Status);
            Assert.Contains("neotales", result.Stdout!, StringComparison.Ordinal);
        }

        [Fact]
        public void The_child_process_host_reports_a_launch_failure_as_data()
        {
            var child = new NeotalesChildProcess(Environment.CurrentDirectory);

            var result = child.RunSync("neotales-no-such-executable", [], null, inheritEnvironment: true, timeoutMs: 5_000);

            Assert.Null(result.Status);
            Assert.NotNull(result.Error);
        }

        [Fact]
        public void The_filesystem_host_reads_and_writes_through_the_working_directory()
        {
            var directory = Directory.CreateTempSubdirectory("neotales-fs-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);
                var path = "relative.txt";

                Assert.True(fileSystem.WriteText(path, "content", append: false).Ok);
                Assert.True(fileSystem.Exists(path));
                Assert.Equal("content", fileSystem.ReadText(path).Text);
                Assert.Equal(Path.Combine(directory.FullName, path), fileSystem.Resolve(path));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_filesystem_host_reports_a_failure_as_data_with_a_node_error_code()
        {
            var directory = Directory.CreateTempSubdirectory("neotales-fs-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);

                var result = fileSystem.ReadText("absent.txt");

                Assert.False(result.Ok);
                Assert.Equal("ENOENT", result.Code);
                Assert.Equal("readFile", result.Syscall);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_filesystem_host_reports_a_closed_handle_as_ebadf()
        {
            var directory = Directory.CreateTempSubdirectory("neotales-fs-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);
                fileSystem.WriteText("open.txt", "content", append: false);
                var opened = fileSystem.Open("open.txt", 0);
                Assert.True(opened.Ok);
                Assert.True(fileSystem.Close(opened.Handle).Ok);

                var read = fileSystem.Read(opened.Handle, 4, -1);

                Assert.False(read.Ok);
                Assert.Equal("EBADF", read.Code);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_filesystem_host_reports_real_unix_identity_fields_on_unix()
        {
            var directory = Directory.CreateTempSubdirectory("neotales-stat-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);
                var path = Path.Combine(directory.FullName, "stat.txt");
                File.WriteAllText(path, "content");

                var stat = fileSystem.Stat(path, followLinks: true);

                Assert.True(stat.Ok);
                Assert.NotNull(stat.Stat);
                if (NativeFileStatusReader.IsSupported)
                {
                    Assert.NotEqual(0, stat.Stat!.Ino);
                    Assert.NotEqual(-1, stat.Stat.Dev);
                    Assert.True(stat.Stat.Uid >= 0);
                    Assert.Equal(7, stat.Stat.Size);
                }
                else
                {
                    Assert.Equal(-1, stat.Stat!.Ino);
                    Assert.Equal(-1, stat.Stat.Uid);
                    Assert.Equal(0, stat.Stat.Mode);
                }
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_filesystem_host_distinguishes_two_hard_links_by_inode_on_unix()
        {
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("Hard link identity needs a real inode, which this platform does not report.");
            }

            var directory = Directory.CreateTempSubdirectory("neotales-link-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);
                var first = Path.Combine(directory.FullName, "first");
                var second = Path.Combine(directory.FullName, "second");
                File.WriteAllText(first, "shared");
                Assert.True(fileSystem.CreateHardLink(first, second).Ok);

                var a = fileSystem.Stat(first, followLinks: true).Stat;
                var b = fileSystem.Stat(second, followLinks: true).Stat;

                Assert.NotNull(a);
                Assert.NotNull(b);
                Assert.NotEqual(0, a!.Ino);
                Assert.Equal(a.Ino, b!.Ino);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }
    }
}
