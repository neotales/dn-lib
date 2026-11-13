using System.Reflection;
using System.Text.Json;

using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;

namespace Neotales.ClearScript
{

    /// <summary>
    /// Hosts Neotales TypeScript and JavaScript bundles on ClearScript's V8 engine.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine installs the host primitives that the Neotales modules look for at runtime:
    /// <c>process</c>, <c>process.env</c>, <c>node:fs</c>, <c>node:fs/promises</c>,
    /// <c>node:os</c>, <c>node:child_process</c>, <c>console</c>, <c>TextEncoder</c>,
    /// <c>TextDecoder</c>, and <c>crypto.getRandomValues</c>. Anything already defined by the engine
    /// is left untouched.
    /// </para>
    /// <para>
    /// Members of the host objects are exposed to script code in camelCase: the .NET name with its
    /// first character lowercased, so <c>GetRandomValues</c> is <c>getRandomValues</c> and
    /// <c>NewLine</c> is <c>newLine</c>. The PascalCase spelling is not a second working name.
    /// A bundle is expected to use the shimmed <c>process</c>, <c>fs</c>, and <c>crypto</c>
    /// surfaces rather than these objects directly.
    /// </para>
    /// <para>
    /// Bundles are executed as classic scripts. A bundle that produces asynchronous work assigns a
    /// promise to <c>globalThis.__neotalesPromise</c>; the host awaits it before reading the report,
    /// which is how top-level-await style bundles are supported without a module loader.
    /// </para>
    /// <para>
    /// The engine owns a <see cref="V8Runtime"/> only when dynamic module imports are enabled, and
    /// disposes it in <see cref="Dispose"/>. Runtime ownership and finalisation behaviour has changed
    /// across ClearScript versions, so a long running host should watch its memory.
    /// </para>
    /// </remarks>
    public sealed class NeotalesScriptEngine : IDisposable
    {
        /// <summary>
        /// The logical name the embedded shim is looked up by. It is part of the contract rather
        /// than a build detail, so a test asserts it and a rename has to be a deliberate change.
        /// </summary>
        private const string ShimResource = "Neotales.ClearScript.Resources.neotales-shim.js";

        private const string PromiseExpression =
            "typeof globalThis.__neotalesPromise === \"undefined\" ? null : globalThis.__neotalesPromise";

        private const string DrainExpression =
            "typeof globalThis.__neotalesDrain === \"function\" ? globalThis.__neotalesDrain() : null";

        private const string ExitedExpression = "globalThis.__neotalesExited === true";

        private readonly NeotalesEngineOptions options;
        private readonly V8Runtime? runtime;
        private bool disposed;

        private NeotalesScriptEngine(NeotalesEngineOptions options, V8Runtime? runtime, V8ScriptEngine engine)
        {
            this.options = options;
            this.runtime = runtime;
            this.Engine = engine;
        }

        /// <summary>Gets the underlying ClearScript engine.</summary>
        public V8ScriptEngine Engine
        {
            get;
        }

        /// <summary>Gets the options used to build the engine.</summary>
        public NeotalesEngineOptions Options => this.options;

        /// <summary>Gets the .NET system information host.</summary>
        public NeotalesSystem System { get; private set; } = new();

        /// <summary>Gets the host standard output stream.</summary>
        public NeotalesStandardStream StandardOutput { get; private set; } = new(Console.Out, "stdout", false);

        /// <summary>Gets the host standard error stream.</summary>
        public NeotalesStandardStream StandardError { get; private set; } = new(Console.Error, "stderr", false);

        /// <summary>Gets the exit code requested by <c>process.exit</c>, or <c>null</c>.</summary>
        public int? ExitCode =>
            this.Evaluate("typeof globalThis.process !== \"undefined\" && typeof process.exitCode === \"number\" ? process.exitCode : null")
                as int?;

        /// <summary>Creates an engine with the Neotales compatibility layer installed.</summary>
        /// <param name="options">Optional engine configuration.</param>
        /// <returns>A new engine, with the host objects and the shim already installed.</returns>
        public static NeotalesScriptEngine Create(NeotalesEngineOptions? options = null)
        {
            var settings = options ?? new NeotalesEngineOptions();
            var constraints = new V8RuntimeConstraints { MaxOldSpaceSize = settings.MaxOldSpaceSize };

            V8Runtime? owned = null;
            V8ScriptEngine engine;
            var flags = V8ScriptEngineFlags.None;
            if (settings.EnableTaskPromiseConversion)
                flags |= V8ScriptEngineFlags.EnableTaskPromiseConversion;

            if (settings.EnableDynamicModuleImports)
            {
                owned = new V8Runtime(
                    constraints,
                    V8RuntimeFlags.EnableDynamicModuleImports,
                    settings.MaxEngineInstances);
                engine = owned.CreateScriptEngine(flags);
            }
            else
            {
                engine = new V8ScriptEngine(constraints, flags, settings.MaxEngineInstances);
            }

            var scriptEngine = new NeotalesScriptEngine(settings, owned, engine);
            try
            {
                scriptEngine.Install();
            }
            catch
            {
                // A failed construction still owns an engine and, with dynamic module
                // imports, a runtime. Both are unmanaged, and leaving them to their
                // finalizers would hold a V8 isolate and its heap for an unbounded time
                // on a path where the caller is already handling an exception. Release
                // them here and let the original failure propagate unchanged.
                scriptEngine.Dispose();
                throw;
            }

            return scriptEngine;
        }

        /// <summary>Runs a bundle from disk and awaits any promise it registers.</summary>
        /// <param name="path">The path to the bundled JavaScript file.</param>
        /// <returns>A <see cref="Task"/> that completes once the bundle and its promise have run.</returns>
        public async Task RunFileAsync(string path)
        {
            var full = Path.GetFullPath(path, this.options.WorkingDirectory);
            var code = await File.ReadAllTextAsync(full).ConfigureAwait(false);
            await this.RunAsync(code, full).ConfigureAwait(false);
        }

        /// <summary>Runs bundle source and awaits any promise it registers.</summary>
        /// <param name="code">The bundle source.</param>
        /// <param name="documentName">An optional document name used in stack traces.</param>
        /// <returns>A <see cref="Task"/> that completes once the script and its promise have run.</returns>
        public async Task RunAsync(string code, string? documentName = null)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            try
            {
                if (documentName is null)
                    this.Engine.Execute(code);
                else
                    this.Engine.Execute(new DocumentInfo(documentName) { Category = DocumentCategory.Script }, code);
            }
            catch (ScriptEngineException) when (this.Exited())
            {
                return;
            }

            if (!this.options.EnableTaskPromiseConversion)
                return;
            await this.AwaitPending().ConfigureAwait(false);
        }

        /// <summary>Evaluates an expression and returns the result as an object.</summary>
        /// <param name="expression">The JavaScript expression to evaluate.</param>
        /// <returns>The value of the expression, or <c>null</c> when it evaluated to null.</returns>
        /// <exception cref="ObjectDisposedException">The engine has been disposed.</exception>
        public object? Evaluate(string expression)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            return this.Engine.Evaluate(expression);
        }

        /// <summary>Reads the JSON report published by the runtime-test emit helper.</summary>
        /// <returns>The JSON text, or <c>null</c> when the script did not publish a report.</returns>
        public string? ReadReport()
        {
            var json = this.Evaluate(
                "JSON.stringify(globalThis.__NEOTALES_RUNTIME_REPORT__ ?? globalThis.__neotalesReport ?? null)")
                as string;
            return string.IsNullOrEmpty(json) || json == "null" ? null : json;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (this.disposed)
                return;
            this.disposed = true;
            this.Engine.Dispose();
            this.runtime?.Dispose();
        }

        /// <summary>Reads the embedded shim by its logical resource name.</summary>
        /// <returns>The shim source.</returns>
        /// <exception cref="InvalidOperationException">The resource is not in the assembly.</exception>
        private static string LoadShim()
        {
            using var stream = typeof(NeotalesScriptEngine).GetTypeInfo()
                .Assembly.GetManifestResourceStream(ShimResource)
                ?? throw new InvalidOperationException($"Missing embedded resource {ShimResource}.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        /// <summary>
        /// Awaits the registered promise and drains the cooperative timer queue, in that order,
        /// up to a fixed number of passes. The bound exists so a bundle that reschedules itself
        /// forever cannot hang the host.
        /// </summary>
        /// <returns>A <see cref="Task"/> that completes when nothing is left pending.</returns>
        private async Task AwaitPending()
        {
            for (var pass = 0; pass < 32; pass++)
            {
                Task? pending = null;
                if (this.Engine.Evaluate(PromiseExpression) is Task registered)
                    pending = registered;
                if (pending is null && this.Engine.Evaluate(DrainExpression) is Task drained)
                    pending = drained;
                if (pending is null)
                    return;
                await pending.ConfigureAwait(false);
            }
        }

        /// <summary>Reads a value indicating whether the script called <c>process.exit</c>.</summary>
        /// <returns><c>true</c> when the script requested an exit; otherwise <c>false</c>.</returns>
        private bool Exited() => this.Engine.Evaluate(ExitedExpression) as bool? is true;

        /// <summary>Adds the host objects to the engine and evaluates the shim.</summary>
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming",
            "IL2026",
            Justification = "Args is the engine options value serialized into the script config, and this call site knows the type.")]
        private void Install()
        {
            // Script code sees every member of these host objects in camelCase, and only in
            // camelCase. The rule and the reason are in ScriptMemberNames; the loader is set
            // before the first host object is added so no member is bound under its .NET name.
            this.Engine.CustomAttributeLoader = ScriptMemberNames.Loader;

            this.System = new NeotalesSystem();
            var environment = new NeotalesEnvironment();
            var fileSystem = new NeotalesFileSystem(this.options.WorkingDirectory);
            var childProcess = new NeotalesChildProcess(this.options.WorkingDirectory);
            var crypto = new NeotalesCrypto();
            this.StandardOutput = new NeotalesStandardStream(
                Console.Out,
                "stdout",
                !Console.IsOutputRedirected);
            this.StandardError = new NeotalesStandardStream(
                Console.Error,
                "stderr",
                !Console.IsErrorRedirected);

            this.Engine.AddHostObject("__neotalesSystem", this.System);
            this.Engine.AddHostObject("__neotalesEnvironment", environment);
            this.Engine.AddHostObject("__neotalesFileSystem", fileSystem);
            this.Engine.AddHostObject("__neotalesChildProcess", childProcess);
            this.Engine.AddHostObject("__neotalesCrypto", crypto);
            this.Engine.AddHostObject("__neotalesStdout", this.StandardOutput);
            this.Engine.AddHostObject("__neotalesStderr", this.StandardError);
            this.Engine.Execute($"globalThis.__neotalesConfig = {JsonSerializer.Serialize(this.options.Args)};");
            this.Engine.Execute(LoadShim());
        }
    }
}
