using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.GoTemplate.Tests
{

    /// <summary>
    /// The checked in conformance corpus for the text template grammar, and the partition of it that this project's tests actually run.
    /// </summary>
    /// <remarks>
    /// The corpus is a copied file rather than a path into another tree, because a
    /// fixture that lives somewhere this repository cannot reference is a fixture
    /// that stops being checked the first time nobody is looking. The cases with an
    /// <c>output</c> were derived from Go's own <c>text/template</c> behaviour and
    /// the cases with a <c>diagnostic</c> record the refusal the reference made
    /// rather than an output.
    /// <para>
    /// Every partition this class hands out is computed from the file it reads, so
    /// none of them can notice a case the file no longer holds. That is what
    /// <see cref="TextTemplateConformanceExpectation"/> is for: it is the shape
    /// this file is required to keep, held in a file nothing regenerates.
    /// </para>
    /// </remarks>
    internal static class TextTemplateConformanceCorpus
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
        /// Gets the cases that carry an expected diagnostic and that the conformance tests refuse.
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
        /// either rendered or refused, once the Sprig shaped string helpers are
        /// registered in <see cref="Functions"/>.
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
        /// quietly editing one side of it.
        /// </remarks>
        public static IReadOnlyDictionary<string, string> Deviations
        {
            get;
        } =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // The reference refused a call with the wrong number of arguments,
                // because its function table carries a declared arity per name. This
                // engine has no arity table: a TemplateFunction receives a
                // TemplateFunctionInvocation and the registered function decides what
                // to do with the arguments it is handed, which is the contract Go
                // itself has. So the case is a statement about the reference's
                // function table, not about the grammar, and the grammar cannot meet it.
                ["helper_wrong_arity"] =
                    "the engine does not validate the arity of a registered function, so the call renders instead of being refused",
            };

        /// <summary>
        /// Gets the helpers the corpus cases need, in the order and the argument order the corpus recorded them against.
        /// </summary>
        /// <remarks>
        /// These are the Sprig shaped string helpers, written out here rather than
        /// taken from <c>Neotales.Sprig</c>, which has not landed. The claim these
        /// cases carry is about the grammar, the pipeline and the call, so the
        /// functions are the smallest thing that makes each case meaningful rather
        /// than a second implementation of a package.
        /// </remarks>
        public static TemplateFunctionRegistry Functions
        {
            get;
        } = TemplateFunctionRegistry.Empty
            .With("default", Default)
            .With("quote", Quote)
            .With("trim", Trim)
            .With("lower", Lower)
            .With("upper", Upper)
            .With("contains", Contains);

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
        static TextTemplateConformanceCorpus()
        {
            RenderedCases = [.. Select(static c => c.Output is not null)];
            RefusedCases = [.. Select(static c => c.Diagnostic is not null)];
        }

        private static CorpusDocument Load()
        {
            using Stream stream = typeof(TextTemplateConformanceCorpus).Assembly
                .GetManifestResourceStream("Neotales.GoTemplate.Tests.conformance.text-template.v1.json")
                ?? throw new InvalidOperationException(
                    "the conformance corpus is not embedded in this assembly, so no case can run");

            CorpusDocument document = JsonSerializer.Deserialize(stream, TextTemplateCorpusContext.Default.CorpusDocument)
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
                    $"the conformance corpus {TextTemplateConformanceExpectation.PinnedCorpusFileName} has no cases array, so every case assertion in this project would pass without running a case");
            }

            return document;
        }

        private static IEnumerable<CorpusCase> Select(Func<CorpusCase, bool> isOfInterest)
        {
            return Cases.Where(corpusCase => !Skipped.ContainsKey(corpusCase.Name) && !Deviations.ContainsKey(corpusCase.Name))
                .Where(isOfInterest);
        }

        private static TemplateValue Default(TemplateFunctionInvocation invocation)
        {
            string value = Render(invocation, 1);

            return TemplateValue.String(value.Length == 0 ? Render(invocation, 0) : value);
        }

        private static TemplateValue Quote(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(GoQuote(Render(invocation, 0)));
        }

        private static TemplateValue Trim(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(Render(invocation, 0).Trim());
        }

        private static TemplateValue Lower(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(Render(invocation, 0).ToLowerInvariant());
        }

        private static TemplateValue Upper(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(Render(invocation, 0).ToUpperInvariant());
        }

        /// <summary>
        /// The Sprig argument order, which is the order the corpus case was recorded against: the needle first, then the haystack.
        /// </summary>
        /// <param name="invocation">The call to evaluate.</param>
        /// <returns>A boolean value holding the result of the search.</returns>
        private static TemplateValue Contains(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.Boolean(
                Render(invocation, 1).Contains(Render(invocation, 0), StringComparison.Ordinal));
        }

        private static string Render(TemplateFunctionInvocation invocation, int index)
        {
            return invocation.Arguments[index].Render();
        }

        /// <summary>
        /// Produces the Go style double quoted literal the reference's quote helper produced.
        /// </summary>
        /// <param name="value">The text to quote.</param>
        /// <returns>The quoted literal.</returns>
        private static string GoQuote(string value)
        {
            var quoted = new StringBuilder(value.Length + 2);
            quoted.Append('"');
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"':
                        quoted.Append("\\\"");
                        break;
                    case '\\':
                        quoted.Append("\\\\");
                        break;
                    case '\n':
                        quoted.Append("\\n");
                        break;
                    case '\r':
                        quoted.Append("\\r");
                        break;
                    case '\t':
                        quoted.Append("\\t");
                        break;
                    default:
                        if (character < ' ')
                        {
                            quoted.Append(CultureInfo.InvariantCulture, $"\\x{(int)character:x2}");
                        }
                        else
                        {
                            quoted.Append(character);
                        }

                        break;
                }
            }

            quoted.Append('"');
            return quoted.ToString();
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
    /// <param name="Template">The template source.</param>
    /// <param name="Data">The data the template is rendered against.</param>
    /// <param name="Output">The expected output, when the case expects one.</param>
    /// <param name="Error">The expected refusal message, when the case expects one.</param>
    /// <param name="Diagnostic">The expected diagnostic code, when the case expects one.</param>
    internal sealed record CorpusCase(
        string Name,
        string Template,
        JsonElement Data,
        string? Output = null,
        string? Error = null,
        string? Diagnostic = null);

    /// <summary>
    /// The source generated serialization context for the conformance corpus, so reading a case needs no reflection based serializer.
    /// </summary>
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(CorpusDocument))]
    [JsonSerializable(typeof(CorpusCase))]
    internal sealed partial class TextTemplateCorpusContext : JsonSerializerContext;
}
