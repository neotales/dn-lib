namespace Neotales.Docker.Bake.Tests
{

    /// <summary>
    /// Two assertions the parser does not yet satisfy, kept in the tree so the day
    /// each is fixed the day it is proven rather than the day somebody remembers.
    /// </summary>
    /// <remarks>
    /// Each one skips with the reason it is skipped and names the finding that
    /// records it. A defect recorded as a deleted test is a defect nobody finds
    /// again, and a defect recorded only as prose is a defect nobody runs.
    /// </remarks>
    [Trait(BakeTestTraits.Kind, BakeTestTraits.Unit)]
    public sealed class BakePlanParserKnownDefectsTests
    {
        [Fact]
        public static void A_duplicate_target_name_raises_a_BakeException()
        {
            // A duplicate key in `target` reaches Dictionary.Add, so what escapes is an
            // ArgumentException rather than the BakeException every other malformed
            // document produces. A caller that catches BakeException to report a bad
            // bake file does not catch this one.
            Assert.Skip("Known defect, recorded in .agents/findings-2026-09-27-docker.md item 1.");

            const string json = """
                {
                  "target": {
                    "app": { "context": "one" },
                    "app": { "context": "two" }
                  }
                }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("app", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public static void A_document_with_a_byte_order_mark_parses()
        {
            // The parser skips a leading U+FEFF before deciding the document is not
            // HCL, and its own comment says a document that begins with one is JSON.
            // JsonDocument.Parse then rejects the same character, so the document is
            // refused anyway, and a file saved with a byte order mark on Windows does
            // not parse.
            Assert.Skip("Known defect, recorded in .agents/findings-2026-09-27-docker.md item 2.");

            var json = "\uFEFF" + """{ "target": { "app": { "context": "one" } } }""";

            var plan = BakePlanParser.Parse(json);
            var app = Assert.Single(plan.Targets);

            Assert.Equal("one", app.Context);
        }
    }
}
