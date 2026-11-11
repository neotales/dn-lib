using System.Globalization;
using System.Text.Json;

using Neotales.GoTemplate;
using Neotales.Sprig;

using YamlDotNet.Serialization;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Renders a <c>*.gotmpl</c> Compose file to YAML.
    /// </summary>
    public static class ComposeGotmpl
    {
        /// <summary>
        /// Gets whether <paramref name="path"/> is a Go template Compose file.
        /// </summary>
        /// <param name="path">The compose file path.</param>
        /// <returns><see langword="true"/> when the path ends with <c>.gotmpl</c>.</returns>
        public static bool IsTemplate(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            return path.EndsWith(".gotmpl", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Renders <paramref name="source"/> when it contains a Go template action.
        /// </summary>
        /// <param name="source">The template text.</param>
        /// <param name="filePath">The path recorded on template diagnostics.</param>
        /// <param name="values">The mapping exposed as <c>.values</c>.</param>
        /// <param name="environment">The mapping exposed as <c>.env</c>.</param>
        /// <returns>The rendered YAML, or <paramref name="source"/> when it has no action.</returns>
        public static string Render(
            string source,
            string filePath,
            IReadOnlyDictionary<string, object?> values,
            IReadOnlyDictionary<string, string?> environment)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(environment);
            if (!source.Contains("{{", StringComparison.Ordinal))
                return source;

            Template template;
            try
            {
                template = Template.Parse(
                    source,
                    new TemplateParseOptions { Name = filePath });
            }
            catch (TemplateParseException exception)
            {
                throw new DockerConfigurationException(
                    $"Compose template '{filePath}' could not be parsed: {exception.Message}");
            }

            TemplateValue root = TemplateValue.Map(
            [
                new KeyValuePair<string, TemplateValue>("values", ToTemplate(values)),
                new KeyValuePair<string, TemplateValue>("env", EnvironmentMap(environment)),
            ]);
            try
            {
                return template.Render(root, SprigFunctions.CreateRenderOptions());
            }
            catch (TemplateRenderException exception)
            {
                throw new DockerConfigurationException(
                    $"Compose template '{filePath}' could not be rendered: {exception.Message}");
            }
        }

        /// <summary>
        /// Reads a JSON or YAML values file into a string-keyed map.
        /// </summary>
        /// <param name="content">The file text.</param>
        /// <param name="path">The path used to choose JSON or YAML and to report errors.</param>
        /// <returns>The values map. Nested maps use <see cref="Dictionary{TKey, TValue}"/>.</returns>
        public static Dictionary<string, object?> ParseValues(string content, string path)
        {
            ArgumentNullException.ThrowIfNull(content);
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (string.IsNullOrWhiteSpace(content))
                return new Dictionary<string, object?>(StringComparer.Ordinal);

            object? parsed = IsJson(content, path)
                ? ParseJson(content, path)
                : ParseYaml(content, path);
            if (parsed is null)
                return new Dictionary<string, object?>(StringComparer.Ordinal);

            if (parsed is not Dictionary<string, object?> map)
            {
                throw new DockerConfigurationException(
                    $"Values file '{path}' must be a mapping.");
            }

            return map;
        }

        /// <summary>
        /// Replaces <c>$</c> variables in rendered template text.
        /// Text without <c>$</c> is returned unchanged.
        /// </summary>
        /// <param name="source">The rendered Compose text.</param>
        /// <param name="path">The path used in expansion errors.</param>
        /// <param name="environment">The variables available to expansion.</param>
        /// <returns>The expanded text.</returns>
        public static string Expand(
            string source,
            string path,
            IReadOnlyDictionary<string, string?> environment)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            ArgumentNullException.ThrowIfNull(environment);
            if (!source.Contains('$', StringComparison.Ordinal))
                return source;

            try
            {
                return Neotales.Env.Expand(
                    source,
                    new Neotales.EnvExpandOptions
                    {
                        WindowsExpansion = false,
                        CommandSubstitution = false,
                        UnixAssignment = false,
                        UnixArgsExpansion = false,
                        GetVariable = key => environment.TryGetValue(key, out string? value)
                            ? value
                            : null,
                    });
            }
            catch (Neotales.EnvironmentException exception)
            {
                throw new DockerConfigurationException(
                    $"Compose environment expansion failed for '{path}': {exception.Message}");
            }
        }

        /// <summary>
        /// Copies <paramref name="incoming"/> onto <paramref name="target"/>.
        /// Nested maps merge. Other values replace the existing key.
        /// </summary>
        /// <param name="target">The map that receives values.</param>
        /// <param name="incoming">The map applied on top.</param>
        public static void Merge(
            Dictionary<string, object?> target,
            IReadOnlyDictionary<string, object?> incoming)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(incoming);
            foreach (KeyValuePair<string, object?> pair in incoming)
            {
                if (pair.Value is Dictionary<string, object?> child
                    && target.TryGetValue(pair.Key, out object? existing)
                    && existing is Dictionary<string, object?> current)
                {
                    Merge(current, child);
                    continue;
                }

                target[pair.Key] = pair.Value;
            }
        }

        private static bool IsJson(string content, string path)
        {
            if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                return true;

            if (path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
                return false;

            foreach (char character in content)
            {
                if (char.IsWhiteSpace(character))
                    continue;

                return character is '{' or '[';
            }

            return false;
        }

        private static object? ParseJson(string content, string path)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(content);
                return FromJson(document.RootElement);
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"Values file '{path}' is not valid JSON: {exception.Message}");
            }
        }

        private static object? ParseYaml(string content, string path)
        {
            try
            {
                object? parsed = new DeserializerBuilder()
                    .Build()
                    .Deserialize<object?>(content);
                return Normalize(parsed);
            }
            catch (Exception exception) when (exception is not DockerConfigurationException)
            {
                throw new DockerConfigurationException(
                    $"Values file '{path}' is not valid YAML: {exception.Message}");
            }
        }

        private static object? FromJson(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    Dictionary<string, object?> map = new(StringComparer.Ordinal);
                    foreach (JsonProperty property in element.EnumerateObject())
                        map[property.Name] = FromJson(property.Value);

                    return map;
                case JsonValueKind.Array:
                    List<object?> items = [];
                    foreach (JsonElement item in element.EnumerateArray())
                        items.Add(FromJson(item));

                    return items;
                case JsonValueKind.String:
                    return element.GetString();
                case JsonValueKind.True:
                    return true;
                case JsonValueKind.False:
                    return false;
                case JsonValueKind.Number:
                    if (element.TryGetInt64(out long whole))
                        return whole;

                    return element.GetDecimal();
                case JsonValueKind.Null:
                case JsonValueKind.Undefined:
                    return null;
                default:
                    return element.GetRawText();
            }
        }

        private static object? Normalize(object? value)
        {
            if (value is null or string or bool)
                return value;

            if (value is byte or sbyte or short or ushort or int or uint or long
                or float or double or decimal)
                return value;

            if (value is Dictionary<string, object?> typed)
                return typed;

            if (value is IDictionary<string, object> stringMap)
            {
                Dictionary<string, object?> map = new(StringComparer.Ordinal);
                foreach (KeyValuePair<string, object> pair in stringMap)
                    map[pair.Key] = Normalize(pair.Value);

                return map;
            }

            if (value is System.Collections.IDictionary dictionary)
            {
                Dictionary<string, object?> map = new(StringComparer.Ordinal);
                foreach (System.Collections.DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is not string key)
                    {
                        throw new DockerConfigurationException(
                            "Values maps must use string keys.");
                    }

                    map[key] = Normalize(entry.Value);
                }

                return map;
            }

            if (value is System.Collections.IEnumerable sequence)
            {
                List<object?> items = [];
                foreach (object? item in sequence)
                    items.Add(Normalize(item));

                return items;
            }

            return value;
        }

        private static TemplateValue ToTemplate(object? value)
        {
            if (value is null)
                return TemplateValue.Null;

            if (value is string text)
                return TemplateValue.String(text);

            if (value is bool flag)
                return TemplateValue.Boolean(flag);

            if (value is byte or sbyte or short or ushort or int or uint or long
                or float or double or decimal)
            {
                return TemplateValue.Number(
                    Convert.ToDecimal(value, CultureInfo.InvariantCulture));
            }

            if (value is Dictionary<string, object?> map)
                return TemplateValue.Map(Pairs(map));

            if (value is IReadOnlyDictionary<string, object?> readOnlyMap)
                return TemplateValue.Map(Pairs(readOnlyMap));

            if (value is System.Collections.IEnumerable sequence)
            {
                List<TemplateValue> items = [];
                foreach (object? item in sequence)
                    items.Add(ToTemplate(item));

                return TemplateValue.List(items);
            }

            return TemplateValue.String(
                Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }

        private static IEnumerable<KeyValuePair<string, TemplateValue>> Pairs(
            IEnumerable<KeyValuePair<string, object?>> map)
        {
            foreach (KeyValuePair<string, object?> pair in map)
                yield return new KeyValuePair<string, TemplateValue>(pair.Key, ToTemplate(pair.Value));
        }

        private static TemplateValue EnvironmentMap(
            IReadOnlyDictionary<string, string?> environment)
        {
            List<KeyValuePair<string, string>> pairs = [];
            foreach (KeyValuePair<string, string?> pair in environment)
            {
                if (pair.Value is null)
                    continue;

                pairs.Add(new KeyValuePair<string, string>(pair.Key, pair.Value));
            }

            return TemplateValue.MapStrings(pairs);
        }
    }
}
