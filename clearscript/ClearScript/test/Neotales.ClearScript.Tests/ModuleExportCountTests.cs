namespace Neotales.ClearScript.Tests
{


    /// <summary>
    /// The number of names each <c>node:</c> module shim exposes, checked against a recorded
    /// pair: what this shim provides, and what the reference runtime provides.
    /// </summary>
    /// <remarks>
    /// <para>
    /// These counts are the evidence behind every <c>Supported</c> row in the compatibility
    /// table at <c>clearscript/clearscript/docs/compatibility.md</c>. Without them, "limited
    /// node compatibility" is a claim a consumer cannot check, and the only way to find out
    /// what is missing is to run the bundle that needs it and read the failure three layers
    /// from the cause.
    /// </para>
    /// <para>
    /// The reference column is a constant, not a measurement: it records what a real node
    /// runtime exposed when the numbers were taken, and it cannot be recomputed here because
    /// node is not a dependency of a .NET package. That is exactly why it is written down
    /// rather than assumed. Changing the shim side without changing this file fails the
    /// first assertion; a claim in the table drifting away from the code fails nothing, which
    /// is why the table cites this test by name.
    /// </para>
    /// <para>
    /// The TypeScript module scenarios need the sibling JavaScript modules and a bundler, so
    /// they run in the runtime lab rather than here. What runs here is the shape of the
    /// surface: which module resolves, and how much of it there is.
    /// </para>
    /// </remarks>
    public sealed class ModuleExportCountTests
    {
        /// <summary>
        /// One measured pair: a module name, how many exports this shim provides, and how
        /// many a reference node runtime provided when the numbers were recorded.
        /// </summary>
        /// <param name="Module">The <c>node:</c> specifier a bundle asks for.</param>
        /// <param name="ShimProvides">How many names this shim exposes.</param>
        /// <param name="ReferenceProvides">How many names the reference runtime exposed.</param>
        internal sealed record ModuleCount(string Module, int ShimProvides, int ReferenceProvides);

        /// <summary>
        /// The measured baseline. Change a number here only with a measurement behind it, and
        /// change the compatibility table in the same commit.
        /// </summary>
        internal static readonly ModuleCount[] Baseline =
        [
            new("node:fs", 60, 106),
            new("node:fs/promises", 23, 34),
            new("node:os", 14, 24),
            new("node:path", 16, 18),
        ];

        [Fact]
        public void Every_measured_module_resolves_through_getBuiltinModule()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            foreach (var module in Baseline)
            {
                var resolved = engine.Evaluate(
                    $"process.getBuiltinModule({module.Module.ToScriptLiteral()}) ?? null");

                Assert.NotNull(resolved);
            }
        }

        [Fact]
        public void The_bare_specifier_resolves_to_the_same_module_as_the_prefixed_one()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            foreach (var module in Baseline)
            {
                var bare = module.Module["node:".Length..];
                var same = engine.Evaluate(
                    $"process.getBuiltinModule({module.Module.ToScriptLiteral()}) === " +
                    $"process.getBuiltinModule({bare.ToScriptLiteral()})");

                Assert.Equal(true, same);
            }
        }

        [Fact]
        public void The_shim_provides_the_measured_number_of_exports_for_each_module()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            foreach (var module in Baseline)
            {
                var count = CountExports(engine, module.Module);

                Assert.Equal(module.ShimProvides, count);
            }
        }

        [Fact]
        public void Every_module_is_a_strict_subset_of_the_reference_runtime()
        {
            // This one needs no engine: it compares two recorded numbers, and the point is
            // that a shim which claims to be a subset never reports more than the reference.
            foreach (var module in Baseline)
            {
                Assert.True(
                    module.ShimProvides < module.ReferenceProvides,
                    $"{module.Module} exposes {module.ShimProvides} names, which is not fewer than the " +
                    $"reference runtime's {module.ReferenceProvides}.");
            }
        }

        [Fact]
        public void The_baseline_records_both_numbers_for_every_module_it_names()
        {
            foreach (var module in Baseline)
            {
                Assert.StartsWith("node:", module.Module, StringComparison.Ordinal);
                Assert.True(module.ShimProvides > 0, $"{module.Module} records no shim exports.");
                Assert.True(
                    module.ReferenceProvides > module.ShimProvides,
                    $"{module.Module} records a reference count that is not above the shim count.");
            }
        }

        [Fact]
        public void The_module_names_are_unique()
        {
            var duplicates = Baseline
                .GroupBy(m => m.Module, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToArray();

            Assert.Empty(duplicates);
        }

        private static int CountExports(NeotalesScriptEngine engine, string module) =>
            (int)engine.Evaluate($"Object.keys(process.getBuiltinModule({module.ToScriptLiteral()})).length")!;
    }

    /// <summary>Small helpers shared by the tests.</summary>
    internal static class ScriptLiteralExtensions
    {
        /// <summary>Renders a .NET string as a JavaScript string literal.</summary>
        /// <param name="value">The value to render.</param>
        /// <returns>A double quoted JavaScript literal.</returns>
        internal static string ToScriptLiteral(this string value) =>
            "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}
