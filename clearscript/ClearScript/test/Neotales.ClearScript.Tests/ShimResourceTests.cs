namespace Neotales.ClearScript.Tests
{


    /// <summary>
    /// The embedded JavaScript shim, which is what actually makes a node bundle run. These
    /// tests assert the resource itself rather than the behaviour it produces, because a
    /// missing or truncated shim fails everywhere at once and the stack trace points at
    /// whatever global the bundle happened to touch first.
    /// </summary>
    public sealed class ShimResourceTests
    {
        private static readonly string[] markers =
        [
            "installEncoding",
            "installConsole",
            "installCrypto",
            "installTimers",
            "createFs",
            "createOsModule",
            "createPathModule",
            "buildProcess",
        ];

        [Fact]
        public void The_shim_is_embedded_under_the_name_the_engine_looks_up()
        {
            var names = Shim.Library.GetManifestResourceNames();

            Assert.Contains(Shim.ResourceName, names);
        }

        [Fact]
        public void The_shim_is_not_empty()
        {
            var shim = Shim.Read();

            Assert.NotNull(shim);
            Assert.True(shim!.Length > 1000, $"the shim is {shim.Length} characters, which is too short to be the shim.");
        }

        [Fact]
        public void The_shim_is_utf8_and_readable_as_text()
        {
            var shim = Shim.Read();

            Assert.NotNull(shim);
            Assert.DoesNotContain('\0', shim!);
        }

        [Fact]
        public void The_shim_registers_the_globals_the_layer_claims_to_inject()
        {
            var shim = Shim.Read();

            Assert.NotNull(shim);
            foreach (var marker in markers)
            {
                Assert.Contains(marker, shim!, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void The_shim_defines_the_drain_and_exit_hooks_the_host_calls()
        {
            // __neotalesPromise is deliberately absent from this list: a bundle assigns it,
            // so it is the bundle's name and not the shim's. The host reads it, and the test
            // that a promise a bundle registered is awaited before the report is read is in
            // the engine tests.
            var shim = Shim.Read();

            Assert.NotNull(shim);
            Assert.Contains("__neotalesDrain", shim!, StringComparison.Ordinal);
            Assert.Contains("__neotalesExited", shim!, StringComparison.Ordinal);
        }

        [Fact]
        public void The_shim_is_the_only_javascript_the_package_embeds()
        {
            var javascript = Shim.Library.GetManifestResourceNames()
                .Where(n => n.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.Equal([Shim.ResourceName], javascript);
        }
    }
}
