using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.GoTemplate.Html.Tests
{

    /// <summary>
    /// The checked in conformance corpus for the HTML context model, and the partition of it that this project's tests actually run.
    /// </summary>
    /// <remarks>
    /// The corpus is a copied file rather than a path into another tree, because a
    /// fixture that lives somewhere this repository cannot reference is a fixture
    /// that stops being checked the first time nobody is looking. The cases with an
    /// <c>output</c> were derived from Go's own <c>html/template</c> behaviour and
    /// the cases with an <c>error</c> record the refusal the reference made rather
    /// than an output.
    /// <para>
    /// Every partition this class hands out is computed from the file it reads, so
    /// none of them can notice a case the file no longer holds. That is what
    /// <see cref="HtmlTemplateConformanceExpectation"/> is for: it is the shape
    /// this file is required to keep, held in a file nothing regenerates.
    /// </para>
    /// </remarks>
    internal static class HtmlTemplateConformanceCorpus
    {

        /// <summary>
        /// The corpus format version this loader reads.
        /// </summary>
        public const int SupportedVersion = 1;

        /// <summary>
        /// Gets every case in the corpus, in file order.
        /// </summary>
        public static IReadOnlyList<CorpusCase> Cases { get; } = Load().Cases;

        /// <summary>
        /// Gets the cases that carry an expected output and that the conformance tests render.
        /// </summary>
        public static IReadOnlyList<CorpusCase> RenderedCases
        {
            get;
        }

        /// <summary>
        /// Gets the cases that carry an expected refusal and that the conformance tests refuse.
        /// </summary>
        public static IReadOnlyList<CorpusCase> RefusedCases
        {
            get;
        }

        /// <summary>
        /// Gets the cases that are not run, each with the reason it is not run.
        /// </summary>
        /// <remarks>
        /// A named skip is evidence and a case that is silently absent is not, so a
        /// case that this project cannot run belongs here with a reason rather than
        /// simply not appearing. It is empty today: every case in the corpus is
        /// either rendered or refused, because none of them needs a function this
        /// project has to register.
        /// </remarks>
        public static IReadOnlyDictionary<string, string> Skipped
        {
            get;
        } =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets the cases whose recorded expectation this implementation does not meet, each with what it does instead.
        /// </summary>
        /// <remarks>
        /// The corpus file is not edited to agree with the implementation. A case in
        /// here keeps the reference's expectation verbatim, and a separate test pins
        /// what this implementation actually does, so the gap cannot be closed by
        /// quietly editing one side of it. It is empty: every refusal the corpus
        /// records, this package makes.
        /// </remarks>
        public static IReadOnlyDictionary<string, string> Deviations
        {
            get;
        } =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Initializes the static members.
        /// </summary>
        /// <remarks>
        /// The two partitions are computed here rather than in a field initializer
        /// because they are derived from <see cref="Skipped"/> and
        /// <see cref="Deviations"/>, and field initializers run in declaration
        /// order. A derived set declared above the sets it is derived from reads as
        /// null and fails every test that uses it.
        /// </remarks>
        static HtmlTemplateConformanceCorpus()
        {
            RenderedCases = [.. Select(static c => c.Output is not null)];
            RefusedCases = [.. Select(static c => c.Error is not null && c.Output is null)];
        }

        private static CorpusDocument Load()
        {
            using Stream stream = typeof(HtmlTemplateConformanceCorpus).Assembly
                .GetManifestResourceStream("Neotales.GoTemplate.Html.Tests.conformance.html-template.v1.json")
                ?? throw new InvalidOperationException(
                    "the conformance corpus is not embedded in this assembly, so no case can run");

            CorpusDocument document = JsonSerializer.Deserialize(stream, HtmlTemplateCorpusContext.Default.CorpusDocument)
                ?? throw new InvalidOperationException("the conformance corpus is empty");

            if (document.Version != SupportedVersion)
            {
                throw new InvalidOperationException(
                    $"the conformance corpus is version {document.Version} and this loader reads version {SupportedVersion}");
            }

            // A document with no cases array is a broken file, and the loader says
            // so rather than handing back a null that every assertion in the
            // project would then read as an empty corpus. An array that is present
            // and empty is deliberately not thrown here: it is reported by
            // TheCorpusIsTheShapeTheExpectationPins with a message naming the
            // count the corpus was expected to hold, which says what happened far
            // better than a type initializer failure on the first test to touch
            // the corpus does.
            if (document.Cases is null)
            {
                throw new InvalidOperationException(
                    $"the conformance corpus {HtmlTemplateConformanceExpectation.PinnedCorpusFileName} has no cases array, so every case assertion in this project would pass without running a case");
            }

            return document;
        }

        private static IEnumerable<CorpusCase> Select(Func<CorpusCase, bool> isOfInterest)
        {
            return Cases.Where(corpusCase => !Skipped.ContainsKey(corpusCase.Name) && !Deviations.ContainsKey(corpusCase.Name))
                .Where(isOfInterest);
        }
    }

    /// <summary>
    /// One file of the conformance corpus.
    /// </summary>
    /// <param name="Version">The corpus format version.</param>
    /// <param name="Cases">Every case in the file.</param>
    internal sealed record CorpusDocument(int Version, CorpusCase[] Cases);

    /// <summary>
    /// One case in the conformance corpus.
    /// </summary>
    /// <param name="Name">The case name, which is what the running tests are named after.</param>
    /// <param name="Context">The output context the case is about.</param>
    /// <param name="Intent">The one sentence the case exists to state.</param>
    /// <param name="Template">The template source.</param>
    /// <param name="Data">The data the template is rendered against.</param>
    /// <param name="Output">The expected output, when the case expects one.</param>
    /// <param name="Error">The expected refusal, which is a diagnostic name rather than a message.</param>
    internal sealed record CorpusCase(
        string Name,
        string? Context,
        string? Intent,
        string Template,
        JsonElement Data,
        string? Output = null,
        string? Error = null);

    /// <summary>
    /// The source generated serialization context for the conformance corpus, so reading a case needs no reflection based serializer.
    /// </summary>
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(CorpusDocument))]
    [JsonSerializable(typeof(CorpusCase))]
    internal sealed partial class HtmlTemplateCorpusContext : JsonSerializerContext;
}
