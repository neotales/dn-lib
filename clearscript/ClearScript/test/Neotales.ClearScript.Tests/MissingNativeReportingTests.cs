using System.Runtime.InteropServices;

namespace Neotales.ClearScript.Tests
{

    /// <summary>
    /// The way this project reports a runner that cannot run the engine tests at all.
    /// </summary>
    /// <remarks>
    /// The native V8 engine ships as a per runtime identifier package, so a runner whose
    /// identifier has no package cannot construct an engine. The failure mode that matters
    /// is not a crash: it is a green run in which nothing ran. These tests assert the
    /// mechanism, so a change that turns the exclusion into a pass fails here on a runner
    /// that does have the engine, where the rest of the suite is green.
    /// </remarks>
    public sealed class MissingNativeReportingTests
    {
        /// <summary>
        /// The runtime identifiers this package claims to support. They are the four the CI
        /// matrix runs: linux and windows hosted runners are x64, and macos-latest is arm64,
        /// with osx-x64 included because a macOS x64 developer is a supported consumer.
        /// </summary>
        private static readonly string[] supportedRuntimeIdentifiers =
            ["linux-x64", "osx-arm64", "osx-x64", "win-x64"];

        [Fact]
        public void The_engine_is_available_on_this_runner()
        {
            // Every test which needs V8 records an exclusion when it cannot run. This is the
            // other half: on a runner that is supposed to have the native, an exclusion here
            // means the package does not reference the right native, and the whole engine
            // lane proved nothing.
            Assert.Null(Native.UnavailableReason);
        }

        [Fact]
        public void The_runtime_identifier_is_one_the_package_claims_to_support()
        {
            // An identifier nobody publishes Microsoft.ClearScript.V8.Native for is a
            // runtime that restores, builds, and then throws a TypeLoadException inside a
            // consumer's application rather than in a build.
            var rid = RuntimeInformation.RuntimeIdentifier;

            Assert.NotNull(rid);
            Assert.Contains(rid, supportedRuntimeIdentifiers);
        }

        [Fact]
        public void The_claimed_identifiers_are_the_ones_the_ci_matrix_runs()
        {
            // The matrix is the evidence for the claim, so the two lists have to agree. A
            // fifth identifier added to one and not the other is an unproven claim.
            //
            // The expected labels are read from `eng/ci-runners.json` rather than written
            // out here, and that is the whole difference between this test catching drift
            // and this test going stale. It used to name `ubuntu-latest`, `windows-latest`
            // and `macos-latest` literally, and to find the matrix by keeping the entries
            // whose text began with one of those three words. The runners here are labelled
            // for what they are rather than for what a hosting vendor calls its own, so the
            // Linux label is `linux-amd64` and begins with none of the three — the filter
            // silently matched two entries, `Assert.Equal(3, ...)` failed, and the test
            // that exists to stop the matrix drifting from the claim was itself the thing
            // that had drifted.
            //
            // Reading the expected set from the one file that states what the deployment
            // has keeps the cross-check that made this test worth having: the matrix is
            // *generated* from the manifests and the runner list is *stated* separately, so
            // comparing them is a check between a generated artefact and a fact, not a
            // tautology. `NTL125` asks the same question from the gate side.
            var matrix = RunnerLabelsIn(MatrixFile);
            var declared = RunnerLabelsIn(RunnerListFile);

            Assert.NotEmpty(matrix);
            Assert.Equal(3, matrix.Length);
            Assert.Equal(
                declared.Order(StringComparer.Ordinal),
                matrix.Order(StringComparer.Ordinal));
        }

        [Fact]
        public void The_exclusion_reason_names_the_package_to_add_and_says_it_is_not_a_pass()
        {
            // What a job summary shows when the native is missing. The reason has to name the
            // package that has to be added and say plainly that this is not a pass, because
            // the alternative reading of a lane with fewer tests is that it is.
            //
            // The skip itself is raised by xunit's Assert.Skip, which the runner intercepts
            // before any assertion can see it: a test that tried to catch it here would be
            // reported as skipped, which is the outcome being checked, not a check on it.
            // So the reason is asserted where it is written, and Native.RequireEngine is
            // the only thing that raises it.
            Assert.Contains(
                "Microsoft.ClearScript.V8.Native",
                Native.MissingNativeMessage,
                StringComparison.Ordinal);
            Assert.Contains("not a passing test", Native.MissingNativeMessage, StringComparison.Ordinal);
        }

        /// <summary>
        /// The group manifest, found by walking up from the test output. It is the file that
        /// names the CI matrix and the projects, so it is the file a claim about support
        /// has to agree with.
        /// </summary>
        private static string MatrixFile
        {
            get;
        } = FindRepositoryFile("eng/groups/clearscript.json");

        /// <summary>What this deployment's runners carry, stated once and checked by <c>NTL125</c>.</summary>
        private static string RunnerListFile
        {
            get;
        } = FindRepositoryFile("eng/ci-runners.json");

        /// <summary>The runner labels in a manifest or in the deployment's runner list.</summary>
        /// <remarks>
        /// The two files state the same thing in the two shapes the repository uses: a
        /// manifest carries <c>ci.operatingSystems</c> and the runner list carries a
        /// top-level <c>labels</c>. Both are looked for, and both levels are searched,
        /// because a helper that assumed one shape returned an empty collection for the
        /// other and failed with a message about the matrix — which is the opposite of
        /// where the problem was.
        ///
        /// Matching on the key rather than on the text of the values is the point. A
        /// value-shaped filter breaks when a value changes, and the values are exactly
        /// what changes when the deployment's machines are relabelled.
        /// </remarks>
        private static string[] RunnerLabelsIn(string file)
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            foreach (var container in new[] { document.RootElement, document.RootElement.TryGetProperty("ci", out var ci) ? ci : default })
            {
                if (container.ValueKind != System.Text.Json.JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var key in new[] { "labels", "operatingSystems" })
                {
                    if (container.TryGetProperty(key, out var array)
                        && array.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        return [.. array.EnumerateArray().Select(v => v.GetString() ?? string.Empty)];
                    }
                }
            }

            // A file with neither key states nothing to compare, which is a failure of the
            // file rather than of the matrix, and returning nothing says so in the failure
            // message rather than passing quietly.
            return [];
        }

        private static string FindRepositoryFile(string relative)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException(
                $"'{relative}' was not found above '{AppContext.BaseDirectory}'. The test ran outside the repository.");
        }
    }
}
