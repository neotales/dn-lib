using System.Reflection;
using System.Runtime.InteropServices;

namespace Neotales.ClearScript.Tests
{

    /// <summary>
    /// Shared facts about the host the tests run on, and the one place that decides whether
    /// a test that needs a real V8 can run.
    /// </summary>
    /// <remarks>
    /// The native V8 engine ships as a per runtime identifier NuGet package. A runner that
    /// does not have the one for its identifier cannot construct a <c>V8ScriptEngine</c> at
    /// all, and the failure is a <see cref="TypeLoadException"/> rather than a clean "missing
    /// native". A test that needs the engine therefore skips with the reason recorded, so
    /// the job summary says why the lane ran fewer tests than it has, rather than reporting
    /// a green run that proved nothing.
    /// </remarks>
    internal static class Native
    {
        /// <summary>
        /// The text a job summary shows when the engine cannot be constructed. It names the
        /// package that has to be referenced and says plainly that the run is not a pass,
        /// because a lane with fewer tests is otherwise read as a lane that had less to do.
        /// </summary>
        internal const string MissingNativeMessage =
            "The V8 native library for this runtime identifier is not present, so an engine " +
            "cannot be constructed. This is a packaging problem, not a passing test: the " +
            "package must reference Microsoft.ClearScript.V8.Native.<rid> for this platform.";

        private static readonly Lazy<string?> unavailable = new(Probe, isThreadSafe: true);

        /// <summary>
        /// Gets the reason the engine cannot be constructed on this host, or <c>null</c>
        /// when it can. Every test that needs the engine goes through
        /// <see cref="RequireEngine"/> rather than through this.
        /// </summary>
        internal static string? UnavailableReason => unavailable.Value;

        /// <summary>
        /// Skips the calling test when the host has no V8 native library, recording why.
        /// </summary>
        /// <exception cref="Xunit.Sdk.SkipException">The native library is missing.</exception>
        internal static void RequireEngine()
        {
            if (unavailable.Value is not null)
            {
                Assert.Skip(unavailable.Value);
            }
        }

        private static string? Probe()
        {
            try
            {
                using var runtime = new Microsoft.ClearScript.V8.V8Runtime();
                using var engine = runtime.CreateScriptEngine();
                engine.Execute("1 + 1");
                return null;
            }
            catch (Exception error) when (error is TypeLoadException or DllNotFoundException
                or EntryPointNotFoundException or BadImageFormatException)
            {
                return $"{MissingNativeMessage} ({RuntimeInformation.RuntimeIdentifier}: {error.GetType().Name})";
            }
        }
    }

    /// <summary>
    /// Reads the embedded shim, and the assembly that carries it, the way the engine does.
    /// </summary>
    internal static class Shim
    {
        /// <summary>
        /// The logical resource name the engine looks the shim up by. It is a contract with
        /// the engine, not a build detail: a retarget that changed resource naming would
        /// produce an engine with no shim, and a bundle that fails at its first global.
        /// </summary>
        internal const string ResourceName = "Neotales.ClearScript.Resources.neotales-shim.js";

        /// <summary>Gets the assembly the engine and its resources live in.</summary>
        internal static Assembly Library => typeof(NeotalesScriptEngine).GetTypeInfo().Assembly;

        /// <summary>Reads the shim source, or <c>null</c> when the resource is not present.</summary>
        /// <returns>The shim text, or <c>null</c>.</returns>
        internal static string? Read()
        {
            using var stream = Library.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
