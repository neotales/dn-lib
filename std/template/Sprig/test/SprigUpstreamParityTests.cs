using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

using Neotales.Crypto;
using Neotales.GoTemplate;

namespace Neotales.Sprig.Tests
{

    /// <summary>
    /// Ports stable examples from the upstream Masterminds Sprig test suite.
    /// </summary>
    public sealed class SprigUpstreamParityTests
    {
        [Theory]
        [InlineData("{{ htmlDate \"2019-06-13T20:39:39Z\" }}", "2019-06-13")]
        [InlineData("{{ unixEpoch \"2019-06-13T20:39:39Z\" }}", "1560458379")]
        [InlineData("{{ date_in_zone \"02 Jan 06 15:04 -0700\" \"2019-06-13T20:39:39Z\" \"UTC\" }}", "13 Jun 19 20:39 +00:00")]
        [InlineData("{{ date_modify \"24h\" \"2019-06-13T20:39:39Z\" }}", "2019-06-14T20:39:39.0000000+00:00")]
        public void DateFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ htmlDate \"2019-06-13T20:39:39Z\" }}", "2019-06-13")]
        [InlineData(
            "{{ date_in_zone \"02 Jan 06 15:04 -0700\" \"2019-06-13T20:39:39Z\" \"foobar\" }}",
            "13 Jun 19 20:39 +00:00")]
        [InlineData("{{ duration \"61\" }}", "1m1s")]
        [InlineData("{{ durationRound \"24h5s\" }}", "1d")]
        public void RemainingDateContractsMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void AgoUsesGoDurationFormatting()
        {
            TemplateValue root = TemplateValue.Map([
                new("time", TemplateValue.String(DateTimeOffset.UtcNow.AddSeconds(-125).ToString("O"))),
            ]);
            string output = Template.Parse("{{ ago .time }}")
                .Render(root, SprigFunctions.CreateRenderOptions());

            Assert.Matches("^2m[4-6]s$", output);
        }

        [Theory]
        [InlineData("{{ $url := urlParse \"proto://auth@host:80/path?query#fragment\" }}{{ $url.host }}", "host:80")]
        [InlineData("{{ $url := urlParse \"proto://auth@host:80/path?query#fragment\" }}{{ $url.hostname }}", "host")]
        [InlineData("{{ $url := urlParse \"proto://auth@host:80/path?query#fragment\" }}{{ $url.userinfo }}", "auth")]
        [InlineData("{{ urlJoin (urlParse \"proto://host:80/pa%20th?key=val%20ue\") }}", "proto://host:80/pa%20th?key=val%20ue")]
        [InlineData("{{ $url := dict \"fragment\" \"fragment\" \"host\" \"host:80\" \"path\" \"/path\" \"query\" \"query\" \"scheme\" \"proto\" }}{{ urlJoin $url }}", "proto://host:80/path?query#fragment")]
        [InlineData("{{ $url := dict \"fragment\" \"fragment\" \"host\" \"host:80\" \"path\" \"/path\" \"scheme\" \"proto\" \"userinfo\" \"auth\" }}{{ urlJoin $url }}", "proto://auth@host:80/path#fragment")]
        public void UrlFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("proto://host:80/path", "host:80||/path||proto|")]
        [InlineData("something", "||something|||")]
        [InlineData("proto://user:passwor%20d@host:80/path", "host:80|user:passwor%20d|/path||proto|")]
        [InlineData("proto://host:80/pa%20th?key=val%20ue", "host:80||/pa th|key=val%20ue|proto|")]
        public void UrlParseFieldsMatchUpstream(string value, string expected)
        {
            Assert.Equal(
                expected,
                Render(
                    "{{ $url := urlParse \"" + value + "\" }}" +
                    "{{ $url.host }}|{{ $url.userinfo }}|{{ $url.path }}|" +
                    "{{ $url.query }}|{{ $url.scheme }}|{{ $url.fragment }}"));
        }

        [Fact]
        public void UrlOpaqueValuesMatchUpstream()
        {
            Assert.Equal(
                "proto|opaque||||",
                Render(
                    "{{ $url := urlParse \"proto:opaque\" }}{{ $url.scheme }}|{{ $url.opaque }}|" +
                    "{{ $url.path }}|{{ $url.host }}|{{ $url.query }}|{{ $url.fragment }}"));
            Assert.Equal(
                "proto:opaque?query#fragment",
                Render(
                    "{{ urlJoin (dict \"scheme\" \"proto\" \"opaque\" \"opaque\" " +
                    "\"query\" \"query\" \"fragment\" \"fragment\") }}"));
            Assert.Equal(
                "proto:opaque",
                Render(
                    "{{ urlJoin (dict \"scheme\" \"proto\" \"opaque\" \"opaque\" " +
                    "\"host\" \"host\" \"userinfo\" \"user\") }}"));
        }

        [Theory]
        [InlineData("{{ default \"fallback\" \"\" }}", "fallback")]
        [InlineData("{{ empty \"\" }}", "true")]
        [InlineData("{{ coalesce \"\" \"\" \"value\" }}", "value")]
        [InlineData("{{ all \"a\" \"b\" }}", "true")]
        [InlineData("{{ any \"\" \"b\" }}", "true")]
        [InlineData("{{ ternary \"yes\" \"no\" true }}", "yes")]
        [InlineData("{{ fromJson \"[1,2]\" | toJson }}", "[1,2]")]
        [InlineData("{{ fromJson \"not json\" }}", "")]
        public void DefaultAndJsonFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void RawJsonPreservesHtmlCharactersLikeUpstream()
        {
            Assert.Equal("{\"html\":\"<HEAD>\"}", Render("{{ dict \"html\" \"<HEAD>\" | toRawJson }}"));
            Assert.Equal("{\"html\":\"\\u003cHEAD\\u003e\"}", Render("{{ dict \"html\" \"<HEAD>\" | toJson }}"));
        }

        [Theory]
        [InlineData("{{ default \"fallback\" 234 }}", "234")]
        [InlineData("{{ empty false }}", "true")]
        [InlineData("{{ all }}", "true")]
        [InlineData("{{ any }}", "false")]
        public void DefaultAndEmptyEdgeCasesMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ default \"fallback\" }}", "fallback")]
        [InlineData("{{ default \"fallback\" \"value\" \"ignored\" }}", "value")]
        [InlineData("{{ coalesce }}", "<no value>")]
        public void DefaultAndCoalesceVariadicContractsMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ default \"fallback\" (trim \" \") }}", "fallback")]
        [InlineData("{{ upper (trim \" go \" | repeat 2) }}", "GOGO")]
        public void ParenthesizedTemplateExpressionsMatchGoEvaluationOrder(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ abbrevboth 5 10 \"1234 5678 9123\" }}", "...5678...")]
        [InlineData("{{ abbrev 3 \"hello world\" }}", "hello world")]
        [InlineData("{{ abbrevboth 0 3 \"hello world\" }}", "hello world")]
        [InlineData("{{ abbrevboth 1 6 \"hello world\" }}", "hello world")]
        [InlineData("{{ substr -1 3 \"fooo\" }}", "foo")]
        [InlineData("{{ substr 1 -1 \"fooo\" }}", "ooo")]
        [InlineData("{{ substr 1 10 \"fooo\" }}", "ooo")]
        [InlineData("{{ nospace \"h e l l o \" }}", "hello")]
        [InlineData("{{ initials \"First Try\" }}", "FT")]
        [InlineData("{{ wrap 5 \"Hello World\" }}", "Hello\nWorld")]
        [InlineData("{{ wrapWith 5 \"\\t\" \"Hello World\" }}", "Hello\tWorld")]
        [InlineData("{{ indent 2 \"a\\nb\" }}", "  a\n  b")]
        [InlineData("{{ nindent 2 \"a\\nb\" }}", "\n  a\n  b")]
        [InlineData("{{ replace \"x\" \"y\" \"xoxo\" }}", "yoyo")]
        [InlineData("{{ plural \"item\" \"items\" 1 }}", "item")]
        [InlineData("{{ plural \"item\" \"items\" 2 }}", "items")]
        public void RemainingStringFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ regexReplaceAll \"a(x*)b\" \"T\" \"-ab-axxb-\" }}", "-T-T-")]
        [InlineData("{{ regexReplaceAll \"a(x*)b\" \"$1\" \"-ab-axxb-\" }}", "--xx-")]
        [InlineData("{{ regexReplaceAllLiteral \"a(x*)b\" \"$1\" \"-ab-axxb-\" }}", "-$1-$1-")]
        [InlineData("{{ regexSplit \"a\" \"banana\" 0 }}", "[]")]
        [InlineData("{{ regexSplit \"a\" \"banana\" 2 }}", "[b nana]")]
        [InlineData("{{ regexQuoteMeta \"1.2.3\" }}", "1\\.2\\.3")]
        [InlineData("{{ semverCompare \"^1.2.0\" \"1.2.3\" }}", "true")]
        [InlineData("{{ semverCompare \"^1.2.0\" \"2.2.3\" }}", "false")]
        [InlineData("{{ semverCompare \"^0.2.3\" \"0.3.0\" }}", "false")]
        [InlineData("{{ semverCompare \"1.2.x\" \"1.2.9\" }}", "true")]
        [InlineData("{{ semverCompare \"1.2.3 - 2.3.4\" \"2.3.4\" }}", "true")]
        [InlineData("{{ semverCompare \">=1.2.3 <2.0.0 || >=3.0.0\" \"3.1.0\" }}", "true")]
        [InlineData("{{ $version := semver \"1.2.3-beta.1+c0ff33\" }}{{ $version.Prerelease }}", "beta.1")]
        [InlineData("{{ $version := semver \"1.2.3-beta.1+c0ff33\" }}{{ $version.Major }}", "1")]
        [InlineData("{{ semver \"1.2.3\" | (semver \"1.3.3\").Compare }}", "1")]
        public void RegexAndSemanticVersionFunctionsMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ regexReplaceAll \"a(x*)b\" \"$1W\" \"-ab-axxb-\" }}", "---")]
        [InlineData("{{ regexReplaceAll \"a(x*)b\" \"${1}W\" \"-ab-axxb-\" }}", "-W-xxW-")]
        public void RegexReplacementGroupNamesMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void RegexMatchHandlesInvalidPatternsLikeUpstream()
        {
            Assert.Equal("false", Render("{{ regexMatch \"[\" \"value\" }}"));
            Assert.Throws<RegexParseException>(
                () => Render("{{ mustRegexMatch \"[\" \"value\" }}"));
        }

        [Theory]
        [InlineData("{{ regexQuoteMeta \"1.2.3\" }}", "1\\.2\\.3")]
        [InlineData("{{ regexQuoteMeta \"[value]\" }}", "\\[value\\]")]
        public void RegexQuoteMetaUsesGoEscaping(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ semverCompare \"~1.2.0\" \"1.2.9\" }}", "true")]
        [InlineData("{{ semverCompare \"~1.2.0\" \"1.3.0\" }}", "false")]
        [InlineData("{{ semverCompare \"1.2.x\" \"1.2.9\" }}", "true")]
        [InlineData("{{ semverCompare \"1.2.x\" \"1.3.0\" }}", "false")]
        public void SemanticVersionTildeAndWildcardRangesMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void FailSurfacesItsUpstreamMessageAsATemplateError()
        {
            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => Render("{{ fail \"expected failure\" }}"));

            Assert.Contains("expected failure", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void MustFromJsonSurfacesInvalidJsonAsATemplateError()
        {
            Assert.Throws<TemplateRenderException>(() => Render("{{ mustFromJson \"not json\" }}"));
        }

        [Fact]
        public void UpstreamNilCollectionContractsWork()
        {
            Assert.Equal("false", Render("{{ has \"bar\" nil }}"));
            Assert.Equal("<no value>", Render("{{ list | first }}"));
            Assert.Equal("[1 2]", Render("{{ list 1 nil 2 | compact }}"));
            Assert.Equal("[<nil>]", Render("{{ list nil }}"));
            Assert.Equal("[1 2 3 4 5 <nil>]", Render("{{ concat (list 1 2 3) (list 4 5) (list nil) }}"));
            Assert.Equal("{\"value\":null}", Render("{{ dict \"value\" nil | toJson }}"));
            Assert.Equal(string.Empty, Render("{{ nil | quote }}"));
            Assert.Equal(string.Empty, Render("{{ nil | squote }}"));
            Assert.Equal("a b", Render("{{ nil | cat \"a\" \"b\" }}"));
            Assert.Equal("1-2", Render("{{ join \"-\" (list 1 nil 2) }}"));
            Assert.Equal("[1 2]", Render("{{ list 1 nil 2 | toStrings }}"));
        }

        [Fact]
        public void UpstreamDefaultsAcceptMissingMapValues()
        {
            Assert.Equal("fallback", Render("{{ .missing | default \"fallback\" }}"));
            Assert.Equal("fallback", Render("{{ .nested.missing | default \"fallback\" }}"));
            Assert.Equal("value", Render("{{ coalesce .missing \"value\" }}"));
        }

        [Fact]
        public void MustDateHelpersSurfaceInvalidInputsWhileNormalHelpersRecover()
        {
            Assert.Equal(
                "2019-06-13T20:39:39.0000000+00:00",
                Render("{{ dateModify \"not duration\" \"2019-06-13T20:39:39Z\" }}"));
            Assert.Throws<TemplateRenderException>(
                () => Render("{{ mustDateModify \"not duration\" \"2019-06-13T20:39:39Z\" }}"));
            Assert.Throws<TemplateRenderException>(
                () => Render("{{ mustToDate \"2006-01-02\" \"not a date\" }}"));
        }

        [Theory]
        [InlineData("{{ $items := tuple 1 \"a\" \"foo\" }}{{ index $items 2 }}{{ index $items 0 }}{{ index $items 1 }}", "foo1a")]
        [InlineData("{{ $items := tuple 1 2 3 }}{{ append $items 4 | len }}", "4")]
        [InlineData("{{ $items := tuple 1 2 3 4 }}{{ prepend $items 0 | join \"-\" }}", "0-1-2-3-4")]
        [InlineData("{{ tuple 1 2 3 4 5 6 7 | chunk 3 | len }}", "3")]
        [InlineData("{{ tuple 1 2 3 | initial | last }}", "2")]
        [InlineData("{{ tuple 1 2 3 | rest | first }}", "2")]
        [InlineData("{{ tuple 1 2 3 | reverse | first }}", "3")]
        [InlineData("{{ list 1 0 \"\" \"hello\" | compact }}", "[1 hello]")]
        [InlineData("{{ list 1 1 1 2 2 | uniq }}", "[1 2]")]
        [InlineData("{{ without (list 1 1 2) 1 }}", "[2]")]
        [InlineData("{{ concat (list 1 2) (list 3 4) }}", "[1 2 3 4]")]
        [InlineData("{{ $items := list \"a\" \"b\" \"c\" }}{{ append $items \"d\" | join \"-\" }}", "a-b-c-d")]
        [InlineData("{{ $items := list \"a\" \"b\" \"c\" }}{{ prepend $items \"z\" | join \"-\" }}", "z-a-b-c")]
        [InlineData("{{ $items := list \"a\" \"b\" \"c\" }}{{ slice $items }}", "[a b c]")]
        [InlineData("{{ $items := list \"a\" \"b\" \"c\" }}{{ slice $items 1 3 }}", "[b c]")]
        [InlineData("{{ $items := list \"a\" \"b\" \"c\" \"d\" \"e\" }}{{ chunk 2 $items }}", "[[a b] [c d] [e]]")]
        [InlineData("{{ $items := list \"a\" \"b\" \"a\" }}{{ has \"b\" $items }}|{{ without $items \"a\" }}", "true|[b]")]
        public void ListFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void DictionaryFunctionsMatchTheSupportedUpstreamContracts()
        {
            Template template = Template.Parse(
                "{{ $updated := set .dictionary \"two\" \"2\" }}" +
                "{{ get $updated \"one\" }}|{{ get $updated \"two\" }}|" +
                "{{ $trimmed := unset $updated \"one\" }}" +
                "{{ keys $trimmed | join \",\" }}|" +
                "{{ pluck \"name\" .dictionary .other | join \",\" }}|" +
                "{{ dig \"nested\" \"value\" \"fallback\" .dictionary }}");

            TemplateValue root = TemplateValue.Map([
                new(
                    "dictionary",
                    TemplateValue.Map([
                        new("one", TemplateValue.String("1")),
                        new("nested", TemplateValue.Map([new("value", TemplateValue.String("found"))])),
                        new("name", TemplateValue.String("neo")),
                    ])),
                new("other", TemplateValue.Map([new("name", TemplateValue.String("sprig"))])),
            ]);

            Assert.Equal(
                "1|2|name,nested,two|neo,sprig|found",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = SprigFunctions.CreateRegistry(),
                    }));
        }

        [Fact]
        public void DictionaryAllowsAnOddFinalKeyLikeUpstream()
        {
            Assert.Equal(string.Empty, Render("{{ dict 1 2 \"three\" \"four\" 5 | get \"5\" }}"));
            Assert.Equal("second", Render("{{ dict \"key\" \"first\" \"key\" \"second\" | get \"key\" }}"));
            Assert.Equal("0|2", Render("{{ $d := dict \"one\" 1 \"two\" 2 }}{{ pick $d | len }}|{{ omit $d | len }}"));
        }

        [Fact]
        public void SetAndUnsetMutateTheirUpstreamDictionaryArgument()
        {
            Assert.Equal(
                "3|false",
                Render(
                    "{{ $dictionary := dict \"one\" 1 \"two\" 2 }}" +
                    "{{ $_ := set $dictionary \"two\" 3 }}" +
                    "{{ $_ := unset $dictionary \"one\" }}" +
                    "{{ $dictionary.two }}|{{ hasKey $dictionary \"one\" }}"));
        }

        [Fact]
        public void MergeMutatesAndDeepMergesItsUpstreamDestination()
        {
            Assert.Equal(
                "1|3|2",
                Render(
                    "{{ $destination := dict \"one\" (dict \"left\" 1) }}" +
                    "{{ $source := dict \"one\" (dict \"right\" 3) \"two\" 2 }}" +
                    "{{ $_ := merge $destination $source }}" +
                    "{{ $destination.one.left }}|{{ $destination.one.right }}|{{ $destination.two }}"));
        }

        [Fact]
        public void DeepCopyDoesNotShareNestedMaps()
        {
            Assert.Equal(
                "original|changed",
                Render(
                    "{{ $original := dict \"nested\" (dict \"value\" \"original\") }}" +
                    "{{ $copy := deepCopy $original }}{{ $nested := get $copy \"nested\" }}" +
                    "{{ $_ := set $nested \"value\" \"changed\" }}" +
                    "{{ $original.nested.value }}|{{ $copy.nested.value }}"));
        }

        [Theory]
        [InlineData(
            "{{ range $i, $e := until 5 }}{{ $i }}{{ $e }}{{ end }}",
            "0011223344")]
        [InlineData(
            "{{ range $i, $e := untilStep 0 -10 -2 }}{{ $i }}{{ $e }} {{ end }}",
            "00 1-2 2-4 3-6 4-8 ")]
        [InlineData(
            "{{ $d := dict \"one\" 1 \"two\" 2 }}{{ pick $d \"two\" | len }}|" +
            "{{ omit $d \"one\" | len }}|{{ get $d \"missing\" }}",
            "1|1|")]
        public void CoreTemplateAndDictionaryBehaviorsMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData(
            "{{ toDate \"2006-01-02\" \"2017-12-31\" | date \"02/01/2006\" }}",
            "31/12/2017")]
        [InlineData("{{ duration \"93784\" }}", "26h3m4s")]
        [InlineData("{{ durationRound \"2400h5s\" }}", "3mo")]
        [InlineData("{{ htmlDateInZone \"2019-06-13T20:39:39Z\" \"UTC\" }}", "2019-06-13")]
        [InlineData(
            "{{ $d := dict \"a\" (dict \"b\" (dict \"c\" 1)) }}" +
            "{{ dig \"a\" \"b\" \"z\" \"fallback\" $d }}",
            "fallback")]
        [InlineData(
            "{{ $d := dict \"a\" 1 \"b\" 2 }}{{ values $d | sortAlpha | join \",\" }}",
            "1,2")]
        [InlineData("{{ mustRegexFind \"[0-9]+\" \"neo42\" }}", "42")]
        [InlineData("{{ typeOf (list \"value\") }}|{{ kindOf (list \"value\") }}", "slice|slice")]
        public void RemainingUpstreamContractsMatch(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ atoi \"42\" }}", "42")]
        [InlineData("{{ b32enc \"foo\" }}", "MZXW6===")]
        [InlineData("{{ biggest 1 3 2 }}", "3")]
        [InlineData("{{ dateInZone \"2006-01-02\" \"2019-06-13T20:39:39Z\" \"UTC\" }}", "2019-06-13")]
        [InlineData("{{ deepEqual (list 1 2) (list 1 2) }}", "true")]
        [InlineData("{{ hasPrefix \"cat\" \"catch\" }}", "true")]
        [InlineData("{{ hasSuffix \"cat\" \"bobcat\" }}", "true")]
        [InlineData("{{ int64 42 }}", "42")]
        [InlineData("{{ list 1 0 | mustCompact }}", "[1]")]
        [InlineData("{{ $d := dict \"key\" \"value\" }}{{ get (mustDeepCopy $d) \"key\" }}", "value")]
        [InlineData("{{ mustFirst (list 1 2) }}", "1")]
        [InlineData("{{ mustHas 1 (list 1 2) }}", "true")]
        [InlineData("{{ mustInitial (list 1 2) }}", "[1]")]
        [InlineData("{{ mustLast (list 1 2) }}", "2")]
        [InlineData("{{ $d := dict \"key\" \"old\" }}{{ get (mustMerge $d (dict \"next\" \"new\")) \"next\" }}", "new")]
        [InlineData("{{ mustPrepend (list 2) 1 }}", "[1 2]")]
        [InlineData("{{ mustPush (list 1) 2 }}", "[1 2]")]
        [InlineData("{{ mustRegexFindAll \"a\" \"banana\" -1 }}", "[a a a]")]
        [InlineData("{{ mustRegexReplaceAll \"a\" \"x\" \"banana\" }}", "bxnxnx")]
        [InlineData("{{ mustRegexSplit \"a\" \"banana\" -1 }}", "[b n n ]")]
        [InlineData("{{ mustRest (list 1 2) }}", "[2]")]
        [InlineData("{{ mustReverse (list 1 2) }}", "[2 1]")]
        [InlineData("{{ mustToJson (dict \"key\" \"value\") }}", "{\"key\":\"value\"}")]
        [InlineData("{{ mustToPrettyJson (dict \"key\" \"value\") }}", "{\n  \"key\": \"value\"\n}")]
        [InlineData("{{ mustToRawJson (dict \"key\" \"value\") }}", "{\"key\":\"value\"}")]
        [InlineData("{{ mustUniq (list 1 1 2) }}", "[1 2]")]
        [InlineData("{{ must_date_modify \"1h\" \"2019-06-13T20:39:39Z\" }}", "2019-06-13T21:39:39.0000000+00:00")]
        [InlineData("{{ push (list 1) 2 }}", "[1 2]")]
        [InlineData("{{ swapcase \"Hello\" }}", "hELLO")]
        [InlineData("{{ toPrettyJson (dict \"key\" \"value\") }}", "{\n  \"key\": \"value\"\n}")]
        [InlineData("{{ trimall \"$\" \"$value$\" }}", "value")]
        [InlineData("{{ untitle \"First Try\" }}", "first try")]
        public void RemainingRegisteredFunctionsMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void RandomIntegerAndShuffleMeetTheirUpstreamContracts()
        {
            Assert.InRange(int.Parse(Render("{{ randInt 10 11 }}"), CultureInfo.InvariantCulture), 10, 10);

            string shuffled = Render("{{ shuffle \"abc\" }}");
            Assert.Equal("abc", string.Concat(shuffled.OrderBy(static character => character)));
        }

        [Fact]
        public void GetHostByNameReturnsAnIpAddressLikeUpstream()
        {
            Assert.True(IPAddress.TryParse(Render("{{ getHostByName \"localhost\" }}"), out _));
        }

        [Theory]
        [InlineData("{{ snakecase \"HTTPServer\" }}", "http_server")]
        [InlineData("{{ snakecase \"NoHTTPS\" }}", "no_https")]
        [InlineData("{{ camelcase \"_camel_case\" }}", "_CamelCase")]
        [InlineData("{{ camelcase \"_complex__case_\" }}", "_Complex_Case_")]
        [InlineData("{{ kebabcase \"GO_PATH\" }}", "go-path")]
        public void CasingFunctionsMatchUpstreamEdgeCases(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData(
            "{{ $values := \"foo$bar$baz\" | split \"$\" }}{{ $values._0 }}",
            "foo")]
        [InlineData(
            "{{ $values := \"foo$bar$baz\" | splitn \"$\" 2 }}{{ $values._1 }}",
            "bar$baz")]
        [InlineData("{{ len \"two\" | plural \"1 char\" \"chars\" }}", "chars")]
        public void StringMapAndCoreBuiltInContractsMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void JoinAcceptsAStringValueLikeUpstream()
        {
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("abc"))]);
            Assert.Equal(
                "abc",
                Template.Parse("{{ join \"-\" .value }}")
                    .Render(root, SprigFunctions.CreateRenderOptions()));
        }

        [Fact]
        public void ToStringsAcceptsAScalarValueLikeUpstream()
        {
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("abc"))]);
            Assert.Equal(
                "[abc]",
                Template.Parse("{{ .value | toStrings }}")
                    .Render(root, SprigFunctions.CreateRenderOptions()));
        }

        [Fact]
        public void SortAlphaAcceptsAScalarValueLikeUpstream()
        {
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("abc"))]);
            Assert.Equal(
                "[abc]",
                Template.Parse("{{ .value | sortAlpha }}")
                    .Render(root, SprigFunctions.CreateRenderOptions()));
        }

        [Theory]
        [InlineData(
            "{{ $items := regexSplit \"/\" \"foo/bar/baz\" -1 }}" +
            "{{ mustAppend $items \"qux\" | join \"-\" }}",
            "foo-bar-baz-qux")]
        [InlineData(
            "{{ range (tuple 1 2 3 4 5 6 7 8 | mustChunk 3) }}" +
            "{{ . | join \"-\" }}|{{ end }}",
            "1-2-3|4-5-6|7-8|")]
        [InlineData(
            "{{ mustSlice (regexSplit \"/\" \"foo/bar/baz\" -1) 1 2 }}",
            "[bar]")]
        [InlineData("{{ mustWithout (list 1 2 3) }}", "[1 2 3]")]
        [InlineData(
            "{{ concat (list 1 2 3) (list 4 5) (list (list \"foo\")) }}",
            "[1 2 3 4 5 [foo]]")]
        public void MustListAndConcatContractsMatchUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData(
            "{{ $target := dict }}{{ $one := dict \"foo\" (dict \"bar\" \"baz\") \"qux\" true }}" +
            "{{ $two := dict \"foo\" (dict \"bar\" \"baz2\") \"qux\" false }}" +
            "{{ mergeOverwrite $target $one | toString | trunc 0 }}" +
            "{{ $_ := mergeOverwrite $target $two }}{{ $one }}",
            "map[foo:map[bar:baz2] qux:true]")]
        [InlineData(
            "{{ $target := dict }}{{ $one := dict \"foo\" (dict \"bar\" \"baz\") \"qux\" true }}" +
            "{{ $two := dict \"foo\" (dict \"bar\" \"baz2\") \"qux\" false }}" +
            "{{ deepCopy $one | mergeOverwrite $target | toString | trunc 0 }}" +
            "{{ $_ := mergeOverwrite $target $two }}{{ $one }}",
            "map[foo:map[bar:baz] qux:true]")]
        public void MergeOverwriteSharesNestedMapsUntilDeepCopyMatchesUpstream(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void BcryptAndHtpasswdMatchUpstreamVerificationContracts()
        {
            string password = "correct horse battery staple";
            string hash = Render($"{{{{ bcrypt \"{password}\" }}}}");
            string credential = Render($"{{{{ htpasswd \"neo\" \"{password}\" }}}}");
            string shaCredential = Render($"{{{{ htpasswd \"neo\" \"{password}\" \"sha\" }}}}");

            Assert.True(BcryptPasswordHash.Verify(Encoding.UTF8.GetBytes(password), hash));
            Assert.StartsWith("neo:", credential);
            Assert.True(BcryptPasswordHash.Verify(Encoding.UTF8.GetBytes(password), credential.AsSpan(4)));
            Assert.StartsWith("neo:{SHA}", shaCredential);
            Assert.Equal(
                "bcrypt: password length exceeds 72 bytes",
                Render("{{ bcrypt \"" + new string('x', 80) + "\" }}"));
        }

        [Theory]
        [InlineData("{{ sha512sum \"abc\" }}", "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
        [InlineData("{{ sha256sum \"abc\" }}", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
        [InlineData("{{ sha1sum \"abc\" }}", "a9993e364706816aba3e25717850c26c9cd0d89d")]
        [InlineData("{{ adler32sum \"abc\" }}", "38600999")]
        [InlineData("{{ duration 61 }}", "1m1s")]
        [InlineData("{{ duration 93784 }}", "26h3m4s")]
        [InlineData("{{ durationRound \"2h5s\" }}", "2h")]
        [InlineData("{{ durationRound \"24h5s\" }}", "1d")]
        [InlineData("{{ durationRound \"2400h5s\" }}", "3mo")]
        [InlineData("{{ durationRound \"24h\" }}", "24h")]
        [InlineData("{{ durationRound \"1s\" }}", "0s")]
        [InlineData("{{ durationRound \"invalid\" }}", "0s")]
        [InlineData("{{ durationRound \"-2h5s\" }}", "2h")]
        [InlineData("{{ durationRound 10000000000 }}", "10s")]
        public void CryptoHashesAndDurationFunctionsMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ add1 3 }}", "4")]
        [InlineData("{{ add1f 3.4 }}", "4.4")]
        [InlineData("{{ addf 1.2 2.3 }}", "3.5")]
        [InlineData("{{ divf 7 2 }}", "3.5")]
        [InlineData("{{ mulf 1.5 2 }}", "3.0")]
        [InlineData("{{ subf 5 1.5 }}", "3.5")]
        [InlineData("{{ ceil 1.2 }}", "2")]
        [InlineData("{{ floor 1.8 }}", "1")]
        [InlineData("{{ round 1.5 0 }}", "2")]
        [InlineData("{{ round 123.2329999 2 0.3 }}", "123.23")]
        [InlineData("{{ round 123.233 2 0.3 }}", "123.24")]
        [InlineData("{{ maxf 1.4 2 3 }}", "3")]
        [InlineData("{{ minf 1.4 2 3 }}", "1.4")]
        [InlineData("{{ seq 2 2 6 }}", "2 4 6")]
        [InlineData("{{ seq 0 1 3 }}", "0 1 2 3")]
        [InlineData("{{ seq 0 3 10 }}", "0 3 6 9")]
        [InlineData("{{ seq 3 3 2 }}", "")]
        [InlineData("{{ seq 3 -3 2 }}", "3")]
        [InlineData("{{ seq }}", "")]
        [InlineData("{{ seq -5 }}", "1 0 -1 -2 -3 -4 -5")]
        [InlineData("{{ seq 0 }}", "1 0")]
        [InlineData("{{ seq 0 1 2 3 }}", "")]
        [InlineData("{{ seq 0 -4 }}", "0 -1 -2 -3 -4")]
        public void NumericFunctionsMatchTheSupportedUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ range $index, $value := until 5 }}{{ $index }}{{ $value }}{{ end }}", "0011223344")]
        [InlineData("{{ range $index, $value := untilStep 0 -10 -2 }}{{ $index }}{{ $value }} {{ end }}", "00 1-2 2-4 3-6 4-8 ")]
        [InlineData("{{ until 5 }}", "[0 1 2 3 4]")]
        [InlineData("{{ untilStep 3 6 2 }}", "[3 5]")]
        [InlineData("{{ max 1 3 2 }}", "3")]
        [InlineData("{{ min 1 3 2 }}", "1")]
        [InlineData("{{ toDecimal \"0755\" }}", "493")]
        [InlineData("{{ toDecimal \"777\" }}", "511")]
        [InlineData("{{ toDecimal \"not-octal\" }}", "0")]
        [InlineData("{{ int true }}", "1")]
        [InlineData("{{ int 102.9 }}", "102")]
        [InlineData("{{ float64 true }}", "1")]
        public void RemainingNumericFunctionsMatchUpstreamContracts(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void RandomFunctionsMeetTheirUpstreamOutputContracts()
        {
            Assert.Matches("^[A-Za-z]+$", Render("{{ randAlpha 16 }}"));
            Assert.Matches("^[A-Za-z0-9]+$", Render("{{ randAlphaNum 16 }}"));
            Assert.Matches("^[0-9]+$", Render("{{ randNumeric 16 }}"));
            Assert.Equal(16, Render("{{ randAscii 16 }}").Length);
            Assert.NotEqual(Render("{{ uuidv4 }}"), Render("{{ uuidv4 }}"));
        }

        [Fact]
        public void AesAndRandomBytesMatchUpstreamVerificationContracts()
        {
            string encrypted = Render("{{ encryptAES \"secretkey\" \"plaintext\" }}");
            string decrypted = Render($"{{{{ decryptAES \"secretkey\" \"{encrypted}\" }}}}");
            string randomBytes = Render("{{ randBytes 12 }}");

            Assert.Equal("plaintext", decrypted);
            Assert.Equal(12, Convert.FromBase64String(randomBytes).Length);
            Assert.Equal(
                string.Empty,
                Render($"{{{{ decryptAES \"secretkey\" \"{Render("{{ encryptAES \"secretkey\" \"\" }}")}\" }}}}"));
        }

        [Fact]
        public void Base64DecodeReturnsGoErrorsAsText()
        {
            Assert.Equal("illegal base64 data at input byte 0", Render("{{ b64dec \"!\" }}"));
        }

        [Fact]
        public void Base32DecodeUsesGoInputRules()
        {
            Assert.Equal("illegal base32 data at input byte 0", Render("{{ b32dec \"mzxq====\" }}"));
            Assert.Equal("foo", Render("{{ b32dec \"MZXW6===\" }}"));
        }

        [Theory]
        [InlineData("{{ base \"foo/bar\" }}", "bar")]
        [InlineData("{{ base \"\" }}", ".")]
        [InlineData("{{ base \"/\" }}", "/")]
        [InlineData("{{ dir \"foo/bar/baz\" }}", "foo/bar")]
        [InlineData("{{ dir \"foo//bar\" }}", "foo")]
        [InlineData("{{ isAbs \"/foo\" }}", "true")]
        [InlineData("{{ isAbs \"foo\" }}", "false")]
        [InlineData("{{ clean \"/foo/../foo/../bar\" }}", "/bar")]
        [InlineData("{{ ext \"/foo/bar/baz.txt\" }}", ".txt")]
        [InlineData("{{ ext \".env\" }}", ".env")]
        [InlineData("{{ osBase \"foo/bar\" }}", "bar")]
        [InlineData("{{ osDir \"foo/bar/baz\" }}", "foo/bar")]
        [InlineData("{{ osIsAbs \"/foo\" }}", "true")]
        [InlineData("{{ osIsAbs \"foo\" }}", "false")]
        [InlineData("{{ osClean \"/foo/../foo/../bar\" }}", "/bar")]
        [InlineData("{{ osExt \"/foo/bar/baz.txt\" }}", ".txt")]
        public void PathFunctionsMatchUpstreamContracts(string source, string expected)
        {
            // The `os*` helpers are the platform-separator family and the Go
            // `base`, `dir`, `clean`, `ext` and `isAbs` family is the slash one, so
            // three cases have a different answer where the native separator is not
            // a slash. The expectation is written from the platform's separator
            // rather than computed from the same `Path` call the helper under test
            // makes: a test that takes its expected value from the implementation's
            // own call cannot fail, because the assertion is then the call compared
            // with itself. Reading a separator *constant* is different — it still
            // fails when the helper reaches for the other separator, which is
            // exactly the difference between the two families being asserted. The
            // remaining cases are the literal above and are the same everywhere.
            bool nativeSeparatorIsSlash = Path.DirectorySeparatorChar == '/';
            expected = source switch
            {
                "{{ osDir \"foo/bar/baz\" }}" => nativeSeparatorIsSlash ? "foo/bar" : "foo\\bar",
                "{{ osIsAbs \"/foo\" }}" => nativeSeparatorIsSlash ? "true" : "false",
                "{{ osClean \"/foo/../foo/../bar\" }}" => nativeSeparatorIsSlash ? "/bar" : "\\bar",
                _ => expected,
            };

            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void EnvironmentFunctionsMatchUpstreamContracts()
        {
            const string name = "NEOTALES_SPRIG_TEST_VALUE";
            string? previous = Environment.GetEnvironmentVariable(name);

            try
            {
                Environment.SetEnvironmentVariable(name, "bar");

                Assert.Equal("bar", Render($"{{{{ env \"{name}\" }}}}"));
                Assert.Equal("Hello bar", Render($"{{{{ expandenv \"Hello ${name}\" }}}}"));
                Assert.Equal("bar", Render($"{{{{ expandenv \"${{{name}}}\" }}}}"));
                Assert.Equal("prefix", Render("{{ expandenv \"prefix${NEOTALES_MISSING-suffix}\" }}"));
                Assert.Equal("prefix", Render("{{ expandenv \"prefix${\" }}"));
                Assert.Equal("price$", Render("{{ expandenv \"price$\" }}"));
            }
            finally
            {
                Environment.SetEnvironmentVariable(name, previous);
            }
        }

        [Theory]
        [InlineData("{{ kindOf \"text\" }}", "string")]
        [InlineData("{{ kindOf true }}", "bool")]
        [InlineData("{{ $value := list \"one\" }}{{ kindOf $value }}", "slice")]
        [InlineData("{{ $value := dict \"one\" \"1\" }}{{ kindOf $value }}", "map")]
        [InlineData("{{ typeOf \"text\" }}", "string")]
        [InlineData("{{ kindIs \"string\" \"text\" }}", "true")]
        [InlineData("{{ $value := dict \"one\" \"1\" }}{{ kindIs \"map\" $value }}", "true")]
        [InlineData("{{ typeIs \"bool\" true }}", "true")]
        [InlineData("{{ $value := list \"one\" }}{{ typeIsLike \"slice\" $value }}", "true")]
        public void ReflectionFunctionsMatchSupportedTemplateValueKinds(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void PrivateKeyGenerationMatchesUpstreamRsaAndUnknownTypeContracts()
        {
            Assert.Contains("BEGIN RSA PRIVATE KEY", Render("{{ genPrivateKey \"\" }}"));
            Assert.Contains("BEGIN RSA PRIVATE KEY", Render("{{ genPrivateKey \"rsa\" }}"));
            Assert.Contains("BEGIN EC PRIVATE KEY", Render("{{ genPrivateKey \"ecdsa\" }}"));
            Assert.Contains("BEGIN PRIVATE KEY", Render("{{ genPrivateKey \"ed25519\" }}"));
            AssertDsaPrivateKeyContract();
            Assert.Equal("Unknown type unsupported", Render("{{ genPrivateKey \"unsupported\" }}"));
        }

        [Theory]
        [InlineData("{{ empty 0 }}", "true")]
        [InlineData("{{ empty 1 }}", "false")]
        [InlineData("{{ kindOf 42 }}", "int")]
        [InlineData("{{ kindOf 4.2 }}", "float64")]
        [InlineData("{{ $value := add 1 2 }}{{ kindOf $value }}", "int")]
        [InlineData("{{ $value := addf 1.0 2.0 }}{{ kindOf $value }}", "float64")]
        [InlineData("{{ 0x10 }}", "16")]
        [InlineData("{{ 0o10 }}", "8")]
        [InlineData("{{ empty 0x0 }}", "true")]
        public void NumericLiteralsRetainTheirSprigValueKind(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("long", "ZedaFaxcZaso9*")]
        [InlineData("maximum", "pf4zS1LjCg&LjhsZ7T2~")]
        [InlineData("medium", "ZedJuz8$")]
        [InlineData("basic", "pIS54PLs")]
        [InlineData("short", "Zed5")]
        [InlineData("pin", "6685")]
        public void DerivedPasswordsMatchUpstreamVectors(string type, string expected)
        {
            Assert.Equal(
                expected,
                Render($"{{{{ derivePassword 1 \"{type}\" \"password\" \"user\" \"example.com\" }}}}"));
        }

        [Fact]
        public void UnknownDerivedPasswordTypesMatchTheUpstreamDiagnosticContract()
        {
            Assert.Equal(
                "cannot find password template unsupported",
                Render("{{ derivePassword 1 \"unsupported\" \"password\" \"user\" \"example.com\" }}"));
        }

        [Fact]
        public void GeneratedCertificateAuthoritiesAreMarkedAsCertificateAuthorities()
        {
            string certificatePem = Render("{{ $ca := genCA \"example.com\" 365 }}{{ $ca.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);

            Assert.Equal("CN=example.com", certificate.Subject);
            Assert.True(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        }

        // The IP addresses in this file are the RFC 5737 documentation addresses,
        // not RFC 1918 private ones. The policy scan refuses a private network
        // address in a tracked file whatever it is used for, and the documentation
        // range is reserved for exactly this: it cannot collide with a real
        // network, so a certificate carrying it is as unreachable as one carrying
        // a documentation domain name.
        [Fact]
        public void SelfSignedCertificatesContainTheirUpstreamSubjectAlternativeNames()
        {
            string certificatePem = Render(
                "{{ $ips := list \"192.0.2.1\" \"192.0.2.2\" }}" +
                "{{ $dns := list \"one.example.com\" \"two.example.com\" }}" +
                "{{ $cert := genSelfSignedCert \"example.com\" $ips $dns 365 }}{{ $cert.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);

            Assert.Equal("CN=example.com", certificate.Subject);
            Assert.False(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Any());
            string alternativeNames = certificate.Extensions
                .OfType<X509Extension>()
                .Single(static extension => extension.Oid?.Value == "2.5.29.17")
                .Format(false);
            Assert.Contains("192.0.2.1", alternativeNames, StringComparison.Ordinal);
            Assert.Contains("192.0.2.2", alternativeNames, StringComparison.Ordinal);
            Assert.Contains("one.example.com", alternativeNames, StringComparison.Ordinal);
            Assert.Contains("two.example.com", alternativeNames, StringComparison.Ordinal);
        }

        [Fact]
        public void SignedCertificatesUseTheRequestedCertificateAuthority()
        {
            string certificatePem = Render(
                "{{ $authority := genCA \"authority.example.com\" 365 }}" +
                "{{ $ips := list \"192.0.2.1\" }}{{ $dns := list \"service.example.com\" }}" +
                "{{ $cert := genSignedCert \"service.example.com\" $ips $dns 365 $authority }}" +
                "{{ $cert.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);

            Assert.Equal("CN=service.example.com", certificate.Subject);
            Assert.Equal("CN=authority.example.com", certificate.Issuer);
            Assert.False(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Any());
        }

        [Fact]
        public void CustomCertificatesAcceptUpstreamBase64PemInputs()
        {
            string certificatePem = Render(
                "{{ $authority := genCA \"authority.example.com\" 365 }}" +
                "{{ $cert := $authority.Cert | b64enc }}{{ $key := $authority.Key | b64enc }}" +
                "{{ $custom := buildCustomCert $cert $key }}{{ $custom.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);

            Assert.Equal("CN=authority.example.com", certificate.Subject);
            Assert.True(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        }

        [Fact]
        public void CertificateAuthoritiesWithKeysRetainTheSuppliedRsaKey()
        {
            string output = Render(
                "{{ $key := genPrivateKey \"rsa\" }}" +
                "{{ $ca := genCAWithKey \"authority.example.com\" 365 $key }}" +
                "{{ $key }}|{{ $ca.Key }}");
            string[] values = output.Split('|');

            Assert.Equal(values[0], values[1]);
        }

        [Fact]
        public void SelfSignedCertificatesWithKeysRetainTheSuppliedRsaKey()
        {
            string output = Render(
                "{{ $key := genPrivateKey \"rsa\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSelfSignedCertWithKey \"service.example.com\" $ips $dns 365 $key }}" +
                "{{ $key }}|{{ $cert.Key }}");
            string[] values = output.Split('|');

            Assert.Equal(values[0], values[1]);
        }

        [Fact]
        public void SignedCertificatesWithKeysRetainTheSuppliedRsaKey()
        {
            string output = Render(
                "{{ $authority := genCA \"authority.example.com\" 365 }}" +
                "{{ $key := genPrivateKey \"rsa\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSignedCertWithKey \"service.example.com\" $ips $dns 365 $authority $key }}" +
                "{{ $key }}|{{ $cert.Key }}");
            string[] values = output.Split('|');

            Assert.Equal(values[0], values[1]);
        }

        [Fact]
        public void EcdsaCertificateHelpersMatchTheUpstreamWithKeyContracts()
        {
            string selfSignedPem = Render(
                "{{ $key := genPrivateKey \"ecdsa\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSelfSignedCertWithKey \"service.example.com\" $ips $dns 365 $key }}" +
                "{{ $cert.Cert }}");
            using var selfSigned = X509Certificate2.CreateFromPem(selfSignedPem);
            Assert.Equal("CN=service.example.com", selfSigned.Subject);
            Assert.NotNull(selfSigned.GetECDsaPublicKey());

            string signedPem = Render(
                "{{ $caKey := genPrivateKey \"ecdsa\" }}" +
                "{{ $ca := genCAWithKey \"authority.example.com\" 365 $caKey }}" +
                "{{ $key := genPrivateKey \"ecdsa\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSignedCertWithKey \"service.example.com\" $ips $dns 365 $ca $key }}" +
                "{{ $cert.Cert }}");
            using var signed = X509Certificate2.CreateFromPem(signedPem);
            Assert.Equal("CN=authority.example.com", signed.Issuer);
            Assert.NotNull(signed.GetECDsaPublicKey());
        }

        [Fact]
        public void Ed25519SelfSignedCertificatesMatchTheUpstreamWithKeyContract()
        {
            string certificatePem = Render(
                "{{ $key := genPrivateKey \"ed25519\" }}{{ $ips := list \"192.0.2.1\" }}" +
                "{{ $dns := list \"service.example.com\" }}" +
                "{{ $cert := genSelfSignedCertWithKey \"service.example.com\" $ips $dns 365 $key }}" +
                "{{ $cert.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);
            Assert.Equal("CN=service.example.com", certificate.Subject);
            string alternativeNames = certificate.Extensions
                .Single(static extension => extension.Oid?.Value == "2.5.29.17")
                .Format(false);
            Assert.Contains("192.0.2.1", alternativeNames, StringComparison.Ordinal);
            Assert.Contains("service.example.com", alternativeNames, StringComparison.Ordinal);
        }

        [Fact]
        public void Ed25519CertificateAuthoritiesMatchTheUpstreamWithKeyContract()
        {
            string certificatePem = Render(
                "{{ $key := genPrivateKey \"ed25519\" }}" +
                "{{ $ca := genCAWithKey \"authority.example.com\" 365 $key }}{{ $ca.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);
            Assert.Equal("CN=authority.example.com", certificate.Subject);
            Assert.True(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        }

        [Fact]
        public void Ed25519SignedCertificatesMatchTheUpstreamWithKeyContract()
        {
            string certificatePem = Render(
                "{{ $caKey := genPrivateKey \"ed25519\" }}" +
                "{{ $ca := genCAWithKey \"authority.example.com\" 365 $caKey }}" +
                "{{ $key := genPrivateKey \"ed25519\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSignedCertWithKey \"service.example.com\" $ips $dns 365 $ca $key }}" +
                "{{ $cert.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);
            Assert.Equal("CN=service.example.com", certificate.Subject);
            Assert.Equal("CN=authority.example.com", certificate.Issuer);
        }

        [Theory]
        [InlineData("rsa", "ecdsa")]
        [InlineData("rsa", "ed25519")]
        [InlineData("ecdsa", "rsa")]
        [InlineData("ecdsa", "ed25519")]
        [InlineData("ed25519", "rsa")]
        [InlineData("ed25519", "ecdsa")]
        public void MixedFastKeyCertificateChainsMatchUpstreamContracts(string authorityAlgorithm, string leafAlgorithm)
        {
            string certificatePem = Render(
                "{{ $caKey := genPrivateKey \"" + authorityAlgorithm + "\" }}" +
                "{{ $ca := genCAWithKey \"authority.example.com\" 365 $caKey }}" +
                "{{ $key := genPrivateKey \"" + leafAlgorithm + "\" }}{{ $ips := list }}{{ $dns := list }}" +
                "{{ $cert := genSignedCertWithKey \"service.example.com\" $ips $dns 365 $ca $key }}" +
                "{{ $cert.Cert }}");
            using var certificate = X509Certificate2.CreateFromPem(certificatePem);
            Assert.Equal("CN=authority.example.com", certificate.Issuer);
        }

        private static string Render(string source)
        {
            return Template.Parse(source).Render(TemplateValue.Map([]), SprigFunctions.CreateRenderOptions());
        }

        private static void AssertDsaPrivateKeyContract()
        {
            try
            {
                Assert.Contains("BEGIN DSA PRIVATE KEY", Render("{{ genPrivateKey \"dsa\" }}"));
            }
            catch (PlatformNotSupportedException)
            {
                Assert.Skip("DSA key generation is not supported on this platform.");
            }
        }
    }
}
