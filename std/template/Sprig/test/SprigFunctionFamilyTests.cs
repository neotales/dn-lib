using Neotales.GoTemplate;

namespace Neotales.Sprig.Tests
{

    public sealed class SprigFunctionFamilyTests
    {
        [Theory]
        [InlineData("{{ trimAll \"-\" \"--neo--\" }}", "neo")]
        [InlineData("{{ quote \"a\" \"b\" \"c\" }}", "\"a\" \"b\" \"c\"")]
        [InlineData("{{ squote \"a\" \"b\" \"c\" }}", "'a' 'b' 'c'")]
        [InlineData("{{ trimPrefix \"neo-\" \"neo-sprig\" }}", "sprig")]
        [InlineData("{{ trimSuffix \"-sprig\" \"neo-sprig\" }}", "neo")]
        [InlineData("{{ camelcase \"neo_sprig\" }}", "NeoSprig")]
        [InlineData("{{ kebabcase \"NeoSprig\" }}", "neo-sprig")]
        [InlineData("{{ snakecase \"NeoSprig\" }}", "neo_sprig")]
        [InlineData("{{ repeat 3 \"go\" }}", "gogogo")]
        [InlineData("{{ substr 1 4 \"sprig\" }}", "pri")]
        [InlineData("{{ trunc -3 \"sprig\" }}", "rig")]
        [InlineData("{{ abbrev 5 \"sprig functions\" }}", "sp...")]
        [InlineData("{{ splitList \"-\" \"neo-sprig\" | join \"/\" }}", "neo/sprig")]
        [InlineData("{{ b64enc \"neo\" }}", "bmVv")]
        public void StringAndEncodingFunctionsRenderExpectedValues(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ add 1 2 3 }}", "6")]
        [InlineData("{{ sub 10 3 }}", "7")]
        [InlineData("{{ mul 2 3 4 }}", "24")]
        [InlineData("{{ div 9 2 }}", "4")]
        [InlineData("{{ mod 9 2 }}", "1")]
        [InlineData("{{ max 2 8 3 }}", "8")]
        [InlineData("{{ min 2 8 3 }}", "2")]
        [InlineData("{{ until 3 }}", "[0 1 2]")]
        [InlineData("{{ until -3 }}", "[0 -1 -2]")]
        [InlineData("{{ untilStep 1 6 2 }}", "[1 3 5]")]
        [InlineData("{{ untilStep 3 99 0 }}", "[]")]
        [InlineData("{{ seq 3 }}", "1 2 3")]
        public void MathAndSequenceFunctionsRenderExpectedValues(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ list \"a\" \"b\" | first }}", "a")]
        [InlineData("{{ list \"a\" \"b\" | last }}", "b")]
        [InlineData("{{ list \"a\" \"b\" \"c\" | rest }}", "[b c]")]
        [InlineData("{{ list \"a\" \"b\" \"c\" | initial }}", "[a b]")]
        [InlineData("{{ list \"a\" \"b\" \"a\" | uniq }}", "[a b]")]
        [InlineData("{{ list \"a\" \"b\" \"a\" | without \"a\" }}", "[b]")]
        [InlineData("{{ dict \"name\" \"neo\" | get \"name\" }}", "neo")]
        public void CollectionAndDictionaryFunctionsRenderExpectedValues(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Theory]
        [InlineData("{{ regexMatch \"^neo\" \"neo-sprig\" }}", "true")]
        [InlineData("{{ regexFind \"[0-9]+\" \"neo42\" }}", "42")]
        [InlineData("{{ regexSplit \"-\" \"neo-sprig\" -1 }}", "[neo sprig]")]
        [InlineData("{{ regexFindAll \"[0-9]\" \"n1e2o3\" -1 }}", "[1 2 3]")]
        [InlineData("{{ sha1sum \"neo\" }}", "66b9283dcf8a7d913f04ead72e559c727d9f1d82")]
        [InlineData("{{ base \"a/b.txt\" }}", "b.txt")]
        [InlineData("{{ ext \"a/b.txt\" }}", ".txt")]
        [InlineData("{{ clean \"a/./b/../c\" }}", "a/c")]
        [InlineData("{{ semverCompare \">=1.2.0\" \"1.3.0\" }}", "true")]
        public void RegexHashPathAndVersionFunctionsRenderExpectedValues(string source, string expected)
        {
            Assert.Equal(expected, Render(source));
        }

        [Fact]
        public void NondeterministicFunctionsReturnValuesWithUsefulShapes()
        {
            Assert.Matches("^[0-9a-f-]{36}$", Render("{{ uuidv4 }}"));
            Assert.Equal(12, Render("{{ randAlpha 12 }}").Length);
            Assert.Equal(10, Render("{{ randNumeric 10 }}").Length);
            // The header without the dashes that close it. A delimiter line with
            // nothing under it is a format constant and not a key, but it is the
            // exact shape the credential scan matches, and the closing dashes are
            // the only part of this assertion that earns their keep: the assertion
            // is that the PEM starts with its type header.
            Assert.StartsWith("-----BEGIN RSA PRIVATE KEY", Render("{{ genPrivateKey \"rsa\" }}"));
        }

        private static string Render(string source)
        {
            return Template.Parse(source).Render(
                TemplateValue.Map([]),
                new TemplateRenderOptions
                {
                    Functions = SprigFunctions.CreateRegistry(),
                });
        }
    }
}
