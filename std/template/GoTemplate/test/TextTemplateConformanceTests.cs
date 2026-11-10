namespace Neotales.GoTemplate.Tests
{

    /// <summary>
    /// Renders the checked in conformance corpus for the text template grammar.
    /// </summary>
    /// <remarks>
    /// Every case in <c>std/template/conformance/text-template-v1.json</c> is
    /// either rendered, refused, or named in
    /// <see cref="TextTemplateConformanceCorpus.Skipped"/> or
    /// <see cref="TextTemplateConformanceCorpus.Deviations"/>. A case that is
    /// only absent is not covered, and
    /// <see cref="EveryCaseInTheCorpusIsAccountedFor"/> fails when one is.
    /// <para>
    /// That test cannot notice a case <em>removed</em> from the corpus, because
    /// every partition it compares is computed from the corpus: a case that is
    /// gone is gone from both sides of the comparison. The suite's claim is that
    /// no case in the corpus may be silently dropped, so that claim is carried by
    /// <see cref="TheCorpusIsTheShapeTheExpectationPins"/>, which holds the
    /// corpus against <see cref="TextTemplateConformanceExpectation"/>: a checked
    /// in list of case names and treatments that nothing derives from the corpus
    /// and nothing regenerates.
    /// </para>
    /// </remarks>
    public sealed class TextTemplateConformanceTests
    {

        /// <summary>
        /// Gets the case names whose expected output this project renders.
        /// </summary>
        public static TheoryData<string> RenderedCaseNames { get; } = Names(TextTemplateConformanceCorpus.RenderedCases);

        /// <summary>
        /// Gets the case names whose expected diagnostic this project refuses.
        /// </summary>
        public static TheoryData<string> RefusedCaseNames { get; } = Names(TextTemplateConformanceCorpus.RefusedCases);

        [Theory]
        [MemberData(nameof(RenderedCaseNames))]
        public void RendersTheCaseToTheOutputTheCorpusRecords(string name)
        {
            CorpusCase corpusCase = Case(name);

            string actual = Template
                .Parse(corpusCase.Template, new TemplateParseOptions { Name = name })
                .Render(
                    TemplateValue.FromJsonElement(corpusCase.Data),
                    new TemplateRenderOptions { Functions = TextTemplateConformanceCorpus.Functions });

            Assert.Equal(corpusCase.Output, actual);
        }

        [Theory]
        [MemberData(nameof(RefusedCaseNames))]
        public void RefusesTheCaseWithTheDiagnosticTheCorpusRecords(string name)
        {
            CorpusCase corpusCase = Case(name);

            TemplateException? refusal = Refusal(corpusCase);

            Assert.NotNull(refusal);
            Assert.Equal(DiagnosticCode(corpusCase.Diagnostic!), refusal.Diagnostic.Code);
            Assert.Equal(corpusCase.Error, refusal.Diagnostic.Message);
        }

        /// <summary>
        /// Every case in the corpus is rendered, refused, or named in the skip or
        /// deviation list.
        /// </summary>
        /// <remarks>
        /// The uniqueness assertion is the part of this test that can fail on its
        /// own. The rest compares partitions that are all computed from the corpus,
        /// so a case deleted from the corpus leaves both sides of the comparison
        /// together and this test still passes. That is what
        /// <see cref="TheCorpusIsTheShapeTheExpectationPins"/> is for, and it is
        /// why this test is not the one the suite's claim rests on.
        /// </remarks>
        [Fact]
        public void EveryCaseInTheCorpusIsAccountedFor()
        {
            string[] everyCase = [.. TextTemplateConformanceCorpus.Cases.Select(static corpusCase => corpusCase.Name)];

            string[] accounted = [..
                TextTemplateConformanceCorpus.RenderedCases.Select(static corpusCase => corpusCase.Name)
                    .Concat(TextTemplateConformanceCorpus.RefusedCases.Select(static corpusCase => corpusCase.Name))
                    .Concat(TextTemplateConformanceCorpus.Skipped.Keys)
                    .Concat(TextTemplateConformanceCorpus.Deviations.Keys)];

            Assert.Equal(everyCase.Length, new HashSet<string>(everyCase, StringComparer.Ordinal).Count);
            Assert.Equal(everyCase.Order(StringComparer.Ordinal), accounted.Order(StringComparer.Ordinal));
        }

        /// <summary>
        /// The corpus holds exactly the cases the checked in expectation pins, and
        /// this project treats each of them the way the expectation says.
        /// </summary>
        /// <remarks>
        /// This is the guard that makes "no case in the corpus may be silently
        /// dropped" a property of the suite rather than an intention. Every other
        /// comparison in this class holds the corpus against a partition computed
        /// from the corpus, so removing a case removes it from the corpus and from
        /// the partition in the same edit and the suite reports nothing.
        /// <para>
        /// The expectation is a file of its own and nothing regenerates it, so a
        /// case cannot be added, removed, renamed or retyped without somebody
        /// editing the statement of the claim in the same commit. The loader
        /// refuses to hand back an empty expectation for the same reason: a guard
        /// that compares the corpus against nothing passes for every corpus,
        /// including one with cases deleted from it.
        /// </para>
        /// </remarks>
        [Fact]
        public void TheCorpusIsTheShapeTheExpectationPins()
        {
            CorpusExpectationDocument expectation = TextTemplateConformanceExpectation.Expectation;

            // A corpus that loaded nothing passes every other assertion in this
            // class vacuously, so an empty corpus is named here rather than left to
            // be inferred from a count.
            Assert.True(
                TextTemplateConformanceCorpus.Cases.Count > 0,
                $"the corpus {TextTemplateConformanceExpectation.PinnedCorpusFileName} holds no case, so every case assertion in this project is passing without running a case, while the expectation pins {expectation.Count}");

            // The expectation has to be a statement: written in ordinal order with
            // no name twice. A file that does not say which cases it names is not
            // the value the corpus is held to, and the differences below mean
            // nothing without it.
            string[] pinned = [.. expectation.Cases.Select(static pinnedCase => pinnedCase.Case)];
            string[] held = [.. TextTemplateConformanceCorpus.Cases.Select(static corpusCase => corpusCase.Name)];

            Assert.Equal(
                pinned.Order(StringComparer.Ordinal),
                pinned);
            Assert.Equal(
                pinned.Length,
                new HashSet<string>(pinned, StringComparer.Ordinal).Count);

            // The names come before the count, because a count says that something
            // is wrong while the difference says which case went missing or
            // arrived uninvited, and a reader needs that to know what to do.
            string[] missing = [.. pinned.Except(held, StringComparer.Ordinal)];
            string[] unpinned = [.. held.Except(pinned, StringComparer.Ordinal)];

            Assert.True(
                missing.Length == 0 && unpinned.Length == 0,
                $"the corpus is not the shape this project pins: the expectation names {pinned.Length} case(s) and the corpus holds {held.Length}, the corpus is missing [{string.Join(", ", missing)}] and holds [{string.Join(", ", unpinned)}] that the expectation does not name. A case is added, removed, renamed or retyped by editing {TextTemplateConformanceExpectation.PinnedCorpusFileName} and {TextTemplateConformanceExpectation.ExpectationFileName} in std/template/conformance in the same commit, so the diff on the expectation is the reviewable change to the claim.");

            Assert.Equal(
                expectation.Count,
                held.Length);

            foreach (CorpusExpectationCase pinnedCase in expectation.Cases)
            {
                Assert.Contains(
                    pinnedCase.Expectation,
                    TextTemplateConformanceExpectation.KnownTreatments);

                string treated = Treatment(pinnedCase.Case);

                Assert.True(
                    string.Equals(pinnedCase.Expectation, treated, StringComparison.Ordinal),
                    $"the expectation pins the corpus case {pinnedCase.Case} as {pinnedCase.Expectation} and this project treats it as {treated}");
            }
        }

        [Fact]
        public void EveryCaseCarriesExactlyOneExpectation()
        {
            foreach (CorpusCase corpusCase in TextTemplateConformanceCorpus.Cases)
            {
                bool hasOutput = corpusCase.Output is not null;
                bool hasDiagnostic = corpusCase.Diagnostic is not null;

                Assert.True(
                    hasOutput ^ hasDiagnostic,
                    $"the corpus case {corpusCase.Name} must carry exactly one of output and diagnostic");

                if (hasDiagnostic)
                {
                    Assert.False(
                        string.IsNullOrEmpty(corpusCase.Error),
                        $"the corpus case {corpusCase.Name} names a diagnostic and must record the refusal as well");
                }
            }
        }

        [Fact]
        public void EverySkipAndDeviationNamesACaseThatExistsAndSaysWhy()
        {
            string[] everyCase = [.. TextTemplateConformanceCorpus.Cases.Select(static corpusCase => corpusCase.Name)];

            foreach ((string name, string reason) in TextTemplateConformanceCorpus.Skipped)
            {
                Assert.Contains(name, everyCase);
                Assert.False(
                    string.IsNullOrWhiteSpace(reason),
                    $"the corpus case {name} is a named skip and must say why it cannot run here");
            }

            foreach ((string name, string reason) in TextTemplateConformanceCorpus.Deviations)
            {
                Assert.Contains(name, everyCase);
                Assert.False(
                    string.IsNullOrWhiteSpace(reason),
                    $"the corpus case {name} is a recorded deviation and must say what the engine does instead");
            }
        }

        [Theory]
        [InlineData("helper_wrong_arity")]
        public void ARecordedDeviationIsWhatTheEngineActuallyDoes(string name)
        {
            // The corpus case helper_wrong_arity records the refusal "safe Sprig
            // helper trim expects 1 arguments, received 2". This engine has no arity
            // table, so the call renders. The corpus keeps the reference's expectation
            // and this test pins the difference, so neither side can be edited to
            // agree with the other.
            CorpusCase corpusCase = Case(name);
            Assert.Equal("unsupported_function", corpusCase.Diagnostic);
            Assert.Equal("safe Sprig helper trim expects 1 arguments, received 2", corpusCase.Error);

            string actual = Template
                .Parse(corpusCase.Template)
                .Render(
                    TemplateValue.FromJsonElement(corpusCase.Data),
                    new TemplateRenderOptions { Functions = TextTemplateConformanceCorpus.Functions });

            Assert.Equal("neo", actual);
        }

        [Fact]
        public void EveryDiagnosticNameTheCorpusUsesMapsToAnEngineCode()
        {
            // A diagnostic name in the corpus that no longer mapped to an engine code
            // would quietly turn a refusal assertion into a lookup failure, so the
            // mapping is asserted to be total from both ends.
            string[] used = [.. TextTemplateConformanceCorpus.Cases
                .Select(static corpusCase => corpusCase.Diagnostic)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)];

            Assert.Equal(["missing_value", "parse_error", "unsupported_function"], used);
            Assert.Equal(used.Length, DiagnosticCodes.Count);
        }

        /// <summary>
        /// How this project treats one corpus case, named the way the expectation
        /// file names it.
        /// </summary>
        /// <param name="name">The corpus case name.</param>
        /// <returns>
        /// One of the treatments in
        /// <see cref="TextTemplateConformanceExpectation.KnownTreatments"/>, or
        /// <c>unaccounted</c> for a case that is in none of the partitions, which
        /// is a value no expectation file may pin and therefore a failure a reader
        /// can act on.
        /// </returns>
        private static string Treatment(string name)
        {
            if (TextTemplateConformanceCorpus.Deviations.ContainsKey(name))
            {
                return TextTemplateConformanceExpectation.Deviation;
            }

            if (TextTemplateConformanceCorpus.Skipped.ContainsKey(name))
            {
                return TextTemplateConformanceExpectation.Skipped;
            }

            if (TextTemplateConformanceCorpus.RenderedCases.Any(corpusCase => string.Equals(corpusCase.Name, name, StringComparison.Ordinal)))
            {
                return TextTemplateConformanceExpectation.Rendered;
            }

            if (TextTemplateConformanceCorpus.RefusedCases.Any(corpusCase => string.Equals(corpusCase.Name, name, StringComparison.Ordinal)))
            {
                return TextTemplateConformanceExpectation.Refused;
            }

            return "unaccounted";
        }

        private static TheoryData<string> Names(IReadOnlyList<CorpusCase> cases)
        {
            var names = new TheoryData<string>();
            foreach (CorpusCase corpusCase in cases)
            {
                names.Add(corpusCase.Name);
            }

            return names;
        }

        private static CorpusCase Case(string name)
        {
            return TextTemplateConformanceCorpus.Cases.Single(
                corpusCase => string.Equals(corpusCase.Name, name, StringComparison.Ordinal));
        }

        private static TemplateException? Refusal(CorpusCase corpusCase)
        {
            try
            {
                Template
                    .Parse(corpusCase.Template, new TemplateParseOptions { Name = corpusCase.Name })
                    .Render(
                        TemplateValue.FromJsonElement(corpusCase.Data),
                        new TemplateRenderOptions { Functions = TextTemplateConformanceCorpus.Functions });
                return null;
            }
            catch (TemplateException refusal)
            {
                return refusal;
            }
        }

        private static TemplateDiagnosticCode DiagnosticCode(string diagnostic)
        {
            return DiagnosticCodes.TryGetValue(diagnostic, out TemplateDiagnosticCode code)
                ? code
                : throw new InvalidOperationException($"the corpus diagnostic {diagnostic} maps to no engine code");
        }

        private static Dictionary<string, TemplateDiagnosticCode> DiagnosticCodes
        {
            get;
        } =
            new Dictionary<string, TemplateDiagnosticCode>(StringComparer.Ordinal)
            {
                ["missing_value"] = TemplateDiagnosticCode.MissingValue,
                ["parse_error"] = TemplateDiagnosticCode.ParseError,
                ["unsupported_function"] = TemplateDiagnosticCode.UnsupportedFunction,
            };
    }
}
