using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.GoTemplate.Html.Tests
{

    /// <summary>
    /// The checked in expectation of the shape of the HTML conformance corpus: how
    /// many cases it holds, what they are called, and how each one is treated.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the only value in this project that is not computed from the
    /// corpus, and it is here for one reason. Every other partition of the corpus
    /// is derived from it by filtering: the rendered set is the cases carrying an
    /// output, the refused set is the cases carrying an error, and the skip and
    /// deviation sets are consulted by name. Delete a case from the corpus and it
    /// leaves both sides of the comparison in
    /// <see cref="HtmlTemplateConformanceTests.EveryCaseInTheCorpusIsAccountedFor"/>
    /// at once, so that test passes while the evidence the case carried is gone.
    /// A check that compares a thing against a value derived from that same thing
    /// is not a check; it is the thing restated, with a green result attached.
    /// </para>
    /// <para>
    /// So the expected shape is a file in its own right, and nothing regenerates
    /// it. Adding, removing, renaming or retyping a corpus case fails the build
    /// until somebody edits this expectation deliberately, and the diff on that
    /// file is what a reviewer reads to see the claim change rather than the
    /// corpus drifting under it.
    /// </para>
    /// </remarks>
    internal static class HtmlTemplateConformanceExpectation
    {

        /// <summary>
        /// The corpus file this expectation describes, named so a failure can say
        /// which of the two corpora it is talking about.
        /// </summary>
        public const string PinnedCorpusFileName = "html-template-v1.json";

        /// <summary>
        /// The file the expectation itself is read from, in
        /// <c>std/template/conformance</c>, so a failure can name the file to edit
        /// rather than describing the shape in prose.
        /// </summary>
        public const string ExpectationFileName = "html-template-v1.expected-cases.json";

        /// <summary>
        /// The treatment of a case the conformance tests render to the output the
        /// corpus records.
        /// </summary>
        public const string Rendered = "rendered";

        /// <summary>
        /// The treatment of a case the conformance tests refuse with the diagnostic
        /// the corpus records.
        /// </summary>
        public const string Refused = "refused";

        /// <summary>
        /// The treatment of a case named in
        /// <see cref="HtmlTemplateConformanceCorpus.Skipped"/> with the reason it
        /// cannot run here.
        /// </summary>
        public const string Skipped = "skipped";

        /// <summary>
        /// The treatment of a case named in
        /// <see cref="HtmlTemplateConformanceCorpus.Deviations"/> with what this
        /// implementation does instead.
        /// </summary>
        public const string Deviation = "deviation";

        /// <summary>
        /// Gets the treatments an expectation file may use. A case treated as
        /// anything else is a typo in the file rather than a statement about the
        /// corpus, and comparing against a set of names is what turns it into a
        /// failure with a message instead of a comparison that quietly never
        /// matches.
        /// </summary>
        public static IReadOnlyList<string> KnownTreatments { get; } = [Rendered, Refused, Skipped, Deviation];

        /// <summary>
        /// Gets the checked in expectation of the corpus shape.
        /// </summary>
        /// <remarks>
        /// The loader throws rather than returning an empty expectation. A missing
        /// or empty expectation is the guard not existing, and a guard that cannot
        /// be read has to stop the run: the alternative is a corpus compared
        /// against nothing, which passes for every corpus including a deleted one.
        /// </remarks>
        public static CorpusExpectationDocument Expectation { get; } = Load();

        private static CorpusExpectationDocument Load()
        {
            using Stream stream = typeof(HtmlTemplateConformanceExpectation).Assembly
                .GetManifestResourceStream($"Neotales.GoTemplate.Html.Tests.conformance.{ExpectationFileName}")
                ?? throw new InvalidOperationException(
                    "the expectation of the corpus shape is not embedded in this assembly, so a case could be deleted from the corpus and nothing would fail");

            CorpusExpectationDocument document = JsonSerializer.Deserialize(stream, HtmlTemplateExpectationContext.Default.CorpusExpectationDocument)
                ?? throw new InvalidOperationException("the expectation of the corpus shape is empty");

            if (!string.Equals(document.Corpus, PinnedCorpusFileName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"the embedded expectation describes {document.Corpus} and this project pins {PinnedCorpusFileName}");
            }

            if (document.Cases is null || document.Cases.Length == 0)
            {
                throw new InvalidOperationException(
                    $"the expectation of the shape of {PinnedCorpusFileName} names no case, so the corpus would be compared against nothing and any corpus would pass");
            }

            if (document.Count != document.Cases.Length)
            {
                throw new InvalidOperationException(
                    $"the expectation of the shape of {PinnedCorpusFileName} pins {document.Count} cases and names {document.Cases.Length}, so it is a half finished edit rather than a statement about the corpus");
            }

            return document;
        }
    }

    /// <summary>
    /// The checked in expectation of the shape of one conformance corpus.
    /// </summary>
    /// <param name="Corpus">The corpus file name this expectation describes.</param>
    /// <param name="Count">How many cases the corpus is expected to hold.</param>
    /// <param name="Cases">The expected cases, in ordinal name order.</param>
    internal sealed record CorpusExpectationDocument(string Corpus, int Count, CorpusExpectationCase[] Cases);

    /// <summary>
    /// The checked in expectation for one corpus case.
    /// </summary>
    /// <param name="Case">
    /// The case name. The field is called <c>case</c> and not <c>name</c> because
    /// the compatibility table gate resolves a citation against the <c>name</c>
    /// fields it finds under a conformance path, and a corpus case is evidence
    /// only while the corpus itself carries it: a name that survives in the
    /// expectation alone must not keep a table row looking evidenced.
    /// </param>
    /// <param name="Expectation">
    /// How this project is expected to treat the case, which is one of
    /// <see cref="HtmlTemplateConformanceExpectation.KnownTreatments"/>.
    /// </param>
    internal sealed record CorpusExpectationCase(string Case, string Expectation);

    /// <summary>
    /// The source generated serialization context for the expectation, so reading
    /// it needs no reflection based serializer.
    /// </summary>
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(CorpusExpectationDocument))]
    [JsonSerializable(typeof(CorpusExpectationCase))]
    internal sealed partial class HtmlTemplateExpectationContext : JsonSerializerContext;
}
