namespace Neotales.ClearScript.Tests
{

    /// <summary>
    /// The naming contract for the members of the host objects: script code sees the C# name
    /// with its first character lowercased, and no other spelling of the same member.
    /// </summary>
    /// <remarks>
    /// Without a test that goes through the engine the rule can break silently: the .NET tests
    /// keep passing because they call the C# members directly, and a bundle only discovers the
    /// difference when the call is already running.
    /// </remarks>
    public sealed class HostMemberNameTests
    {
        [Fact]
        public void The_script_name_lowercases_only_the_first_character()
        {
            Assert.Equal("getRandomValues", ScriptMemberNames.Of("GetRandomValues"));
            Assert.Equal("newLine", ScriptMemberNames.Of("NewLine"));
            Assert.Equal("eUid", ScriptMemberNames.Of("EUid"));
            Assert.Equal("eGid", ScriptMemberNames.Of("EGid"));
            Assert.Equal("isFifo", ScriptMemberNames.Of("IsFifo"));
            Assert.Equal("alreadyCamel", ScriptMemberNames.Of("alreadyCamel"));
        }

        [Fact]
        public void Host_members_are_reachable_in_camel_case_and_not_in_pascal_case()
        {
            // No exclusion is recorded here on purpose. Every other engine test skips when the
            // native is missing, but this is the only test that asserts the naming rule, and a
            // skipped check of it proves nothing on any runner.
            using var engine = NeotalesScriptEngine.Create();

            Assert.Equal("function", engine.Evaluate("typeof __neotalesCrypto.getRandomValues"));
            Assert.Equal(
                true,
                engine.Evaluate("typeof __neotalesCrypto.GetRandomValues === 'undefined'"));
            Assert.Equal("string", engine.Evaluate("typeof __neotalesSystem.newLine"));
            Assert.Equal(true, engine.Evaluate("typeof __neotalesSystem.NewLine === 'undefined'"));
            Assert.Equal("number", engine.Evaluate("typeof __neotalesSystem.eUid"));
            Assert.Equal(true, engine.Evaluate("typeof __neotalesSystem.EUid === 'undefined'"));
            Assert.Equal("function", engine.Evaluate("typeof __neotalesEnvironment.get"));
            Assert.Equal(true, engine.Evaluate("typeof __neotalesEnvironment.Get === 'undefined'"));
        }

        [Fact]
        public void A_returned_host_object_exposes_its_members_in_camel_case()
        {
            using var engine = NeotalesScriptEngine.Create();
            var missing = $"/neotales-no-such-file-{Guid.NewGuid():N}".ToScriptLiteral();
            var directory = Directory.CreateTempSubdirectory("neotales-names-");
            try
            {
                var file = Path.Combine(directory.FullName, "entry.txt");
                File.WriteAllText(file, "x");
                var fileLiteral = file.ToScriptLiteral();
                var directoryLiteral = directory.FullName.ToScriptLiteral();
                var fs = "process.getBuiltinModule('node:fs')";
                var entries = $"{fs}.readdirSync({directoryLiteral}, {{ withFileTypes: true }})";

                // FsResult: the result of a failed read carries ok, code and syscall.
                Assert.Equal(false, engine.Evaluate($"__neotalesFileSystem.readText({missing}).ok"));
                Assert.Equal(
                    "ENOENT",
                    engine.Evaluate($"__neotalesFileSystem.readText({missing}).code"));
                Assert.Equal(
                    true,
                    engine.Evaluate(
                        $"typeof __neotalesFileSystem.readText({missing}).Ok === 'undefined'"));

                // FsStat: the object stat returns through the shim.
                Assert.Equal(true, engine.Evaluate($"{fs}.statSync({fileLiteral}).isFile()"));
                Assert.Equal(1d, SizeOf(engine, $"{fs}.statSync({fileLiteral})"));
                Assert.Equal("number", engine.Evaluate($"typeof {fs}.statSync({fileLiteral}).dev"));
                Assert.Equal(
                    true,
                    engine.Evaluate($"typeof {fs}.statSync({fileLiteral}).IsFile === 'undefined'"));

                // FsDirEntry: the objects readdir returns with withFileTypes.
                Assert.Equal("entry.txt", engine.Evaluate($"{entries}[0].name"));
                Assert.Equal(true, engine.Evaluate($"{entries}[0].isFile()"));
                Assert.Equal(true, engine.Evaluate($"typeof {entries}[0].Name === 'undefined'"));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_shim_calls_the_camel_case_names()
        {
            // process.cwd and process.geteuid are shim functions built on system.currentDirectory
            // and system.eUid. The second one is the case the rule is easiest to get wrong: a
            // lowercased first character is E -> e, not EUid -> euid.
            using var engine = NeotalesScriptEngine.Create();

            Assert.Equal("string", engine.Evaluate("typeof process.cwd()"));
            Assert.Equal("number", engine.Evaluate("typeof process.geteuid()"));
        }

        /// <summary>
        /// Reads the size of a stat object, whatever number type the engine returned it as.
        /// </summary>
        private static double SizeOf(NeotalesScriptEngine engine, string expression) =>
            Convert.ToDouble(
                engine.Evaluate($"{expression}.size"),
                System.Globalization.CultureInfo.InvariantCulture);
    }
}
