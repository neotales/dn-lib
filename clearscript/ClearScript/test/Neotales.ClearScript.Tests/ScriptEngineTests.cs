using Microsoft.ClearScript;

namespace Neotales.ClearScript.Tests
{


    /// <summary>
    /// The engine itself: that it constructs, that the host primitives reach JavaScript, and
    /// that a failure in a script surfaces as a .NET exception rather than as a quiet success.
    /// </summary>
    /// <remarks>
    /// Every test here needs the native V8 engine, so every test here is skipped with a
    /// recorded reason on a host that does not have it. That is deliberate: a green run on a
    /// runner whose native package is missing is the exact failure mode issue #26 describes.
    /// </remarks>
    public sealed class ScriptEngineTests
    {
        /// <summary>
        /// Reads a value the engine returned as a number, whatever CLR type it arrived as.
        /// V8 hands back a small integer for a whole result, so the boundary type is not
        /// predictable and a test that assumes it is testing the engine, not this layer.
        /// </summary>
        private static double Number(object? value) => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);

        private static readonly string[] hostObjectNames =
            [
                "__neotalesSystem",
            "__neotalesEnvironment",
            "__neotalesFileSystem",
            "__neotalesChildProcess",
            "__neotalesCrypto",
            "__neotalesStdout",
            "__neotalesStderr",
        ];

        [Fact]
        public void The_engine_constructs_and_evaluates()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            Assert.Equal(3d, Number(engine.Evaluate("1 + 2")));
        }

        [Fact]
        public void The_engine_constructs_without_dynamic_module_imports()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create(new NeotalesEngineOptions
            {
                EnableDynamicModuleImports = false,
            });

            Assert.Equal(3d, Number(engine.Evaluate("1 + 2")));
        }

        [Fact]
        public void The_host_objects_are_installed_under_the_names_the_shim_looks_for()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            foreach (var name in hostObjectNames)
            {
                Assert.NotNull(engine.Evaluate($"globalThis.{name} ?? null"));
            }
        }

        [Fact]
        public void The_injected_globals_exist_after_the_shim_has_run()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            Assert.Equal("object", engine.Evaluate("typeof process"));
            Assert.Equal("object", engine.Evaluate("typeof process.env"));
            Assert.Equal("object", engine.Evaluate("typeof console"));
            Assert.Equal("function", engine.Evaluate("typeof TextEncoder"));
            Assert.Equal("function", engine.Evaluate("typeof TextDecoder"));
            Assert.Equal("function", engine.Evaluate("typeof setTimeout"));
            Assert.NotNull(engine.Evaluate("typeof crypto === 'undefined' ? null : crypto.getRandomValues"));
        }

        [Fact]
        public void The_options_are_published_to_javascript_as_the_script_configuration()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create(new NeotalesEngineOptions
            {
                Args = ["first", "second"],
            });

            Assert.Equal("first", engine.Evaluate("globalThis.__neotalesConfig[0]"));
            Assert.Equal("second", engine.Evaluate("globalThis.__neotalesConfig[1]"));
        }

        [Fact]
        public async Task A_script_runs_and_its_side_effects_are_visible_afterwards()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            await engine.RunAsync("globalThis.__neotalesTestValue = 41 + 1;");

            Assert.Equal(42d, Number(engine.Evaluate("globalThis.__neotalesTestValue")));
        }

        [Fact]
        public async Task A_promise_assigned_by_the_bundle_is_awaited_before_the_report_is_read()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            await engine.RunAsync(
                "globalThis.__neotalesPromise = Promise.resolve().then(function () " +
                "{ globalThis.__neotalesResolved = true; });");

            Assert.Equal(true, engine.Evaluate("globalThis.__neotalesResolved === true"));
        }

        [Fact]
        public async Task A_scheduled_timer_callback_has_run_by_the_time_run_returns()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            await engine.RunAsync(
                "globalThis.__neotalesTimerRan = false;" +
                "setTimeout(function () { globalThis.__neotalesTimerRan = true; }, 1);");

            Assert.Equal(true, engine.Evaluate("globalThis.__neotalesTimerRan === true"));
        }

        [Fact]
        public async Task A_throwing_script_surfaces_as_a_dotnet_exception()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            var error = await Assert.ThrowsAsync<ScriptEngineException>(
                () => engine.RunAsync("throw new Error('deliberate failure');"));

            Assert.Contains("deliberate failure", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task A_script_that_calls_process_exit_does_not_surface_as_a_failure()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            await engine.RunAsync("process.exit(3); throw new Error('after the exit');");

            Assert.Equal(3, engine.ExitCode);
        }

        [Fact]
        public void The_report_is_null_until_a_script_publishes_one()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            Assert.Null(engine.ReadReport());
        }

        [Fact]
        public async Task A_published_report_is_read_as_json()
        {
            Native.RequireEngine();
            using var engine = NeotalesScriptEngine.Create();

            await engine.RunAsync("globalThis.__neotalesReport = { answer: 42 };");

            var report = engine.ReadReport();

            Assert.NotNull(report);
            using var document = System.Text.Json.JsonDocument.Parse(report!);
            Assert.Equal(42, document.RootElement.GetProperty("answer").GetInt32());
        }

        [Fact]
        public void Using_a_disposed_engine_throws_rather_than_evaluating()
        {
            Native.RequireEngine();
            var engine = NeotalesScriptEngine.Create();
            engine.Dispose();

            Assert.Throws<ObjectDisposedException>(() => engine.Evaluate("1 + 1"));
        }

        [Fact]
        public void Disposing_twice_is_harmless()
        {
            Native.RequireEngine();
            var engine = NeotalesScriptEngine.Create();

            engine.Dispose();
            engine.Dispose();
        }
    }
}
