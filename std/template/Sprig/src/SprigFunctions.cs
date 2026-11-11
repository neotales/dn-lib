using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

using Neotales.Crypto;
using Neotales.Crypto.X509;
using Neotales.GoTemplate;
using Neotales.Versioning;

namespace Neotales.Sprig
{

    /// <summary>
    /// Registers Sprig-compatible helpers for the template value model.
    /// </summary>
    public static class SprigFunctions
    {
        private static readonly Dictionary<string, string[]> passwordTemplates =
            new(StringComparer.Ordinal)
            {
                ["maximum"] = ["anoxxxxxxxxxxxxxxxxx", "axxxxxxxxxxxxxxxxxno"],
                ["long"] =
                [
                    "CvcvnoCvcvCvcv", "CvcvCvcvnoCvcv", "CvcvCvcvCvcvno", "CvccnoCvcvCvcv",
                    "CvccCvcvnoCvcv", "CvccCvcvCvcvno", "CvcvnoCvccCvcv", "CvcvCvccnoCvcv",
                    "CvcvCvccCvcvno", "CvcvnoCvcvCvcc", "CvcvCvcvnoCvcc", "CvcvCvcvCvccno",
                    "CvccnoCvccCvcv", "CvccCvccnoCvcv", "CvccCvccCvcvno", "CvcvnoCvccCvcc",
                    "CvcvCvccnoCvcc", "CvcvCvccCvccno", "CvccnoCvcvCvcc", "CvccCvcvnoCvcc",
                    "CvccCvcvCvccno",
                ],
                ["medium"] = ["CvcnoCvc", "CvcCvcno"],
                ["short"] = ["Cvcn"],
                ["basic"] = ["aaanaaan", "aannaaan", "aaannaaa"],
                ["pin"] = ["nnnn"],
            };

        private static readonly Dictionary<char, string> passwordCharacters =
            new()
            {
                ['V'] = "AEIOU",
                ['C'] = "BCDFGHJKLMNPQRSTVWXYZ",
                ['v'] = "aeiou",
                ['c'] = "bcdfghjklmnpqrstvwxyz",
                ['A'] = "AEIOUBCDFGHJKLMNPQRSTVWXYZ",
                ['a'] = "AEIOUaeiouBCDFGHJKLMNPQRSTVWXYZbcdfghjklmnpqrstvwxyz",
                ['n'] = "0123456789",
                ['o'] = "@&%?,=[]_:-+*$#!'^~;()/.",
                ['x'] = "AEIOUaeiouBCDFGHJKLMNPQRSTVWXYZbcdfghjklmnpqrstvwxyz0123456789!@#$%^&*()",
            };

        private static readonly TemplateFunctionRegistry registry =
            TemplateFunctionRegistry.Empty.WithRange([

                // Defaults and flow control
                F("default", Default),
                F("empty", Empty),
                F("coalesce", Coalesce),
                F("all", All),
                F("any", Any),
                F("ternary", Ternary),
                F("fail", Fail),

                // Strings and string conversions
                F("quote", Quote),
                F("squote", SQuote),
                F("trim", Trim),
                F("trimAll", TrimAll),
                F("trimall", TrimAll),
                F("trimPrefix", TrimPrefix),
                F("trimSuffix", TrimSuffix),
                F("lower", Lower),
                F("upper", Upper),
                F("title", Title),
                F("untitle", Untitle),
                F("nospace", NoSpace),
                F("initials", Initials),
                F("swapcase", SwapCase),
                F("camelcase", CamelCase),
                F("kebabcase", KebabCase),
                F("snakecase", SnakeCase),
                F("contains", Contains),
                F("hasPrefix", HasPrefix),
                F("hasSuffix", HasSuffix),
                F("replace", Replace),
                F("repeat", Repeat),
                F("substr", Substr),
                F("trunc", Trunc),
                F("abbrev", Abbrev),
                F("abbrevboth", AbbrevBoth),
                F("cat", Cat),
                F("indent", Indent),
                F("nindent", NIndent),
                F("wrap", Wrap),
                F("wrapWith", WrapWith),
                F("plural", Plural),
                F("toString", ToString),
                F("atoi", Integer),
                F("int", Integer),
                F("int64", Integer),
                F("float64", Float),
                F("toDecimal", ToDecimal),
                F("splitList", SplitList),
                F("split", Split),
                F("splitn", SplitN),
                F("join", Join),
                F("sortAlpha", SortAlpha),
                F("toStrings", ToStrings),

                // Numbers and sequences
                F("until", Until),
                F("untilStep", UntilStep),
                F("seq", Seq),
                F("add1", Add1),
                F("add", Add),
                F("sub", Subtract),
                F("mul", Multiply),
                F("div", Divide),
                F("mod", Modulo),
                F("max", Max),
                F("min", Min),
                F("biggest", Max),
                F("floor", Floor),
                F("ceil", Ceiling),
                F("round", Round),
                F("add1f", Add1Float),
                F("addf", AddFloat),
                F("subf", SubtractFloat),
                F("mulf", MultiplyFloat),
                F("divf", DivideFloat),
                F("maxf", MaxFloat),
                F("minf", MinFloat),
                F("randInt", RandomInt),

                // Lists, dictionaries, JSON, and reflection
                F("list", List),
                F("tuple", List),
                F("first", First),
                F("last", Last),
                F("rest", Rest),
                F("initial", Initial),
                F("reverse", Reverse),
                F("concat", Concat),
                F("has", Has),
                F("without", Without),
                F("compact", Compact),
                F("uniq", Uniq),
                F("append", Append),
                F("push", Append),
                F("prepend", Prepend),
                F("slice", SliceRange),
                F("chunk", Chunk),
                F("mustSlice", SliceRange),
                F("mustChunk", Chunk),
                F("mustAppend", Append),
                F("mustPush", Append),
                F("mustPrepend", Prepend),
                F("mustFirst", First),
                F("mustLast", Last),
                F("mustRest", Rest),
                F("mustInitial", Initial),
                F("mustReverse", Reverse),
                F("mustUniq", Uniq),
                F("mustWithout", Without),
                F("mustHas", Has),
                F("mustCompact", Compact),
                F("dict", Dict),
                F("get", Get),
                F("set", Set),
                F("unset", Unset),
                F("hasKey", HasKey),
                F("pluck", Pluck),
                F("keys", Keys),
                F("values", Values),
                F("pick", Pick),
                F("omit", Omit),
                F("dig", Dig),
                F("merge", Merge),
                F("mergeOverwrite", MergeOverwrite),
                F("mustMerge", Merge),
                F("mustMergeOverwrite", MergeOverwrite),
                F("toJson", ToJson),
                F("toPrettyJson", ToPrettyJson),
                F("toRawJson", ToRawJson),
                F("fromJson", FromJson),
                F("mustToJson", ToJson),
                F("mustToPrettyJson", ToPrettyJson),
                F("mustToRawJson", ToRawJson),
                F("mustFromJson", MustFromJson),
                F("deepCopy", Copy),
                F("mustDeepCopy", Copy),
                F("deepEqual", DeepEqual),
                F("kindOf", KindOf),
                F("kindIs", KindIs),
                F("typeOf", KindOf),
                F("typeIs", KindIs),
                F("typeIsLike", KindIs),

                // Encoding, cryptography, and regular expressions
                F("sha1sum", HashSha1),
                F("sha256sum", HashSha256),
                F("sha512sum", HashSha512),
                F("adler32sum", Adler32),
                F("b64enc", Base64Encode),
                F("b64dec", Base64Decode),
                F("b32enc", Base32Encode),
                F("b32dec", Base32Decode),
                F("encryptAES", EncryptAes),
                F("decryptAES", DecryptAes),
                F("bcrypt", Bcrypt),
                F("htpasswd", Htpasswd),
                F("derivePassword", DerivePassword),
                F("genPrivateKey", GeneratePrivateKey),
                F("genCA", GenerateCa),
                F("genCAWithKey", GenerateCaWithKey),
                F("genSelfSignedCert", GenerateSelfSignedCertificate),
                F("genSelfSignedCertWithKey", GenerateSelfSignedCertificateWithKey),
                F("genSignedCert", GenerateSignedCertificate),
                F("genSignedCertWithKey", GenerateSignedCertificateWithKey),
                F("buildCustomCert", BuildCustomCert),
                F("regexMatch", RegexMatch),
                F("mustRegexMatch", MustRegexMatch),
                F("regexFind", RegexFind),
                F("mustRegexFind", RegexFind),
                F("regexFindAll", RegexFindAll),
                F("mustRegexFindAll", RegexFindAll),
                F("regexReplaceAll", RegexReplace),
                F("mustRegexReplaceAll", RegexReplace),
                F("regexReplaceAllLiteral", RegexReplaceLiteral),
                F("mustRegexReplaceAllLiteral", RegexReplaceLiteral),
                F("regexSplit", RegexSplit),
                F("mustRegexSplit", RegexSplit),
                F("regexQuoteMeta", RegexQuoteMeta),

                // Dates, versions, paths, URLs, and host integration
                F("now", Now),
                F("date", Date),
                F("dateInZone", DateInZone),
                F("date_in_zone", DateInZone),
                F("htmlDate", HtmlDate),
                F("htmlDateInZone", HtmlDateInZone),
                F("dateModify", DateModify),
                F("date_modify", DateModify),
                F("mustDateModify", MustDateModify),
                F("must_date_modify", MustDateModify),
                F("toDate", ToDate),
                F("mustToDate", MustToDate),
                F("unixEpoch", UnixEpoch),
                F("ago", Ago),
                F("duration", Duration),
                F("durationRound", DurationRound),
                F("semver", SemVer),
                F("semverCompare", SemVerCompare),
                F("base", PathBase),
                F("dir", PathDir),
                F("clean", PathClean),
                F("ext", PathExt),
                F("isAbs", PathIsAbsolute),
                F("osBase", OsPathBase),
                F("osDir", OsPathDir),
                F("osClean", OsPathClean),
                F("osExt", OsPathExt),
                F("osIsAbs", OsPathIsAbsolute),
                F("urlParse", UrlParse),
                F("urlJoin", UrlJoin),
                F("env", EnvironmentValue),
                F("expandenv", ExpandEnvironment),
                F("getHostByName", HostByName),
                F("randAlpha", RandomAlpha),
                F("randAlphaNum", RandomAlphaNumeric),
                F("randAscii", RandomAscii),
                F("randNumeric", RandomNumeric),
                F("randBytes", RandomBytes),
                F("uuidv4", Uuid),
                F("shuffle", Shuffle),
                F("hello", Hello),
            ]);

        /// <summary>Creates an immutable registry of Sprig-compatible helpers.</summary>
        /// <returns>The safe Sprig function registry.</returns>
        public static TemplateFunctionRegistry CreateSafeRegistry() => registry;

        /// <summary>Creates the complete Sprig-compatible registry.</summary>
        /// <returns>The complete Sprig function registry.</returns>
        public static TemplateFunctionRegistry CreateRegistry() => registry;

        /// <summary>
        /// Creates render options for a Go-template-compatible Sprig render.
        /// Missing map and object values evaluate as <c>nil</c>, allowing helpers
        /// such as <c>default</c> and <c>coalesce</c> to handle them.
        /// </summary>
        /// <returns>Render options that treat missing values as nil.</returns>
        public static TemplateRenderOptions CreateRenderOptions() => new()
        {
            Functions = registry,
            MissingValueBehavior = TemplateMissingValueBehavior.Null,
        };

        private static KeyValuePair<string, TemplateFunction> F(string name, TemplateFunction value) =>
            new(name, value);

        // Defaults and flow control
        private static TemplateValue Default(TemplateFunctionInvocation invocation)
        {
            Minimum("default", invocation, 1);
            return invocation.Arguments.Count == 1 || EmptyValue(invocation.Arguments[1])
                ? invocation.Arguments[0]
                : invocation.Arguments[1];
        }

        private static TemplateValue Empty(TemplateFunctionInvocation invocation)
        {
            Count("empty", invocation, 1);
            return TemplateValue.Boolean(EmptyValue(invocation.Arguments[0]));
        }

        private static TemplateValue Coalesce(TemplateFunctionInvocation invocation)
        {
            if (invocation.Arguments.Count == 0)
                return TemplateValue.Null;
            return invocation.Arguments.FirstOrDefault(static value => !EmptyValue(value))
                ?? invocation.Arguments[^1];
        }

        private static TemplateValue All(TemplateFunctionInvocation i) =>
            TemplateValue.Boolean(i.Arguments.All(static x => !EmptyValue(x)));

        private static TemplateValue Any(TemplateFunctionInvocation i) =>
            TemplateValue.Boolean(i.Arguments.Any(static x => !EmptyValue(x)));

        private static TemplateValue Ternary(TemplateFunctionInvocation invocation)
        {
            Count("ternary", invocation, 3);
            return EmptyValue(invocation.Arguments[2])
                ? invocation.Arguments[1]
                : invocation.Arguments[0];
        }

        // Strings and conversions
        private static TemplateValue Quote(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(
                string.Join(
                    " ",
                    invocation.Arguments
                        .Select((value, index) => (value, index))
                        .Where(static argument => !argument.value.IsNull)
                        .Select(argument => QuoteGoString(S(invocation, argument.index)))
                        .Where(static value => value != "\"\"")));
        }

        private static TemplateValue SQuote(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(
                string.Join(
                    " ",
                    invocation.Arguments
                        .Select((value, index) => (value, index))
                        .Where(static argument => !argument.value.IsNull)
                        .Select(argument =>
                            "'"
                            + S(invocation, argument.index).Replace("'", "''", StringComparison.Ordinal)
                            + "'")
                        .Where(static value => value != "''")));
        }

        private static TemplateValue Trim(TemplateFunctionInvocation i) =>
            One("trim", i, static x => x.Trim());

        private static TemplateValue Hello(TemplateFunctionInvocation i)
        {
            Count("hello", i, 0);
            return TemplateValue.String("Hello!");
        }

        private static TemplateValue Wrap(TemplateFunctionInvocation i)
        {
            Count("wrap", i, 2);
            return TemplateValue.String(WrapText(S(i, 1), N(i, 0), "\n"));
        }

        private static TemplateValue WrapWith(TemplateFunctionInvocation i)
        {
            Count("wrapWith", i, 3);
            return TemplateValue.String(WrapText(S(i, 2), N(i, 0), S(i, 1)));
        }

        private static TemplateValue TrimAll(TemplateFunctionInvocation i)
        {
            Count("trimAll", i, 2);
            return TemplateValue.String(S(i, 1).Trim(S(i, 0).ToCharArray()));
        }

        private static TemplateValue TrimPrefix(TemplateFunctionInvocation i) =>
            Affix(
                "trimPrefix",
                i,
                static (x, a) => x.StartsWith(a, StringComparison.Ordinal) ? x[a.Length..] : x);

        private static TemplateValue TrimSuffix(TemplateFunctionInvocation i) =>
            Affix(
                "trimSuffix",
                i,
                static (x, a) => x.EndsWith(a, StringComparison.Ordinal) ? x[..^a.Length] : x);

        private static TemplateValue Lower(TemplateFunctionInvocation i) =>
            One("lower", i, static x => x.ToLowerInvariant());

        private static TemplateValue Upper(TemplateFunctionInvocation i) =>
            One("upper", i, static x => x.ToUpperInvariant());

        private static TemplateValue Title(TemplateFunctionInvocation i) =>
            One("title", i, static x => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x));

        private static TemplateValue Untitle(TemplateFunctionInvocation i) =>
            One("untitle", i, static x => x.ToLowerInvariant());

        private static TemplateValue NoSpace(TemplateFunctionInvocation i) =>
            One("nospace", i, static x => string.Concat(x.Where(static c => !char.IsWhiteSpace(c))));

        private static TemplateValue Initials(TemplateFunctionInvocation i) =>
            One("initials", i, InitialLetters);

        private static TemplateValue SwapCase(TemplateFunctionInvocation i) =>
            One(
                "swapcase",
                i,
                static x =>
                    string.Concat(
                        x.Select(static c =>
                            char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))));

        private static TemplateValue CamelCase(TemplateFunctionInvocation i) =>
            One("camelcase", i, static x => Words(x, string.Empty, true));

        private static TemplateValue KebabCase(TemplateFunctionInvocation i) =>
            One("kebabcase", i, static x => Words(x, "-", false));

        private static TemplateValue SnakeCase(TemplateFunctionInvocation i) =>
            One("snakecase", i, static x => Words(x, "_", false));

        private static TemplateValue Contains(TemplateFunctionInvocation i) =>
            Search("contains", i, static (x, p) => x.Contains(p, StringComparison.Ordinal));

        private static TemplateValue HasPrefix(TemplateFunctionInvocation i) =>
            Search("hasPrefix", i, static (x, p) => x.StartsWith(p, StringComparison.Ordinal));

        private static TemplateValue HasSuffix(TemplateFunctionInvocation i) =>
            Search("hasSuffix", i, static (x, p) => x.EndsWith(p, StringComparison.Ordinal));

        private static TemplateValue Replace(TemplateFunctionInvocation i)
        {
            Count("replace", i, 3);
            return TemplateValue.String(S(i, 2).Replace(S(i, 0), S(i, 1), StringComparison.Ordinal));
        }

        private static TemplateValue Repeat(TemplateFunctionInvocation i)
        {
            Count("repeat", i, 2);
            return TemplateValue.String(string.Concat(Enumerable.Repeat(S(i, 1), N(i, 0))));
        }

        private static TemplateValue Substr(TemplateFunctionInvocation i)
        {
            Count("substr", i, 3);
            string value = S(i, 2);
            int start = N(i, 0);
            int end = N(i, 1);
            if (start < 0)
                return TemplateValue.String(value[..Math.Clamp(end, 0, value.Length)]);
            if (end < 0 || end > value.Length)
                return TemplateValue.String(value[Math.Clamp(start, 0, value.Length)..]);
            return TemplateValue.String(
                value[Math.Clamp(start, 0, value.Length)..Math.Clamp(end, start, value.Length)]);
        }

        private static TemplateValue Trunc(TemplateFunctionInvocation i)
        {
            Count("trunc", i, 2);
            string value = S(i, 1);
            int length = N(i, 0);
            return TemplateValue.String(
                length >= 0
                    ? value[..Math.Min(length, value.Length)]
                    : value[Math.Max(value.Length + length, 0)..]);
        }

        private static TemplateValue Abbrev(TemplateFunctionInvocation i)
        {
            Count("abbrev", i, 2);
            int size = N(i, 0);
            string value = S(i, 1);
            return TemplateValue.String(value.Length <= size || size < 4 ? value : value[..(size - 3)] + "...");
        }

        private static TemplateValue AbbrevBoth(TemplateFunctionInvocation i)
        {
            Count("abbrevboth", i, 3);
            int left = N(i, 0);
            int size = N(i, 1);
            string value = S(i, 2);
            return TemplateValue.String(
                value.Length <= size || size < 4 || (left > 0 && size < 7)
                    ? value
                    : "..."
                        + value
                            .Skip(left)
                            .Take(Math.Max(size - 6, 0))
                            .Aggregate(new StringBuilder(), static (b, c) => b.Append(c))
                            .ToString()
                        + "...");
        }

        private static TemplateValue Cat(TemplateFunctionInvocation i) =>
            TemplateValue.String(
                string.Join(" ", i.Arguments.Where(static x => !x.IsNull).Select(static x => x.Render())));

        private static TemplateValue Indent(TemplateFunctionInvocation i)
        {
            Count("indent", i, 2);
            return TemplateValue.String(
                string.Join("\n", S(i, 1).Split('\n').Select(line => new string(' ', N(i, 0)) + line)));
        }

        private static TemplateValue NIndent(TemplateFunctionInvocation i)
        {
            Count("nindent", i, 2);
            return TemplateValue.String("\n" + Indent(i).Render());
        }

        private static TemplateValue ToString(TemplateFunctionInvocation i)
        {
            Count("toString", i, 1);
            return TemplateValue.String(S(i, 0));
        }

        private static TemplateValue Integer(TemplateFunctionInvocation i)
        {
            Count("int", i, 1);
            return Number(NLong(i, 0));
        }

        private static TemplateValue Float(TemplateFunctionInvocation i)
        {
            Count("float64", i, 1);
            return Number(D(i, 0));
        }

        private static TemplateValue ToDecimal(TemplateFunctionInvocation i)
        {
            Count("toDecimal", i, 1);
            return Number(
                long.TryParse(S(i, 0), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value)
                    ? Convert.ToInt64(value.ToString(CultureInfo.InvariantCulture), 8)
                    : 0);
        }

        private static TemplateValue Plural(TemplateFunctionInvocation i)
        {
            Count("plural", i, 3);
            return TemplateValue.String(N(i, 2) == 1 ? S(i, 0) : S(i, 1));
        }

        private static TemplateValue SplitList(TemplateFunctionInvocation i)
        {
            Count("splitList", i, 2);
            return TemplateValue.ListStrings(S(i, 1).Split(S(i, 0), StringSplitOptions.None));
        }

        private static TemplateValue Split(TemplateFunctionInvocation i) =>
            SplitMap("split", i, int.MaxValue);

        private static TemplateValue SplitN(TemplateFunctionInvocation i)
        {
            Count("splitn", i, 3);
            return SplitMap(S(i, 0), S(i, 2), N(i, 1));
        }

        private static TemplateValue SplitMap(string separator, string value, int count) =>
            TemplateValue.Map(
                value
                    .Split(separator, count, StringSplitOptions.None)
                    .Select(
                        static (x, n) =>
                            new KeyValuePair<string, TemplateValue>("_" + n.ToString(CultureInfo.InvariantCulture), TemplateValue.String(x))));

        private static TemplateValue SplitMap(string name, TemplateFunctionInvocation i, int count)
        {
            Count(name, i, 2);
            return SplitMap(S(i, 0), S(i, 1), count);
        }

        private static TemplateValue Join(TemplateFunctionInvocation i)
        {
            Count("join", i, 2);
            if (!i.Arguments[1].TryGetList(out IReadOnlyList<TemplateValue>? values))
            {
                return TemplateValue.String(i.Arguments[1].IsNull ? string.Empty : S(i, 1));
            }

            return TemplateValue.String(
                string.Join(
                    S(i, 0),
                    values
                        .Where(static x => !x.IsNull)
                        .Select(static x => x.Render())));
        }

        private static TemplateValue SortAlpha(TemplateFunctionInvocation i)
        {
            Count("sortAlpha", i, 1);
            if (!i.Arguments[0].TryGetList(out IReadOnlyList<TemplateValue>? values))
                return TemplateValue.ListStrings([S(i, 0)]);

            return TemplateValue.List(
                values.OrderBy(static x => x.Render(), StringComparer.Ordinal));
        }

        private static TemplateValue ToStrings(TemplateFunctionInvocation i)
        {
            Count("toStrings", i, 1);
            if (!i.Arguments[0].TryGetList(out IReadOnlyList<TemplateValue>? values))
            {
                return i.Arguments[0].IsNull
                    ? TemplateValue.List([])
                    : TemplateValue.ListStrings([S(i, 0)]);
            }

            return TemplateValue.ListStrings(
                values
                    .Where(static x => !x.IsNull)
                    .Select(static x => x.Render()));
        }

        // Lists
        private static TemplateValue List(TemplateFunctionInvocation i) =>
            TemplateValue.List(i.Arguments);

        private static TemplateValue First(TemplateFunctionInvocation i) =>
            End("first", i, static x => x[0]);

        private static TemplateValue Last(TemplateFunctionInvocation i) =>
            End("last", i, static x => x[^1]);

        private static TemplateValue Rest(TemplateFunctionInvocation i) =>
            Slice("rest", i, static x => x.Skip(1));

        private static TemplateValue Initial(TemplateFunctionInvocation i) =>
            Slice("initial", i, static x => x.Take(Math.Max(0, x.Count - 1)));

        private static TemplateValue Reverse(TemplateFunctionInvocation i) =>
            Slice("reverse", i, static x => x.Reverse());

        private static TemplateValue Concat(TemplateFunctionInvocation i)
        {
            Minimum("concat", i, 1);
            return TemplateValue.List(i.Arguments.SelectMany(x => L("concat", x)));
        }

        private static TemplateValue Has(TemplateFunctionInvocation i)
        {
            Count("has", i, 2);
            if (i.Arguments[1].IsNull)
                return TemplateValue.Boolean(false);
            return TemplateValue.Boolean(L("has", i.Arguments[1]).Any(x => Equal(x, i.Arguments[0])));
        }

        private static TemplateValue Without(TemplateFunctionInvocation i)
        {
            (IReadOnlyList<TemplateValue> list, TemplateValue[] others) = ListWithOthers("without", i);
            return TemplateValue.List(list.Where(x => !others.Any(y => Equal(x, y))));
        }

        private static TemplateValue Compact(TemplateFunctionInvocation i) =>
            Slice("compact", i, static x => x.Where(static y => !EmptyValue(y)));

        private static TemplateValue Uniq(TemplateFunctionInvocation i)
        {
            Count("uniq", i, 1);
            var output = new List<TemplateValue>();
            foreach (TemplateValue x in L("uniq", i.Arguments[0]))
            {
                if (!output.Any(y => Equal(x, y)))
                    output.Add(x);
            }

            return TemplateValue.List(output);
        }

        private static TemplateValue Append(TemplateFunctionInvocation i)
        {
            Count("append", i, 2);
            return TemplateValue.List(L("append", i.Arguments[0]).Append(i.Arguments[1]));
        }

        private static TemplateValue Prepend(TemplateFunctionInvocation i)
        {
            Count("prepend", i, 2);
            return TemplateValue.List(new[] { i.Arguments[1] }.Concat(L("prepend", i.Arguments[0])));
        }

        // Dictionaries, JSON, and reflection
        private static TemplateValue Dict(TemplateFunctionInvocation i)
        {
            var entries = new SortedDictionary<string, TemplateValue>(StringComparer.Ordinal);
            for (int index = 0; index < i.Arguments.Count; index += 2)
            {
                entries[S(i, index)] = index + 1 < i.Arguments.Count
                    ? i.Arguments[index + 1]
                    : TemplateValue.String(string.Empty);
            }

            return TemplateValue.Map(entries);
        }

        private static TemplateValue Get(TemplateFunctionInvocation i)
        {
            (IReadOnlyDictionary<string, TemplateValue> map, string key) = MapKey("get", i);
            return map.TryGetValue(key, out TemplateValue? value)
                ? value
                : TemplateValue.String(string.Empty);
        }

        private static TemplateValue HasKey(TemplateFunctionInvocation i)
        {
            (IReadOnlyDictionary<string, TemplateValue> map, string key) = MapKey("hasKey", i);
            return TemplateValue.Boolean(map.ContainsKey(key));
        }

        private static TemplateValue Pluck(TemplateFunctionInvocation i)
        {
            Minimum("pluck", i, 2);
            string key = S(i, 0);
            return TemplateValue.List(
                i.Arguments.Skip(1)
                    .Select(x => M("pluck", x))
                    .Where(x => x.ContainsKey(key))
                    .Select(x => x[key]));
        }

        private static TemplateValue Keys(TemplateFunctionInvocation i)
        {
            Minimum("keys", i, 1);
            return TemplateValue.ListStrings(
                i.Arguments.SelectMany(x => M("keys", x).Keys)
                    .OrderBy(static x => x, StringComparer.Ordinal));
        }

        private static TemplateValue Values(TemplateFunctionInvocation i)
        {
            Count("values", i, 1);
            return TemplateValue.List(
                M("values", i.Arguments[0])
                    .OrderBy(static x => x.Key, StringComparer.Ordinal)
                    .Select(static x => x.Value));
        }

        private static TemplateValue Pick(TemplateFunctionInvocation i) =>
            MapSelection("pick", i, true);

        private static TemplateValue Omit(TemplateFunctionInvocation i) =>
            MapSelection("omit", i, false);

        private static TemplateValue Dig(TemplateFunctionInvocation i)
        {
            Minimum("dig", i, 3);
            IReadOnlyDictionary<string, TemplateValue> map = M("dig", i.Arguments[^1]);
            TemplateValue fallback = i.Arguments[^2];
            foreach (TemplateValue key in i.Arguments.Skip(0).Take(i.Arguments.Count - 2))
            {
                if (!map.TryGetValue(key.Render(), out TemplateValue? value))
                    return fallback;
                if (value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? next))
                    map = next;
                else if (key != i.Arguments[i.Arguments.Count - 3])
                    return fallback;
                else
                    return value;
            }

            return fallback;
        }

        private static TemplateValue Copy(TemplateFunctionInvocation i)
        {
            Count("deepCopy", i, 1);
            return DeepCopy(i.Arguments[0]);
        }

        private static TemplateValue DeepEqual(TemplateFunctionInvocation i)
        {
            Count("deepEqual", i, 2);
            return TemplateValue.Boolean(Equal(i.Arguments[0], i.Arguments[1]));
        }

        private static TemplateValue KindOf(TemplateFunctionInvocation i)
        {
            Count("kindOf", i, 1);
            return TemplateValue.String(Kind(i.Arguments[0]));
        }

        private static TemplateValue KindIs(TemplateFunctionInvocation i)
        {
            Count("kindIs", i, 2);
            return TemplateValue.Boolean(
                string.Equals(S(i, 0), Kind(i.Arguments[1]), StringComparison.Ordinal));
        }

        private static TemplateValue ToJson(TemplateFunctionInvocation i)
        {
            Count("toJson", i, 1);
            return TemplateValue.String(SerializeJson(i.Arguments[0], indented: false));
        }

        private static TemplateValue ToPrettyJson(TemplateFunctionInvocation i)
        {
            Count("toPrettyJson", i, 1);
            return TemplateValue.String(SerializeJson(i.Arguments[0], indented: true));
        }

        private static TemplateValue ToRawJson(TemplateFunctionInvocation i)
        {
            Count("toRawJson", i, 1);
            return TemplateValue.String(SerializeJson(i.Arguments[0], indented: false, raw: true));
        }

        private static TemplateValue FromJson(TemplateFunctionInvocation i)
        {
            Count("fromJson", i, 1);
            try
            {
                using JsonDocument doc = JsonDocument.Parse(S(i, 0));
                return TemplateValue.FromJsonElement(doc.RootElement);
            }
            catch (JsonException)
            {
                return TemplateValue.String(string.Empty);
            }
        }

        private static TemplateValue MustFromJson(TemplateFunctionInvocation i)
        {
            Count("mustFromJson", i, 1);
            try
            {
                using JsonDocument doc = JsonDocument.Parse(S(i, 0));
                return TemplateValue.FromJsonElement(doc.RootElement);
            }
            catch (JsonException)
            {
                throw Bad("mustFromJson", "valid JSON");
            }
        }

        // Numbers and sequences
        private static TemplateValue Until(TemplateFunctionInvocation i)
        {
            Count("until", i, 1);
            int stop = N(i, 0);
            return Numbers(0, stop, stop < 0 ? -1 : 1);
        }

        private static TemplateValue UntilStep(TemplateFunctionInvocation i)
        {
            Count("untilStep", i, 3);
            int step = N(i, 2);
            return step == 0
                ? TemplateValue.List([])
                : Numbers(N(i, 0), N(i, 1), step);
        }

        private static TemplateValue Seq(TemplateFunctionInvocation i)
        {
            if (i.Arguments.Count is 0 or > 3)
                return TemplateValue.String(string.Empty);

            int start = i.Arguments.Count == 1 ? 1 : N(i, 0);
            int end = i.Arguments.Count == 1 ? N(i, 0) : N(i, i.Arguments.Count - 1);
            int step = i.Arguments.Count == 3 ? N(i, 1) : start <= end ? 1 : -1;
            if (step == 0 || (end > start && step < 0) || (end < start && step > 0))
                return TemplateValue.String(string.Empty);

            var values = new List<string>();
            for (
                long value = start;
                step > 0 ? value <= end : value >= end;
                value += step)
            {
                values.Add(value.ToString(CultureInfo.InvariantCulture));
            }

            return TemplateValue.String(string.Join(" ", values));
        }

        private static TemplateValue Add1(TemplateFunctionInvocation i)
        {
            Count("add1", i, 1);
            return Number(NLong(i, 0) + 1);
        }

        private static TemplateValue Add(TemplateFunctionInvocation i) =>
            Number(i.Arguments.Select((_, n) => NLong(i, n)).Sum());

        private static TemplateValue Subtract(TemplateFunctionInvocation i)
        {
            Count("sub", i, 2);
            return Number(NLong(i, 0) - NLong(i, 1));
        }

        private static TemplateValue Multiply(TemplateFunctionInvocation i)
        {
            Minimum("mul", i, 1);
            long result = 1;
            foreach (long value in i.Arguments.Select((_, n) => NLong(i, n)))
                result *= value;
            return Number(result);
        }

        private static TemplateValue Divide(TemplateFunctionInvocation i)
        {
            Count("div", i, 2);
            return Number(NLong(i, 0) / NLong(i, 1));
        }

        private static TemplateValue Modulo(TemplateFunctionInvocation i)
        {
            Count("mod", i, 2);
            return Number(NLong(i, 0) % NLong(i, 1));
        }

        private static TemplateValue Max(TemplateFunctionInvocation i)
        {
            Minimum("max", i, 1);
            return Number(i.Arguments.Select((_, n) => NLong(i, n)).Max());
        }

        private static TemplateValue Min(TemplateFunctionInvocation i)
        {
            Minimum("min", i, 1);
            return Number(i.Arguments.Select((_, n) => NLong(i, n)).Min());
        }

        private static TemplateValue Floor(TemplateFunctionInvocation i)
        {
            Count("floor", i, 1);
            return Number((long)Math.Floor(D(i, 0)));
        }

        private static TemplateValue Ceiling(TemplateFunctionInvocation i)
        {
            Count("ceil", i, 1);
            return Number((long)Math.Ceiling(D(i, 0)));
        }

        private static TemplateValue Round(TemplateFunctionInvocation i)
        {
            if (i.Arguments.Count is < 2 or > 3)
                throw Bad("round", "2 or 3 arguments");
            decimal power = Pow10(N(i, 1));
            decimal scaled = D(i, 0) * power;
            decimal fraction = scaled - decimal.Floor(scaled);
            decimal threshold = i.Arguments.Count == 3 ? D(i, 2) : 0.5m;
            return Number((fraction >= threshold ? decimal.Ceiling(scaled) : decimal.Floor(scaled)) / power);
        }

        private static TemplateValue Add1Float(TemplateFunctionInvocation i)
        {
            Count("add1f", i, 1);
            return Number(D(i, 0) + 1);
        }

        private static TemplateValue AddFloat(TemplateFunctionInvocation i) =>
            Number(i.Arguments.Select((_, n) => D(i, n)).Sum());

        private static TemplateValue SubtractFloat(TemplateFunctionInvocation i)
        {
            Minimum("subf", i, 2);
            decimal result = D(i, 0);
            for (int n = 1; n < i.Arguments.Count; n++)
                result -= D(i, n);
            return Number(result);
        }

        private static TemplateValue MultiplyFloat(TemplateFunctionInvocation i)
        {
            Minimum("mulf", i, 1);
            decimal result = 1;
            foreach (decimal value in i.Arguments.Select((_, n) => D(i, n)))
                result *= value;
            return Number(result);
        }

        private static TemplateValue DivideFloat(TemplateFunctionInvocation i)
        {
            Minimum("divf", i, 2);
            decimal result = D(i, 0);
            for (int n = 1; n < i.Arguments.Count; n++)
                result /= D(i, n);
            return Number(result);
        }

        private static TemplateValue MaxFloat(TemplateFunctionInvocation i)
        {
            Minimum("maxf", i, 1);
            return Number(i.Arguments.Select((_, n) => D(i, n)).Max());
        }

        private static TemplateValue MinFloat(TemplateFunctionInvocation i)
        {
            Minimum("minf", i, 1);
            return Number(i.Arguments.Select((_, n) => D(i, n)).Min());
        }

        private static TemplateValue RandomInt(TemplateFunctionInvocation i)
        {
            Count("randInt", i, 2);
            return Number(RandomNumberGenerator.GetInt32(N(i, 0), N(i, 1)));
        }

        private static TemplateValue SliceRange(TemplateFunctionInvocation i)
        {
            if (i.Arguments.Count is < 1 or > 3)
                throw Bad("slice", "between 1 and 3 arguments");
            IReadOnlyList<TemplateValue> values = L("slice", i.Arguments[0]);
            int start = i.Arguments.Count == 1 ? 0 : Math.Clamp(N(i, 1), 0, values.Count);
            int end = i.Arguments.Count == 3 ? Math.Clamp(N(i, 2), start, values.Count) : values.Count;
            return TemplateValue.List(values.Skip(start).Take(end - start));
        }

        private static TemplateValue Chunk(TemplateFunctionInvocation i)
        {
            Count("chunk", i, 2);
            int size = N(i, 0);
            if (size < 1)
                throw Bad("chunk", "a positive chunk size");
            return TemplateValue.List(
                L("chunk", i.Arguments[1]).Chunk(size).Select(TemplateValue.List));
        }

        // Encoding, cryptography, and regular expressions
        private static TemplateValue HashSha1(TemplateFunctionInvocation i) =>
            Hash("sha1sum", i, SHA1.HashData);

        private static TemplateValue HashSha256(TemplateFunctionInvocation i) =>
            Hash("sha256sum", i, SHA256.HashData);

        private static TemplateValue HashSha512(TemplateFunctionInvocation i) =>
            Hash("sha512sum", i, SHA512.HashData);

        private static TemplateValue Adler32(TemplateFunctionInvocation i)
        {
            Count("adler32sum", i, 1);
            uint a = 1,
                b = 0;
            foreach (byte value in Encoding.UTF8.GetBytes(S(i, 0)))
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            return TemplateValue.String(((b << 16) | a).ToString(CultureInfo.InvariantCulture));
        }

        private static TemplateValue Base64Encode(TemplateFunctionInvocation i)
        {
            Count("b64enc", i, 1);
            return TemplateValue.String(Convert.ToBase64String(Encoding.UTF8.GetBytes(S(i, 0))));
        }

        private static TemplateValue Base64Decode(TemplateFunctionInvocation i)
        {
            Count("b64dec", i, 1);
            string value = S(i, 0);
            int invalidOffset = GoBase64InvalidOffset(value);
            if (invalidOffset >= 0)
                return TemplateValue.String($"illegal base64 data at input byte {invalidOffset}");

            try
            {
                string normalized = value.Replace("\r", string.Empty).Replace("\n", string.Empty);
                return TemplateValue.String(Encoding.UTF8.GetString(Convert.FromBase64String(normalized)));
            }
            catch (FormatException)
            {
                return TemplateValue.String(
                    $"illegal base64 data at input byte {GoBase64PaddingOffset(value)}");
            }
        }

        private static TemplateValue Base32Encode(TemplateFunctionInvocation i)
        {
            Count("b32enc", i, 1);
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            byte[] bytes = Encoding.UTF8.GetBytes(S(i, 0));
            var output = new StringBuilder();
            int bits = 0,
                buffer = 0;
            foreach (byte value in bytes)
            {
                buffer = (buffer << 8) | value;
                bits += 8;
                while (bits >= 5)
                {
                    output.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }

            if (bits > 0)
                output.Append(alphabet[(buffer << (5 - bits)) & 31]);
            while (output.Length % 8 != 0)
                output.Append('=');
            return TemplateValue.String(output.ToString());
        }

        private static TemplateValue Base32Decode(TemplateFunctionInvocation i)
        {
            Count("b32dec", i, 1);
            string original = S(i, 0);
            int invalidOffset = GoBase32InvalidOffset(original);
            if (invalidOffset >= 0)
                return TemplateValue.String($"illegal base32 data at input byte {invalidOffset}");

            string source = original.Replace("\r", string.Empty).Replace("\n", string.Empty);
            int padding = source.IndexOf('=');
            int dataLength = padding < 0 ? source.Length : padding;
            int paddingLength = padding < 0 ? 0 : source.Length - padding;
            if (source.Length % 8 != 0 ||
                (padding >= 0 &&
                (source[padding..].Any(static character => character != '=') ||
                    !IsValidGoBase32Padding(dataLength % 8, paddingLength))))
            {
                return TemplateValue.String(
                    $"illegal base32 data at input byte {GoBase32PaddingOffset(original, source, padding)}");
            }

            source = source[..dataLength];
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var bytes = new List<byte>();
            int bits = 0,
                buffer = 0;
            foreach (char character in source)
            {
                int value = alphabet.IndexOf(character, StringComparison.Ordinal);
                if (value < 0)
                    throw Bad("b32dec", "valid base32 input");
                buffer = (buffer << 5) | value;
                bits += 5;
                if (bits >= 8)
                {
                    bytes.Add((byte)(buffer >> (bits - 8)));
                    bits -= 8;
                }
            }

            return TemplateValue.String(Encoding.UTF8.GetString([.. bytes]));
        }

        private static TemplateValue EncryptAes(TemplateFunctionInvocation i)
        {
            Count("encryptAES", i, 2);
            byte[]? key = null;
            byte[]? plain = null;
            try
            {
                key = SprigAesKey(S(i, 0));
                plain = Encoding.UTF8.GetBytes(S(i, 1));
                byte[] iv = RandomNumberGenerator.GetBytes(16);
                using Aes aes = Aes.Create();
                aes.Key = key;
                aes.IV = iv;
                using ICryptoTransform transform = aes.CreateEncryptor();
                byte[] cipher = transform.TransformFinalBlock(plain, 0, plain.Length);
                return TemplateValue.String(Convert.ToBase64String(iv.Concat(cipher).ToArray()));
            }
            finally
            {
                if (key is not null)
                    CryptographicOperations.ZeroMemory(key);
                if (plain is not null)
                    CryptographicOperations.ZeroMemory(plain);
            }
        }

        private static TemplateValue DecryptAes(TemplateFunctionInvocation i)
        {
            Count("decryptAES", i, 2);
            byte[] data = Convert.FromBase64String(S(i, 1));
            if (data.Length < 16)
            {
                throw new ArgumentException("decryptAES ciphertext is truncated.");
            }

            byte[]? key = null;
            try
            {
                key = SprigAesKey(S(i, 0));
                using Aes aes = Aes.Create();
                aes.Key = key;
                aes.IV = data[..16];
                using ICryptoTransform transform = aes.CreateDecryptor();
                byte[] plain = transform.TransformFinalBlock(data, 16, data.Length - 16);
                try
                {
                    return TemplateValue.String(Encoding.UTF8.GetString(plain));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plain);
                }
            }
            finally
            {
                if (key is not null)
                    CryptographicOperations.ZeroMemory(key);
            }
        }

        /// <summary>
        /// Matches Go Sprig: UTF-8 password zero-padded or truncated to 32 bytes.
        /// </summary>
        private static byte[] SprigAesKey(string password)
        {
            byte[] raw = Encoding.UTF8.GetBytes(password);
            var key = new byte[32];
            raw.AsSpan(0, Math.Min(32, raw.Length)).CopyTo(key);
            CryptographicOperations.ZeroMemory(raw);
            return key;
        }

        private static TemplateValue RegexMatch(TemplateFunctionInvocation i)
        {
            Count("regexMatch", i, 2);
            try
            {
                return TemplateValue.Boolean(Rx(S(i, 0)).IsMatch(S(i, 1)));
            }
            catch (ArgumentException)
            {
                return TemplateValue.Boolean(false);
            }
        }

        private static TemplateValue MustRegexMatch(TemplateFunctionInvocation i)
        {
            Count("mustRegexMatch", i, 2);
            return TemplateValue.Boolean(Rx(S(i, 0)).IsMatch(S(i, 1)));
        }

        private static TemplateValue RegexFind(TemplateFunctionInvocation i)
        {
            Count("regexFind", i, 2);
            return TemplateValue.String(Rx(S(i, 0)).Match(S(i, 1)).Value);
        }

        private static TemplateValue RegexFindAll(TemplateFunctionInvocation i)
        {
            Count("regexFindAll", i, 3);
            int count = N(i, 2);

            return TemplateValue.ListStrings(
                (count < 0
                    ? Rx(S(i, 0)).Matches(S(i, 1)).AsEnumerable()
                    : Rx(S(i, 0)).Matches(S(i, 1)).Take(count))
                .Select(static x => x.Value));
        }

        private static TemplateValue RegexReplace(TemplateFunctionInvocation i)
        {
            Count("regexReplaceAll", i, 3);
            string replacement = S(i, 1);
            return TemplateValue.String(
                Rx(S(i, 0)).Replace(S(i, 2), match => ExpandGoRegexReplacement(match, replacement)));
        }

        private static TemplateValue RegexReplaceLiteral(TemplateFunctionInvocation i)
        {
            Count("regexReplaceAllLiteral", i, 3);
            return TemplateValue.String(Rx(S(i, 0)).Replace(S(i, 2), _ => S(i, 1)));
        }

        private static TemplateValue RegexSplit(TemplateFunctionInvocation i)
        {
            Count("regexSplit", i, 3);
            int count = N(i, 2);

            if (count == 0)
                return TemplateValue.List([]);

            return TemplateValue.ListStrings(
                Rx(S(i, 0)).Split(S(i, 1), count < 0 ? 0 : count));
        }

        private static TemplateValue RegexQuoteMeta(TemplateFunctionInvocation i) =>
            One("regexQuoteMeta", i, QuoteGoRegexMeta);

        // Paths and URLs
        private static TemplateValue PathBase(TemplateFunctionInvocation i) =>
            One("base", i, PathBaseGo);

        private static TemplateValue PathDir(TemplateFunctionInvocation i) =>
            One("dir", i, PathDirGo);

        private static TemplateValue PathClean(TemplateFunctionInvocation i) =>
            One("clean", i, CleanSlashPath);

        private static TemplateValue PathExt(TemplateFunctionInvocation i) =>
            One(
                "ext",
                i,
                static x =>
                {
                    string name = x.Split('/').Last();
                    int n = name.LastIndexOf('.', StringComparison.Ordinal);
                    return n < 0 ? string.Empty : name[n..];
                });

        private static TemplateValue PathIsAbsolute(TemplateFunctionInvocation i) =>
            OneBoolean("isAbs", i, static x => x.StartsWith('/', StringComparison.Ordinal));

        private static TemplateValue OsPathBase(TemplateFunctionInvocation i) =>
            One("osBase", i, Path.GetFileName);

        private static TemplateValue OsPathDir(TemplateFunctionInvocation i) =>
            One("osDir", i, static x => Path.GetDirectoryName(x) ?? string.Empty);

        private static TemplateValue OsPathClean(TemplateFunctionInvocation i) =>
            One("osClean", i, CleanOsPath);

        private static TemplateValue OsPathExt(TemplateFunctionInvocation i) =>
            One("osExt", i, Path.GetExtension);

        private static TemplateValue OsPathIsAbsolute(TemplateFunctionInvocation i) =>
            OneBoolean("osIsAbs", i, Path.IsPathFullyQualified);

        private static TemplateValue UrlParse(TemplateFunctionInvocation i)
        {
            Count("urlParse", i, 1);
            string value = S(i, 0);
            Uri uri = new(value, UriKind.RelativeOrAbsolute);
            int schemeEnd = value.IndexOf(':');
            bool hasOpaquePath = uri.IsAbsoluteUri
                && schemeEnd >= 0
                && !value[(schemeEnd + 1)..].StartsWith('/', StringComparison.Ordinal);
            return TemplateValue.Map([
                new("scheme", TemplateValue.String(uri.IsAbsoluteUri ? uri.Scheme : string.Empty)),
                new("host", TemplateValue.String(uri.IsAbsoluteUri ? uri.Authority : string.Empty)),
                new("hostname", TemplateValue.String(uri.IsAbsoluteUri ? uri.Host : string.Empty)),
                new(
                    "path",
                    TemplateValue.String(
                        hasOpaquePath
                            ? string.Empty
                            : Uri.UnescapeDataString(
                                uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString))),
                new(
                    "query",
                    TemplateValue.String(uri.IsAbsoluteUri ? uri.Query.TrimStart('?') : string.Empty)),
                new(
                    "fragment",
                    TemplateValue.String(uri.IsAbsoluteUri ? uri.Fragment.TrimStart('#') : string.Empty)),
                new("opaque", TemplateValue.String(hasOpaquePath ? value[(schemeEnd + 1)..] : string.Empty)),
                new("userinfo", TemplateValue.String(uri.IsAbsoluteUri ? uri.UserInfo : string.Empty)),
            ]);
        }

        private static TemplateValue UrlJoin(TemplateFunctionInvocation i)
        {
            Count("urlJoin", i, 1);
            IReadOnlyDictionary<string, TemplateValue> values = M("urlJoin", i.Arguments[0]);
            string scheme = GetText(values, "scheme");
            string opaque = GetText(values, "opaque");
            string host = GetText(values, "host");
            string userInfo = GetText(values, "userinfo");
            string path = GetText(values, "path");
            string query = GetText(values, "query");
            string fragment = GetText(values, "fragment");
            string prefix = string.IsNullOrEmpty(scheme)
                ? string.Empty
                : string.IsNullOrEmpty(opaque) ? scheme + "://" : scheme + ":";
            return TemplateValue.String(
                prefix
                    + opaque
                    + (!string.IsNullOrEmpty(opaque) || string.IsNullOrEmpty(userInfo)
                        ? string.Empty
                        : userInfo + "@")
                    + (string.IsNullOrEmpty(opaque) ? host + EscapeUrlPath(path) : string.Empty)
                    + (string.IsNullOrEmpty(query) ? string.Empty : "?" + query)
                    + (string.IsNullOrEmpty(fragment) ? string.Empty : "#" + fragment));
        }

        // Host integration and random values
        private static TemplateValue EnvironmentValue(TemplateFunctionInvocation i) =>
            One("env", i, static value => Environment.GetEnvironmentVariable(value) ?? string.Empty);

        private static TemplateValue ExpandEnvironment(TemplateFunctionInvocation i) =>
            One("expandenv", i, ExpandGoEnvironment);

        private static TemplateValue HostByName(TemplateFunctionInvocation i)
        {
            Count("getHostByName", i, 1);
            return TemplateValue.String(
                Dns.GetHostAddresses(S(i, 0)).FirstOrDefault()?.ToString() ?? string.Empty);
        }

        private static TemplateValue RandomAlpha(TemplateFunctionInvocation i) =>
            RandomText("randAlpha", i, "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

        private static TemplateValue RandomAlphaNumeric(TemplateFunctionInvocation i) =>
            RandomText("randAlphaNum", i, "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789");

        private static TemplateValue RandomAscii(TemplateFunctionInvocation i) =>
            RandomText("randAscii", i, string.Concat(Enumerable.Range(33, 94).Select(static n => (char)n)));

        private static TemplateValue RandomNumeric(TemplateFunctionInvocation i) =>
            RandomText("randNumeric", i, "0123456789");

        private static TemplateValue RandomBytes(TemplateFunctionInvocation i)
        {
            Count("randBytes", i, 1);
            return TemplateValue.String(
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(N(i, 0))));
        }

        private static int GoBase64InvalidOffset(string value)
        {
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (character is '\r' or '\n' || character is '=' or >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/')
                    continue;

                return Encoding.UTF8.GetByteCount(value[..index]);
            }

            return -1;
        }

        private static int GoBase32InvalidOffset(string value)
        {
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (character is '\r' or '\n' or '=' or >= 'A' and <= 'Z' or >= '2' and <= '7')
                    continue;

                return Encoding.UTF8.GetByteCount(value[..index]);
            }

            return -1;
        }

        private static bool IsValidGoBase32Padding(int dataRemainder, int paddingLength) =>
            (dataRemainder, paddingLength) is (0, 0) or (2, 6) or (4, 4) or (5, 3) or (7, 1);

        private static int GoBase32PaddingOffset(string original, string source, int padding)
        {
            int normalizedIndex = padding >= 0 ? padding : source.Length - (source.Length % 8);
            int normalized = 0;
            for (int index = 0; index < original.Length; index++)
            {
                if (original[index] is '\r' or '\n')
                    continue;
                if (normalized == normalizedIndex)
                    return Encoding.UTF8.GetByteCount(original[..index]);
                normalized++;
            }

            return Encoding.UTF8.GetByteCount(original);
        }

        private static int GoBase64PaddingOffset(string value)
        {
            var sourceOffsets = new List<int>(value.Length);
            var source = new StringBuilder(value.Length);
            for (int index = 0; index < value.Length; index++)
            {
                if (value[index] is '\r' or '\n')
                    continue;

                sourceOffsets.Add(Encoding.UTF8.GetByteCount(value[..index]));
                source.Append(value[index]);
            }

            for (int index = 0; index < source.Length; index++)
            {
                if (source[index] != '=')
                    continue;

                return sourceOffsets[index];
            }

            int quantumStart = source.Length - (source.Length % 4);
            return quantumStart == source.Length
                ? Encoding.UTF8.GetByteCount(value)
                : sourceOffsets[quantumStart];
        }

        private static TemplateValue Uuid(TemplateFunctionInvocation i)
        {
            Count("uuidv4", i, 0);
            return TemplateValue.String(Guid.NewGuid().ToString());
        }

        private static TemplateValue Shuffle(TemplateFunctionInvocation i)
        {
            Count("shuffle", i, 1);
            char[] chars = S(i, 0).ToCharArray();
            for (int n = chars.Length - 1; n > 0; n--)
            {
                int other = RandomNumberGenerator.GetInt32(n + 1);
                (chars[n], chars[other]) = (chars[other], chars[n]);
            }

            return TemplateValue.String(new string(chars));
        }

        private static TemplateValue Fail(TemplateFunctionInvocation i)
        {
            Count("fail", i, 1);
            throw new TemplateRenderException(
                new TemplateDiagnostic(TemplateDiagnosticCode.UnsupportedFunction, S(i, 0), null));
        }

        // Dictionary mutation and merging
        private static TemplateValue Set(TemplateFunctionInvocation i)
        {
            Count("set", i, 3);
            if (!i.Arguments[0].TrySetMapValue(S(i, 1), i.Arguments[2]))
                throw Bad("set", "a dictionary argument");
            return i.Arguments[0];
        }

        private static TemplateValue Unset(TemplateFunctionInvocation i)
        {
            Count("unset", i, 2);
            if (!i.Arguments[0].TryRemoveMapValue(S(i, 1)))
                throw Bad("unset", "a dictionary argument");
            return i.Arguments[0];
        }

        private static TemplateValue Merge(TemplateFunctionInvocation i) =>
            MergeMaps("merge", i, false);

        private static TemplateValue MergeOverwrite(TemplateFunctionInvocation i) =>
            MergeMaps("mergeOverwrite", i, true);

        private static TemplateValue MergeMaps(string name, TemplateFunctionInvocation i, bool overwrite)
        {
            Minimum(name, i, 1);
            TemplateValue destination = i.Arguments[0];
            M(name, destination);
            foreach (TemplateValue source in i.Arguments.Skip(1))
                MergeInto(destination, [.. M(name, source)], overwrite);
            return destination;
        }

        private static void MergeInto(
            TemplateValue destination,
            IReadOnlyList<KeyValuePair<string, TemplateValue>> source,
            bool overwrite)
        {
            IReadOnlyDictionary<string, TemplateValue> existing = M("merge", destination);
            foreach ((string key, TemplateValue value) in source)
            {
                if (
                    existing.TryGetValue(key, out TemplateValue? old)
                    && old.TryGetMap(out _)
                    && value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? sourceMap))
                {
                    MergeInto(old, [.. sourceMap], overwrite);
                    continue;
                }

                if (overwrite || !existing.ContainsKey(key))
                    destination.TrySetMapValue(key, value);
            }
        }

        // Dates and semantic versions
        private static TemplateValue Now(TemplateFunctionInvocation i)
        {
            Count("now", i, 0);
            return TemplateValue.String(
                DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        }

        private static TemplateValue Date(TemplateFunctionInvocation i)
        {
            Count("date", i, 2);
            return TemplateValue.String(FormatDate(S(i, 0), S(i, 1), null));
        }

        private static TemplateValue DateInZone(TemplateFunctionInvocation i)
        {
            Count("dateInZone", i, 3);
            return TemplateValue.String(FormatDate(S(i, 0), S(i, 1), S(i, 2)));
        }

        private static TemplateValue HtmlDate(TemplateFunctionInvocation i)
        {
            Count("htmlDate", i, 1);
            return TemplateValue.String(
                ParseDate(S(i, 0)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        private static TemplateValue HtmlDateInZone(TemplateFunctionInvocation i)
        {
            Count("htmlDateInZone", i, 2);
            TimeZoneInfo zone = FindZone(S(i, 1));
            return TemplateValue.String(
                TimeZoneInfo
                    .ConvertTime(ParseDate(S(i, 0)), zone)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        private static TemplateValue DateModify(TemplateFunctionInvocation i)
        {
            Count("dateModify", i, 2);
            DateTimeOffset date = ParseDate(S(i, 1));
            try
            {
                date = date.Add(ParseDuration(S(i, 0)));
            }
            catch (FormatException)
            {
            }

            return TemplateValue.String(
                date.ToString("O", CultureInfo.InvariantCulture));
        }

        private static TemplateValue MustDateModify(TemplateFunctionInvocation i)
        {
            Count("mustDateModify", i, 2);
            try
            {
                return TemplateValue.String(
                    ParseDate(S(i, 1))
                        .Add(ParseDuration(S(i, 0)))
                        .ToString("O", CultureInfo.InvariantCulture));
            }
            catch (FormatException)
            {
                throw Bad("mustDateModify", "a valid duration");
            }
        }

        private static TemplateValue ToDate(TemplateFunctionInvocation i)
        {
            Count("toDate", i, 2);
            return TemplateValue.String(
                DateTimeOffset.TryParseExact(
                    S(i, 1),
                    GoDateFormat(S(i, 0)),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal,
                    out DateTimeOffset value)
                    ? value.ToString("O", CultureInfo.InvariantCulture)
                    : DateTimeOffset.MinValue.ToString("O", CultureInfo.InvariantCulture));
        }

        private static TemplateValue MustToDate(TemplateFunctionInvocation i)
        {
            Count("mustToDate", i, 2);
            if (!DateTimeOffset.TryParseExact(
                S(i, 1),
                GoDateFormat(S(i, 0)),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out DateTimeOffset value))
                throw Bad("mustToDate", "a date matching the layout");
            return TemplateValue.String(value.ToString("O", CultureInfo.InvariantCulture));
        }

        private static TemplateValue UnixEpoch(TemplateFunctionInvocation i)
        {
            Count("unixEpoch", i, 1);
            return Number(ParseDate(S(i, 0)).ToUnixTimeSeconds());
        }

        private static TemplateValue Ago(TemplateFunctionInvocation i)
        {
            Count("ago", i, 1);
            TimeSpan elapsed = DateTimeOffset.UtcNow - ParseDate(S(i, 0));
            TimeSpan rounded = TimeSpan.FromSeconds(
                Math.Round(elapsed.TotalSeconds, MidpointRounding.AwayFromZero));
            return TemplateValue.String(FormatGoDuration(rounded));
        }

        private static TemplateValue Duration(TemplateFunctionInvocation i)
        {
            Count("duration", i, 1);
            return TemplateValue.String(FormatGoDuration(TimeSpan.FromSeconds(NLong(i, 0))));
        }

        private static TemplateValue DurationRound(TemplateFunctionInvocation i)
        {
            Count("durationRound", i, 1);
            TimeSpan duration;
            if (i.Arguments[0].Kind == TemplateValueKind.Number)
            {
                duration = TimeSpan.FromTicks(NLong(i, 0) / 100);
            }
            else
            {
                try
                {
                    duration = ParseDuration(S(i, 0));
                }
                catch (FormatException)
                {
                    return TemplateValue.String("0s");
                }
            }

            double days = Math.Abs(duration.TotalDays);

            if (days > 365)
                return TemplateValue.String($"{Math.Floor(days / 365)}y");
            if (days > 30)
                return TemplateValue.String($"{Math.Floor(days / 30)}mo");
            if (days > 1)
                return TemplateValue.String($"{Math.Floor(days)}d");
            if (Math.Abs(duration.TotalHours) > 1)
                return TemplateValue.String($"{Math.Floor(Math.Abs(duration.TotalHours))}h");
            if (Math.Abs(duration.TotalMinutes) > 1)
                return TemplateValue.String($"{Math.Floor(Math.Abs(duration.TotalMinutes))}m");
            if (Math.Abs(duration.TotalSeconds) > 1)
                return TemplateValue.String($"{Math.Floor(Math.Abs(duration.TotalSeconds))}s");

            return TemplateValue.String("0s");
        }

        private static TemplateValue SemVer(TemplateFunctionInvocation i)
        {
            Count("semver", i, 1);
            SemanticVersion version = ParseVersion(S(i, 0));
            return TemplateValue.Object(
                version.ToString(),
                [
                    new("Major", TemplateValue.Number(version.Major)),
                    new("Minor", TemplateValue.Number(version.Minor)),
                    new("Patch", TemplateValue.Number(version.Patch)),
                    new("Prerelease", TemplateValue.String(version.Prerelease)),
                    new("Metadata", TemplateValue.String(version.Build)),
                ],
                [
                    new(
                        "Compare",
                        arguments =>
                        {
                            if (arguments.Count != 1)
                                throw Bad("semver.Compare", "1 argument");
                            return TemplateValue.Number(
                                version.CompareTo(ParseVersion(arguments[0].Render())));
                        }),
                ]);
        }

        private static TemplateValue SemVerCompare(TemplateFunctionInvocation i)
        {
            Count("semverCompare", i, 2);
            return TemplateValue.Boolean(VersionConstraint.Parse(S(i, 0))
                .IsSatisfiedBy(SemanticVersion.Parse(S(i, 1))));
        }

        // Passwords and certificates
        private static TemplateValue Bcrypt(TemplateFunctionInvocation i)
        {
            Count("bcrypt", i, 1);
            try
            {
                return TemplateValue.String(HashBcrypt(S(i, 0)));
            }
            catch (ArgumentOutOfRangeException)
            {
                return TemplateValue.String("bcrypt: password length exceeds 72 bytes");
            }
        }

        private static TemplateValue Htpasswd(TemplateFunctionInvocation i)
        {
            if (i.Arguments.Count is < 2 or > 3)
                throw Bad("htpasswd", "2 or 3 arguments");

            string username = S(i, 0);
            if (username.Contains(':', StringComparison.Ordinal))
                throw Bad("htpasswd", "a username without ':'");

            string password = S(i, 1);
            string algorithm = i.Arguments.Count == 3 ? S(i, 2) : "bcrypt";
            string hash;
            try
            {
                hash = string.Equals(algorithm, "sha", StringComparison.OrdinalIgnoreCase)
                    ? "{SHA}" + Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(password)))
                    : HashBcrypt(password);
            }
            catch (ArgumentOutOfRangeException)
            {
                return TemplateValue.String("bcrypt: password length exceeds 72 bytes");
            }

            return TemplateValue.String(username + ":" + hash);
        }

        private static string HashBcrypt(string password)
        {
            var bytes = Encoding.UTF8.GetBytes(password);

            try
            {
                return BcryptPasswordHash.Hash(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        private static TemplateValue DerivePassword(TemplateFunctionInvocation i)
        {
            Count("derivePassword", i, 5);
            uint counter = checked((uint)NLong(i, 0));
            string type = S(i, 1);
            if (!passwordTemplates.TryGetValue(type, out string[]? templates))
                return TemplateValue.String("cannot find password template " + type);

            string password = S(i, 2);
            string user = S(i, 3);
            string site = S(i, 4);
            byte[] masterSeed = Encoding.UTF8.GetBytes("com.lyndir.masterpassword");
            byte[] userBytes = Encoding.UTF8.GetBytes(user);
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
            byte[] salt = new byte[masterSeed.Length + 4 + userBytes.Length];
            byte[] siteBytes = Encoding.UTF8.GetBytes(site);
            byte[] message = new byte[masterSeed.Length + 4 + siteBytes.Length + 4];
            byte[]? key = null;
            byte[]? seed = null;

            try
            {
                masterSeed.CopyTo(salt, 0);
                BinaryPrimitives.WriteUInt32BigEndian(salt.AsSpan(masterSeed.Length, 4), checked((uint)userBytes.Length));
                userBytes.CopyTo(salt, masterSeed.Length + 4);
                key = Scrypt.DeriveKey(
                    passwordBytes,
                    salt,
                    64,
                    new ScryptParameters
                    {
                        Cost = 32768,
                        BlockSize = 8,
                        Parallelization = 2,
                    });

                masterSeed.CopyTo(message, 0);
                BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(masterSeed.Length, 4), checked((uint)siteBytes.Length));
                siteBytes.CopyTo(message, masterSeed.Length + 4);
                BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(masterSeed.Length + 4 + siteBytes.Length, 4), counter);
                seed = HMACSHA256.HashData(key, message);
                string template = templates[seed[0] % templates.Length];
                var output = new StringBuilder(template.Length);
                for (int n = 0; n < template.Length; n++)
                {
                    string characters = passwordCharacters[template[n]];
                    output.Append(characters[seed[n + 1] % characters.Length]);
                }

                return TemplateValue.String(output.ToString());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(masterSeed);
                CryptographicOperations.ZeroMemory(userBytes);
                CryptographicOperations.ZeroMemory(passwordBytes);
                CryptographicOperations.ZeroMemory(salt);
                CryptographicOperations.ZeroMemory(siteBytes);
                CryptographicOperations.ZeroMemory(message);

                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }

                if (seed is not null)
                {
                    CryptographicOperations.ZeroMemory(seed);
                }
            }
        }

        private static TemplateValue GeneratePrivateKey(TemplateFunctionInvocation i)
        {
            Count("genPrivateKey", i, 1);
            string algorithm = S(i, 0);
            if (string.Equals(algorithm, "ecdsa", StringComparison.OrdinalIgnoreCase))
            {
                return TemplateValue.String(EcdsaPrivateKey.GeneratePrivateKeyPem());
            }

            if (string.Equals(algorithm, "ed25519", StringComparison.OrdinalIgnoreCase))
            {
                return TemplateValue.String(Ed25519PrivateKey.GeneratePrivateKeyPem());
            }

            if (string.Equals(algorithm, "dsa", StringComparison.OrdinalIgnoreCase))
            {
                return TemplateValue.String(LegacyDsaPrivateKey.GeneratePrivateKeyPem());
            }

            if (algorithm.Length > 0 && !string.Equals(algorithm, "rsa", StringComparison.OrdinalIgnoreCase))
                return TemplateValue.String("Unknown type " + algorithm);

            return TemplateValue.String(RsaPrivateKey.GeneratePrivateKeyPem());
        }

        private static TemplateValue GenerateCa(TemplateFunctionInvocation i)
        {
            Minimum("genCA", i, 2);
            string name = S(i, 0);
            int days = N(i, 1);
            if (days < 1)
                return TemplateValue.String("cannot create certificate with invalid days");
            using RSA key = RSA.Create(2048);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.DigitalSignature |
                        X509KeyUsageFlags.KeyEncipherment |
                        X509KeyUsageFlags.KeyCertSign,
                    true));
            request.CertificateExtensions.Add(
                new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days));
            return CertificateValue(certificate, key);
        }

        private static TemplateValue GenerateCaWithKey(TemplateFunctionInvocation i)
        {
            Count("genCAWithKey", i, 3);
            string keyPem = S(i, 2);
            if (TryImportRsaKey(keyPem, out RSA? rsa))
            {
                using (rsa)
                {
                    return GenerateCertificateAuthority(S(i, 0), N(i, 1), rsa, keyPem);
                }
            }

            if (TryImportEd25519Key(keyPem, out byte[]? ed25519))
            {
                CryptographicOperations.ZeroMemory(ed25519);
                return GenerateEd25519CertificateAuthority(S(i, 0), N(i, 1), keyPem);
            }

            using ECDsa ecdsa = ImportEcdsaKey("genCAWithKey", keyPem);
            return GenerateCertificateAuthority(S(i, 0), N(i, 1), ecdsa, keyPem);
        }

        private static TemplateValue GenerateCertificateAuthority(string name, int days, RSA key, string keyPem)
        {
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.DigitalSignature |
                        X509KeyUsageFlags.KeyEncipherment |
                        X509KeyUsageFlags.KeyCertSign,
                    true));
            request.CertificateExtensions.Add(
                new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days));
            return CertificateValue(certificate, keyPem);
        }

        private static TemplateValue GenerateEd25519CertificateAuthority(string name, int days, string keyPem)
        {
            byte[] key = ImportEd25519Key("genCAWithKey", keyPem);
            try
            {
                using var generator = new Ed25519X509SignatureGenerator(key);
                var request = new CertificateRequest(new X500DistinguishedName("CN=" + name), generator.PublicKey, HashAlgorithmName.SHA256);
                AddCertificateAuthorityExtensions(request);
                using X509Certificate2 certificate = request.Create(
                    request.SubjectName,
                    generator,
                    DateTimeOffset.UtcNow.AddMinutes(-5),
                    DateTimeOffset.UtcNow.AddDays(days),
                    CreateSerialNumber());
                return CertificateValue(certificate, keyPem);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        private static TemplateValue GenerateCertificateAuthority(string name, int days, ECDsa key, string keyPem)
        {
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
            AddCertificateAuthorityExtensions(request);
            using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days));
            return CertificateValue(certificate, keyPem);
        }

        private static TemplateValue GenerateSelfSignedCertificate(TemplateFunctionInvocation i)
        {
            Count("genSelfSignedCert", i, 4);
            using RSA key = RSA.Create(2048);
            return GenerateSelfSignedCertificate(i, key);
        }

        private static TemplateValue GenerateSelfSignedCertificateWithKey(TemplateFunctionInvocation i)
        {
            Count("genSelfSignedCertWithKey", i, 5);
            string keyPem = S(i, 4);
            if (TryImportRsaKey(keyPem, out RSA? rsa))
            {
                using (rsa)
                {
                    return GenerateSelfSignedCertificate(i, rsa, keyPem);
                }
            }

            if (TryImportEd25519Key(keyPem, out byte[]? ed25519))
            {
                CryptographicOperations.ZeroMemory(ed25519);
                return GenerateEd25519SelfSignedCertificate(i, keyPem);
            }

            using ECDsa ecdsa = ImportEcdsaKey("genSelfSignedCertWithKey", keyPem);
            return GenerateSelfSignedCertificate(i, ecdsa, keyPem);
        }

        private static TemplateValue GenerateSelfSignedCertificate(TemplateFunctionInvocation i, RSA key)
        {
            return GenerateSelfSignedCertificate(i, key, key.ExportRSAPrivateKeyPem());
        }

        private static TemplateValue GenerateSelfSignedCertificate(TemplateFunctionInvocation i, RSA key, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSelfSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSelfSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            foreach (TemplateValue ip in ips)
            {
                if (!IPAddress.TryParse(ip.Render(), out IPAddress? address))
                    throw Bad("genSelfSignedCert", "valid IP address entries");
                names.AddIpAddress(address);
            }

            foreach (TemplateValue dnsName in dnsNames)
                names.AddDnsName(dnsName.Render());
            if (ips.Count > 0 || dnsNames.Count > 0)
                request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days));
            return CertificateValue(certificate, keyPem);
        }

        private static TemplateValue GenerateEd25519SelfSignedCertificate(TemplateFunctionInvocation i, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSelfSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSelfSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            byte[] key = ImportEd25519Key("genSelfSignedCertWithKey", keyPem);
            try
            {
                using var generator = new Ed25519X509SignatureGenerator(key);
                var request = new CertificateRequest(new X500DistinguishedName("CN=" + name), generator.PublicKey, HashAlgorithmName.SHA256);
                AddSubjectAlternativeNames("genSelfSignedCert", request, ips, dnsNames);
                AddLeafKeyUsage(request);
                using X509Certificate2 certificate = request.Create(
                    request.SubjectName,
                    generator,
                    DateTimeOffset.UtcNow.AddMinutes(-5),
                    DateTimeOffset.UtcNow.AddDays(days),
                    CreateSerialNumber());
                return CertificateValue(certificate, keyPem);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        private static TemplateValue GenerateSelfSignedCertificate(TemplateFunctionInvocation i, ECDsa key, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSelfSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSelfSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
            AddSubjectAlternativeNames("genSelfSignedCert", request, ips, dnsNames);
            AddLeafKeyUsage(request);
            using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days));
            return CertificateValue(certificate, keyPem);
        }

        private static TemplateValue GenerateSignedCertificate(TemplateFunctionInvocation i)
        {
            Count("genSignedCert", i, 5);
            using RSA key = RSA.Create(2048);
            return GenerateSignedCertificate(i, key);
        }

        private static TemplateValue GenerateSignedCertificateWithKey(TemplateFunctionInvocation i)
        {
            Count("genSignedCertWithKey", i, 6);
            string keyPem = S(i, 5);
            if (TryImportRsaKey(keyPem, out RSA? rsa))
            {
                using (rsa)
                {
                    return GenerateSignedCertificate(i, rsa, keyPem);
                }
            }

            if (TryImportEd25519Key(keyPem, out byte[]? ed25519))
            {
                CryptographicOperations.ZeroMemory(ed25519);
                return GenerateEd25519SignedCertificate(i, keyPem);
            }

            using ECDsa ecdsa = ImportEcdsaKey("genSignedCertWithKey", keyPem);
            return GenerateSignedCertificate(i, ecdsa, keyPem);
        }

        private static TemplateValue GenerateSignedCertificate(TemplateFunctionInvocation i, RSA key)
        {
            return GenerateSignedCertificate(i, key, key.ExportRSAPrivateKeyPem());
        }

        private static TemplateValue GenerateSignedCertificate(TemplateFunctionInvocation i, RSA key, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            foreach (TemplateValue ip in ips)
            {
                if (!IPAddress.TryParse(ip.Render(), out IPAddress? address))
                    throw Bad("genSignedCert", "valid IP address entries");
                names.AddIpAddress(address);
            }

            foreach (TemplateValue dnsName in dnsNames)
                names.AddDnsName(dnsName.Render());
            if (ips.Count > 0 || dnsNames.Count > 0)
                request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            return CreateSignedCertificate(request, i.Arguments[4], days, CreateSerialNumber(), keyPem);
        }

        private static TemplateValue GenerateEd25519SignedCertificate(TemplateFunctionInvocation i, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            byte[] leafKey = ImportEd25519Key("genSignedCertWithKey", keyPem);
            try
            {
                using var leafGenerator = new Ed25519X509SignatureGenerator(leafKey);
                var request = new CertificateRequest(
                    new X500DistinguishedName("CN=" + name),
                    leafGenerator.PublicKey,
                    HashAlgorithmName.SHA256);
                AddSubjectAlternativeNames("genSignedCert", request, ips, dnsNames);
                AddLeafKeyUsage(request);
                return CreateSignedCertificate(request, i.Arguments[4], days, CreateSerialNumber(), keyPem);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(leafKey);
            }
        }

        private static TemplateValue GenerateSignedCertificate(TemplateFunctionInvocation i, ECDsa key, string keyPem)
        {
            string name = S(i, 0);
            IReadOnlyList<TemplateValue> ips = L("genSignedCert", i.Arguments[1]);
            IReadOnlyList<TemplateValue> dnsNames = L("genSignedCert", i.Arguments[2]);
            int days = N(i, 3);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
            AddSubjectAlternativeNames("genSignedCert", request, ips, dnsNames);
            AddLeafKeyUsage(request);
            return CreateSignedCertificate(request, i.Arguments[4], days, CreateSerialNumber(), keyPem);
        }

        private static TemplateValue BuildCustomCert(TemplateFunctionInvocation i)
        {
            Count("buildCustomCert", i, 2);
            string certificatePem = Encoding.UTF8.GetString(Convert.FromBase64String(S(i, 0)));
            string keyPem = Encoding.UTF8.GetString(Convert.FromBase64String(S(i, 1)));
            using X509Certificate2 certificate = X509Certificate2.CreateFromPem(certificatePem, keyPem);
            return TemplateValue.Map([
                new("Cert", TemplateValue.String(certificate.ExportCertificatePem())),
                new("Key", TemplateValue.String(keyPem)),
            ]);
        }

        private static void AddCertificateAuthorityExtensions(CertificateRequest request)
        {
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.DigitalSignature |
                        X509KeyUsageFlags.KeyEncipherment |
                        X509KeyUsageFlags.KeyCertSign,
                    true));
            request.CertificateExtensions.Add(
                new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        }

        private static void AddLeafKeyUsage(CertificateRequest request)
        {
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        }

        private static void AddSubjectAlternativeNames(
            string functionName,
            CertificateRequest request,
            IReadOnlyList<TemplateValue> ips,
            IReadOnlyList<TemplateValue> dnsNames)
        {
            var names = new SubjectAlternativeNameBuilder();
            foreach (TemplateValue ip in ips)
            {
                if (!IPAddress.TryParse(ip.Render(), out IPAddress? address))
                    throw Bad(functionName, "valid IP address entries");
                names.AddIpAddress(address);
            }

            foreach (TemplateValue dnsName in dnsNames)
                names.AddDnsName(dnsName.Render());

            if (ips.Count > 0 || dnsNames.Count > 0)
                request.CertificateExtensions.Add(names.Build());
        }

        private static byte[] CreateSerialNumber()
        {
            byte[] serial = RandomNumberGenerator.GetBytes(16);
            serial[0] &= 0x7F;
            if (serial.All(static value => value == 0))
                serial[^1] = 1;
            return serial;
        }

        private static TemplateValue CreateSignedCertificate(
            CertificateRequest request,
            TemplateValue authorityValue,
            int days,
            byte[] serial,
            string keyPem)
        {
            IReadOnlyDictionary<string, TemplateValue> authority = M("genSignedCert", authorityValue);
            if (!authority.TryGetValue("Cert", out TemplateValue? certificateValue) ||
                !authority.TryGetValue("Key", out TemplateValue? keyValue))
                throw Bad("genSignedCert", "a certificate authority with Cert and Key values");

            string certificatePem = certificateValue.Render();
            string authorityKeyPem = keyValue.Render();
            if (TryImportEd25519Key(authorityKeyPem, out byte[]? issuerKey))
            {
                try
                {
                    using var issuer = X509Certificate2.CreateFromPem(certificatePem);
                    using var generator = new Ed25519X509SignatureGenerator(issuerKey);
                    EnsureEd25519IssuerKey(issuer, generator.PublicKey);
                    using X509Certificate2 certificate = request.Create(
                        issuer.SubjectName,
                        generator,
                        DateTimeOffset.UtcNow.AddMinutes(-5),
                        DateTimeOffset.UtcNow.AddDays(days),
                        serial);
                    return CertificateValue(certificate, keyPem);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(issuerKey);
                }
            }

            using X509Certificate2 nativeIssuer = X509Certificate2.CreateFromPem(certificatePem, authorityKeyPem);
            return CreateSignedCertificate(request, nativeIssuer, days, serial, keyPem);
        }

        private static void EnsureEd25519IssuerKey(X509Certificate2 issuer, PublicKey publicKey)
        {
            if (issuer.PublicKey.Oid?.Value != "1.3.101.112" ||
                !CryptographicOperations.FixedTimeEquals(issuer.PublicKey.EncodedKeyValue.RawData, publicKey.EncodedKeyValue.RawData))
                throw Bad("genSignedCert", "an Ed25519 key matching the certificate authority");
        }

        private static TemplateValue CreateSignedCertificate(CertificateRequest request, X509Certificate2 issuer, int days, byte[] serial, string keyPem)
        {
            DateTimeOffset notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
            DateTimeOffset notAfter = DateTimeOffset.UtcNow.AddDays(days);
            using RSA? rsa = issuer.GetRSAPrivateKey();
            if (rsa is not null)
            {
                using X509Certificate2 certificate = request.Create(
                    issuer.SubjectName,
                    X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1),
                    notBefore,
                    notAfter,
                    serial);
                return CertificateValue(certificate, keyPem);
            }

            using ECDsa? ecdsa = issuer.GetECDsaPrivateKey();
            if (ecdsa is not null)
            {
                using X509Certificate2 certificate = request.Create(
                    issuer.SubjectName,
                    X509SignatureGenerator.CreateForECDsa(ecdsa),
                    notBefore,
                    notAfter,
                    serial);
                return CertificateValue(certificate, keyPem);
            }

            throw Bad("genSignedCert", "an RSA or ECDSA certificate authority key");
        }

        private static TemplateValue Numbers(int start, int stop, int step)
        {
            ArgumentOutOfRangeException.ThrowIfZero(step);
            var output = new List<TemplateValue>();
            for (int n = start; step > 0 ? n < stop : n > stop; n += step)
                output.Add(Number(n));
            return TemplateValue.List(output);
        }

        private static decimal Pow10(int exponent)
        {
            if (exponent is < -28 or > 28)
                throw Bad("round", "a precision between -28 and 28");

            decimal result = 1;
            for (int index = 0; index < Math.Abs(exponent); index++)
                result = exponent < 0 ? result / 10 : result * 10;
            return result;
        }

        private static TemplateValue Number(long value) =>
            TemplateValue.Number(value);

        private static TemplateValue Number(decimal value) =>
            TemplateValue.Number(value);

        private static TemplateValue Hash(string name, TemplateFunctionInvocation i, Func<byte[], byte[]> hash)
        {
            Count(name, i, 1);
            return TemplateValue.String(
                Convert.ToHexString(hash(Encoding.UTF8.GetBytes(S(i, 0)))).ToLowerInvariant());
        }

        private static Regex Rx(string pattern) =>
            new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        private static string QuoteGoRegexMeta(string value)
        {
            var output = new StringBuilder(value.Length);
            foreach (char character in value)
            {
                if (character is '\\' or '.' or '+' or '*' or '?' or '(' or ')' or '|' or '[' or ']' or '{' or '}' or '^' or '$')
                    output.Append('\\');

                output.Append(character);
            }

            return output.ToString();
        }

        private static string ExpandGoRegexReplacement(Match match, string replacement)
        {
            var output = new StringBuilder();
            for (int index = 0; index < replacement.Length; index++)
            {
                if (replacement[index] != '$')
                {
                    output.Append(replacement[index]);
                    continue;
                }

                if (index + 1 == replacement.Length)
                {
                    output.Append('$');
                    continue;
                }

                if (replacement[index + 1] == '$')
                {
                    output.Append('$');
                    index++;
                    continue;
                }

                int nameStart = index + 1;
                int nameEnd = nameStart;
                if (replacement[nameStart] == '{')
                {
                    nameStart++;
                    nameEnd = replacement.IndexOf('}', nameStart);
                    if (nameEnd < 0)
                    {
                        output.Append('$');
                        continue;
                    }

                    index = nameEnd;
                }
                else
                {
                    while (nameEnd < replacement.Length &&
                        (char.IsLetterOrDigit(replacement[nameEnd]) || replacement[nameEnd] == '_'))
                    {
                        nameEnd++;
                    }

                    if (nameEnd == nameStart)
                    {
                        output.Append('$');
                        continue;
                    }

                    index = nameEnd - 1;
                }

                string name = replacement[nameStart..nameEnd];
                Group group = match.Groups[name];
                if (group.Success)
                    output.Append(group.Value);
            }

            return output.ToString();
        }

        private static TemplateValue OneBoolean(string name, TemplateFunctionInvocation i, Func<string, bool> f)
        {
            Count(name, i, 1);
            return TemplateValue.Boolean(f(S(i, 0)));
        }

        private static TemplateValue RandomText(string name, TemplateFunctionInvocation i, string alphabet)
        {
            Count(name, i, 1);
            var output = new StringBuilder();
            for (int n = 0; n < N(i, 0); n++)
                output.Append(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
            return TemplateValue.String(output.ToString());
        }

        private static string CleanSlashPath(string value)
        {
            bool absolute = value.StartsWith('/', StringComparison.Ordinal);
            var parts = new Stack<string>();
            foreach (string part in value.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part == ".")
                    continue;
                if (part == "..")
                {
                    if (parts.Count > 0 && parts.Peek() != "..")
                        parts.Pop();
                    else if (!absolute)
                        parts.Push(part);
                }
                else
                {
                    parts.Push(part);
                }
            }

            string clean = string.Join('/', parts.Reverse());
            return absolute ? "/" + clean
                : clean.Length == 0 ? "."
                : clean;
        }

        private static string PathBaseGo(string value)
        {
            string clean = CleanSlashPath(value);
            return clean == "/" ? "/" : clean[(clean.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        }

        private static string PathDirGo(string value)
        {
            string clean = CleanSlashPath(value);
            if (clean is "." or "/")
                return clean;

            int separator = clean.LastIndexOf('/', StringComparison.Ordinal);
            return separator switch
            {
                < 0 => ".",
                0 => "/",
                _ => clean[..separator],
            };
        }

        private static string CleanOsPath(string value)
        {
            string separator = Path.DirectorySeparatorChar.ToString();
            string normalized = value.Replace('/', Path.DirectorySeparatorChar);
            bool absolute = Path.IsPathRooted(normalized);
            var parts = new Stack<string>();

            foreach (string part in normalized.Split(Path.DirectorySeparatorChar))
            {
                if (part.Length == 0 || part == ".")
                    continue;

                if (part == "..")
                {
                    if (parts.Count > 0 && parts.Peek() != "..")
                        parts.Pop();
                    else if (!absolute)
                        parts.Push(part);
                }
                else
                {
                    parts.Push(part);
                }
            }

            string clean = string.Join(separator, parts.Reverse());
            return absolute ? Path.DirectorySeparatorChar + clean
                : clean.Length == 0 ? "."
                : clean;
        }

        private static string ExpandGoEnvironment(string value)
        {
            var output = new StringBuilder(value.Length);
            for (int index = 0; index < value.Length; index++)
            {
                if (value[index] != '$' || index + 1 == value.Length)
                {
                    output.Append(value[index]);
                    continue;
                }

                int next = index + 1;
                if (value[next] == '{')
                {
                    int end = value.IndexOf('}', next + 1);
                    if (end < 0)
                    {
                        index = next;
                        continue;
                    }

                    if (end == next + 1)
                    {
                        index = end;
                        continue;
                    }

                    output.Append(Environment.GetEnvironmentVariable(value[(next + 1)..end]) ?? string.Empty);
                    index = end;
                    continue;
                }

                if (IsGoEnvironmentSpecial(value[next]))
                {
                    output.Append(Environment.GetEnvironmentVariable(value[next].ToString()) ?? string.Empty);
                    index = next;
                    continue;
                }

                int endName = next;
                while (endName < value.Length && IsGoEnvironmentNameCharacter(value[endName]))
                    endName++;

                if (endName == next)
                {
                    output.Append('$');
                    continue;
                }

                output.Append(Environment.GetEnvironmentVariable(value[next..endName]) ?? string.Empty);
                index = endName - 1;
            }

            return output.ToString();
        }

        private static bool IsGoEnvironmentSpecial(char value) =>
            value is '*' or '#' or '$' or '@' or '!' or '?' or '-' or >= '0' and <= '9';

        private static bool IsGoEnvironmentNameCharacter(char value) =>
            value == '_' || value is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z';

        private static string GetText(IReadOnlyDictionary<string, TemplateValue> values, string key) =>
            values.TryGetValue(key, out TemplateValue? value) ? value.Render() : string.Empty;

        private static string EscapeUrlPath(string path) =>
            Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal);

        private static string WrapText(string value, int width, string separator)
        {
            if (width < 1)
                return value;
            var lines = new List<string>();
            var line = new StringBuilder();
            foreach (string word in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + word.Length + 1 > width)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }

                if (line.Length > 0)
                    line.Append(' ');
                line.Append(word);
            }

            if (line.Length > 0)
                lines.Add(line.ToString());
            return string.Join(separator, lines);
        }

        private static TemplateValue CertificateValue(X509Certificate2 certificate, RSA key) =>
            TemplateValue.Map([
                new("Cert", TemplateValue.String(certificate.ExportCertificatePem())),
                new("Key", TemplateValue.String(key.ExportRSAPrivateKeyPem())),
            ]);

        private static TemplateValue CertificateValue(X509Certificate2 certificate, string keyPem) =>
            TemplateValue.Map([
                new("Cert", TemplateValue.String(certificate.ExportCertificatePem())),
                new("Key", TemplateValue.String(keyPem)),
            ]);

        private static bool TryImportRsaKey(string keyPem, [NotNullWhen(true)] out RSA? key)
        {
            key = null;
            try
            {
                key = RSA.Create();
                key.ImportFromPem(keyPem);
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException or CryptographicException)
            {
                key?.Dispose();
                key = null;
                return false;
            }
        }

        private static ECDsa ImportEcdsaKey(string name, string keyPem)
        {
            ECDsa? key = null;
            try
            {
                key = ECDsa.Create();
                key.ImportFromPem(keyPem);
                return key;
            }
            catch (Exception exception) when (exception is ArgumentException or CryptographicException)
            {
                key?.Dispose();
                throw Bad(name, "an RSA or ECDSA private key");
            }
        }

        private static bool TryImportEd25519Key(string keyPem, [NotNullWhen(true)] out byte[]? key)
        {
            try
            {
                key = Ed25519PrivateKey.ImportPrivateKeyPem(keyPem);
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException or CryptographicException)
            {
                key = null;
                return false;
            }
        }

        private static byte[] ImportEd25519Key(string name, string keyPem)
        {
            return TryImportEd25519Key(keyPem, out byte[]? key)
                ? key
                : throw Bad(name, "an Ed25519 private key");
        }

        private static string FormatDate(string layout, string value, string? zone)
        {
            DateTimeOffset date = ParseDate(value);
            if (zone is not null)
                date = TimeZoneInfo.ConvertTime(date, FindZone(zone));
            return date.ToString(GoDateFormat(layout), CultureInfo.InvariantCulture);
        }

        private static DateTimeOffset ParseDate(string value) =>
            long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long epoch)
                ? DateTimeOffset.FromUnixTimeSeconds(epoch)
                : DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

        private static TimeZoneInfo FindZone(string name)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(name);
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.Utc;
            }
        }

        private static TimeSpan ParseDuration(string value)
        {
            MatchCollection matches = Regex.Matches(value, "(?<n>\\d+(?:\\.\\d+)?)(?<unit>ns|us|µs|ms|s|m|h)", RegexOptions.CultureInvariant);
            string normalized = value;
            if (normalized.StartsWith('+') || normalized.StartsWith('-'))
                normalized = normalized[1..];
            if (matches.Count == 0 || string.Concat(matches.Select(static match => match.Value)) != normalized)
                throw new FormatException("Invalid duration.");

            decimal ticks = matches.Sum(match =>
            {
                decimal quantity = decimal.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
                return match.Groups["unit"].Value switch
                {
                    "h" => quantity * TimeSpan.TicksPerHour,
                    "m" => quantity * TimeSpan.TicksPerMinute,
                    "s" => quantity * TimeSpan.TicksPerSecond,
                    "ms" => quantity * TimeSpan.TicksPerMillisecond,
                    "us" or "µs" => quantity * 10,
                    _ => quantity / 100,
                };
            });
            return TimeSpan.FromTicks((long)(value.StartsWith('-', StringComparison.Ordinal) ? -ticks : ticks));
        }

        private static string FormatGoDuration(TimeSpan duration)
        {
            bool negative = duration < TimeSpan.Zero;
            duration = duration.Duration();
            long hours = (long)duration.TotalHours;
            int minutes = duration.Minutes;
            int seconds = duration.Seconds;
            var output = new StringBuilder(negative ? "-" : string.Empty);

            if (hours > 0)
                output.Append(hours).Append('h');
            if (minutes > 0 || hours > 0)
                output.Append(minutes).Append('m');

            output.Append(seconds).Append('s');
            return output.ToString();
        }

        private static string GoDateFormat(string layout)
        {
            return layout
                .Replace("Monday", "dddd", StringComparison.Ordinal)
                .Replace("January", "MMMM", StringComparison.Ordinal)
                .Replace("-0700", "zzzz", StringComparison.Ordinal)
                .Replace("2006", "yyyy", StringComparison.Ordinal)
                .Replace("Mon", "ddd", StringComparison.Ordinal)
                .Replace("Jan", "MMM", StringComparison.Ordinal)
                .Replace("MST", "zzz", StringComparison.Ordinal)
                .Replace("06", "yy", StringComparison.Ordinal)
                .Replace("01", "MM", StringComparison.Ordinal)
                .Replace("02", "dd", StringComparison.Ordinal)
                .Replace("15", "HH", StringComparison.Ordinal)
                .Replace("03", "hh", StringComparison.Ordinal)
                .Replace("04", "mm", StringComparison.Ordinal)
                .Replace("05", "ss", StringComparison.Ordinal);
        }

        private static SemanticVersion ParseVersion(string value)
        {
            return SemanticVersion.Parse(value.TrimStart('v', 'V'));
        }

        private static TemplateValue One(string name, TemplateFunctionInvocation i, Func<string, string> f)
        {
            Count(name, i, 1);
            return TemplateValue.String(f(S(i, 0)));
        }

        private static TemplateValue Affix(string name, TemplateFunctionInvocation i, Func<string, string, string> f)
        {
            Count(name, i, 2);
            return TemplateValue.String(f(S(i, 1), S(i, 0)));
        }

        private static TemplateValue Search(string name, TemplateFunctionInvocation i, Func<string, string, bool> f)
        {
            Count(name, i, 2);
            return TemplateValue.Boolean(f(S(i, 1), S(i, 0)));
        }

        private static TemplateValue End(string name, TemplateFunctionInvocation i, Func<IReadOnlyList<TemplateValue>, TemplateValue> f)
        {
            Count(name, i, 1);
            IReadOnlyList<TemplateValue> values = L(name, i.Arguments[0]);
            return values.Count == 0 ? TemplateValue.Null : f(values);
        }

        private static TemplateValue Slice(
            string name,
            TemplateFunctionInvocation i,
            Func<IReadOnlyList<TemplateValue>, IEnumerable<TemplateValue>> f)
        {
            Count(name, i, 1);
            return TemplateValue.List(f(L(name, i.Arguments[0])));
        }

        private static (IReadOnlyList<TemplateValue>, TemplateValue[]) ListWithOthers(string name, TemplateFunctionInvocation i)
        {
            Minimum(name, i, 1);
            int index = Enumerable
                .Range(0, i.Arguments.Count)
                .FirstOrDefault(n => i.Arguments[n].TryGetList(out _));
            if (!i.Arguments[index].TryGetList(out IReadOnlyList<TemplateValue>? values))
                throw Bad(name, "a list argument");
            return (values, i.Arguments.Where((_, n) => n != index).ToArray());
        }

        private static (IReadOnlyDictionary<string, TemplateValue>, string) MapKey(string name, TemplateFunctionInvocation i)
        {
            Count(name, i, 2);
            if (i.Arguments[0].TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map))
                return (map, S(i, 1));
            if (i.Arguments[1].TryGetMap(out map))
                return (map, S(i, 0));
            throw Bad(name, "a dictionary argument");
        }

        private static TemplateValue MapSelection(string name, TemplateFunctionInvocation i, bool include)
        {
            Minimum(name, i, 1);
            int index = Enumerable
                .Range(0, i.Arguments.Count)
                .FirstOrDefault(n => i.Arguments[n].TryGetMap(out _));
            if (!i.Arguments[index].TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map))
                throw Bad(name, "a dictionary argument");
            var keys = new HashSet<string>(
                i.Arguments.Where((_, n) => n != index).Select(static x => x.Render()),
                StringComparer.Ordinal);
            return TemplateValue.Map(map.Where(x => keys.Contains(x.Key) == include));
        }

        private static IReadOnlyList<TemplateValue> L(string name, TemplateValue value) =>
            value.TryGetList(out IReadOnlyList<TemplateValue>? values)
                ? values
                : throw Bad(name, "a list argument");

        private static IReadOnlyDictionary<string, TemplateValue> M(string name, TemplateValue value) =>
            value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? values)
                ? values
                : throw Bad(name, "a dictionary argument");

        private static bool EmptyValue(TemplateValue value)
        {
            if (value.IsNull)
                return true;
            if (value.TryGetString(out string? text))
                return text.Length == 0;
            if (value.TryGetBoolean(out bool boolean))
                return !boolean;
            if (value.TryGetNumber(out decimal number))
                return number == 0;
            if (value.TryGetList(out IReadOnlyList<TemplateValue>? list))
                return list.Count == 0;
            return value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map) && map.Count == 0;
        }

        private static bool Equal(TemplateValue x, TemplateValue y)
        {
            if (x.Kind != y.Kind)
                return false;
            if (x.TryGetString(out string? a) && y.TryGetString(out string? b))
                return a == b;
            if (x.TryGetBoolean(out bool c) && y.TryGetBoolean(out bool d))
                return c == d;
            if (x.TryGetNumber(out decimal numberX) && y.TryGetNumber(out decimal numberY))
                return numberX == numberY;
            if (
                x.TryGetList(out IReadOnlyList<TemplateValue>? e)
                && y.TryGetList(out IReadOnlyList<TemplateValue>? f))
                return e.Count == f.Count && e.Zip(f).All(static p => Equal(p.First, p.Second));
            if (
                x.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? g)
                && y.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? h))
            {
                return g.Count == h.Count
                    && g.All(p => h.TryGetValue(p.Key, out TemplateValue? v) && Equal(p.Value, v));
            }

            return false;
        }

        private static TemplateValue DeepCopy(TemplateValue value)
        {
            if (value.TryGetString(out string? text))
                return TemplateValue.String(text);
            if (value.TryGetBoolean(out bool boolean))
                return TemplateValue.Boolean(boolean);
            if (value.TryGetNumber(out decimal number))
                return TemplateValue.Number(number);
            if (value.TryGetList(out IReadOnlyList<TemplateValue>? list))
                return TemplateValue.List(list.Select(DeepCopy));
            if (value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map))
            {
                return TemplateValue.Map(map.Select(static entry =>
                    new KeyValuePair<string, TemplateValue>(entry.Key, DeepCopy(entry.Value))));
            }

            return value;
        }

        private static string Kind(TemplateValue v) =>
            v.Kind switch
            {
                TemplateValueKind.String => "string",
                TemplateValueKind.Boolean => "bool",
                TemplateValueKind.Number => NumericKind(v.Render()),
                TemplateValueKind.Object => "struct",
                TemplateValueKind.List => "slice",
                TemplateValueKind.Map => "map",
                _ => "invalid",
            };

        private static string SerializeJson(TemplateValue value, bool indented, bool raw = false)
        {
            var output = new ArrayBufferWriter<byte>();
            using var writer = new Utf8JsonWriter(
                output,
                new JsonWriterOptions
                {
                    Indented = indented,
                    NewLine = "\n",
                    Encoder = raw ? JavaScriptEncoder.UnsafeRelaxedJsonEscaping : null,
                });
            WriteJsonValue(writer, value);
            writer.Flush();
            string json = Encoding.UTF8.GetString(output.WrittenSpan);
            return raw
                ? json
                : Regex.Replace(json, @"\\u[0-9A-F]{4}", static match => match.Value.ToLowerInvariant());
        }

        private static void WriteJsonValue(Utf8JsonWriter writer, TemplateValue value)
        {
            if (value.IsNull)
            {
                writer.WriteNullValue();
                return;
            }

            if (value.TryGetString(out string? text))
            {
                writer.WriteStringValue(text);
                return;
            }

            if (value.TryGetBoolean(out bool boolean))
            {
                writer.WriteBooleanValue(boolean);
                return;
            }

            if (value.TryGetNumber(out decimal number))
            {
                writer.WriteNumberValue(number);
                return;
            }

            if (value.TryGetList(out IReadOnlyList<TemplateValue>? list))
            {
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    WriteJsonValue(writer, item);
                }

                writer.WriteEndArray();
                return;
            }

            if (value.TryGetObject(out IReadOnlyDictionary<string, TemplateValue>? properties))
            {
                writer.WriteStartObject();
                foreach (KeyValuePair<string, TemplateValue> property in properties)
                {
                    writer.WritePropertyName(property.Key);
                    WriteJsonValue(writer, property.Value);
                }

                writer.WriteEndObject();
                return;
            }

            writer.WriteStartObject();
            foreach (KeyValuePair<string, TemplateValue> entry in M("json", value))
            {
                writer.WritePropertyName(entry.Key);
                WriteJsonValue(writer, entry.Value);
            }

            writer.WriteEndObject();
        }

        private static string NumericKind(string value)
        {
            return value.IndexOfAny(['.', 'e', 'E']) >= 0 ? "float64" : "int";
        }

        private static string S(TemplateFunctionInvocation i, int n) => i.RenderArgument(n);

        private static int N(TemplateFunctionInvocation i, int n)
        {
            long value = NLong(i, n);
            return value is < int.MinValue or > int.MaxValue ? 0 : (int)value;
        }

        private static long NLong(TemplateFunctionInvocation i, int n)
        {
            if (i.Arguments[n].TryGetBoolean(out bool boolean))
                return boolean ? 1 : 0;

            return decimal.TryParse(S(i, n), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) && value is >= long.MinValue and <= long.MaxValue
                ? decimal.ToInt64(decimal.Truncate(value))
                : 0;
        }

        private static decimal D(TemplateFunctionInvocation i, int n)
        {
            if (i.Arguments[n].TryGetBoolean(out bool boolean))
                return boolean ? 1 : 0;

            return decimal.TryParse(S(i, n), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value)
                ? value
                : 0;
        }

        private static void Count(string name, TemplateFunctionInvocation i, int count)
        {
            if (i.Arguments.Count != count)
                throw Bad(name, $"{count} arguments, received {i.Arguments.Count}");
        }

        private static void Minimum(string name, TemplateFunctionInvocation i, int count)
        {
            if (i.Arguments.Count < count)
                throw Bad(name, $"at least {count} arguments, received {i.Arguments.Count}");
        }

        private static TemplateRenderException Bad(string name, string expected) =>
            new(
                new TemplateDiagnostic(
                    TemplateDiagnosticCode.UnsupportedFunction,
                    $"safe Sprig helper {name} expects {expected}",
                    null));

        private static string InitialLetters(string value)
        {
            var output = new StringBuilder();
            bool first = true;
            foreach (Rune rune in value.EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune))
                {
                    first = true;
                }
                else if (first)
                {
                    output.Append(rune);
                    first = false;
                }
            }

            return output.ToString();
        }

        private static string Words(string value, string separator, bool pascal)
        {
            if (pascal)
                return PascalWords(value);

            var words = new List<string>();
            var word = new StringBuilder();
            for (int n = 0; n < value.Length; n++)
            {
                char c = value[n];
                if (!char.IsLetterOrDigit(c))
                {
                    Add(words, word);
                    continue;
                }

                if (
                    word.Length > 0
                    && char.IsUpper(c)
                    && (
                        char.IsLower(value[n - 1]) || (n + 1 < value.Length && char.IsLower(value[n + 1]))))
                    Add(words, word);
                word.Append(c);
            }

            Add(words, word);
            return string.Join(separator, words).ToLowerInvariant();
        }

        private static string PascalWords(string value)
        {
            var output = new StringBuilder();
            var word = new StringBuilder();
            int underscores = 0;
            bool hasWord = false;
            for (int n = 0; n < value.Length; n++)
            {
                char character = value[n];
                if (character == '_')
                {
                    AppendPascalWord(output, word, ref hasWord);
                    underscores++;
                    continue;
                }

                if (!char.IsLetterOrDigit(character))
                {
                    AppendPascalWord(output, word, ref hasWord);
                    underscores = 0;
                    continue;
                }

                if (underscores > 0)
                {
                    output.Append('_', hasWord ? underscores - 1 : underscores);
                    underscores = 0;
                }

                if (
                    word.Length > 0
                    && char.IsUpper(character)
                    && (
                        char.IsLower(value[n - 1]) ||
                        (n + 1 < value.Length && char.IsLower(value[n + 1]))))
                    AppendPascalWord(output, word, ref hasWord);
                word.Append(character);
            }

            AppendPascalWord(output, word, ref hasWord);
            if (underscores > 0)
                output.Append('_', underscores);
            return output.ToString();
        }

        private static void AppendPascalWord(StringBuilder output, StringBuilder word, ref bool hasWord)
        {
            if (word.Length == 0)
                return;

            output.Append(char.ToUpperInvariant(word[0]));
            output.Append(word.ToString(1, word.Length - 1).ToLowerInvariant());
            word.Clear();
            hasWord = true;
        }

        private static void Add(List<string> words, StringBuilder word)
        {
            if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        private static string QuoteGoString(string value)
        {
            var output = new StringBuilder("\"");
            foreach (Rune rune in value.EnumerateRunes())
            {
                output.Append(
                    rune.Value switch
                    {
                        '\n' => "\\n",
                        '\r' => "\\r",
                        '\t' => "\\t",
                        '\\' => "\\\\",
                        '"' => "\\\"",
                        _ when rune.Value < 32 || rune.Value == 127 => $"\\x{rune.Value:x2}",
                        _ => rune.ToString(),
                    });
            }

            return output.Append('"').ToString();
        }
    }
}
