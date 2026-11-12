using Neotales.GoTemplate;
using Neotales.Sprig;

namespace Neotales.Docker.Cli.Compose
{
    /// <summary>
    /// Renders Compose source with the safe Sprig function set.
    /// </summary>
    public static class SprigCompose
    {
        /// <summary>
        /// Renders Go template actions in Compose source.
        /// </summary>
        /// <param name="source">The Compose file text.</param>
        /// <param name="filePath">The path recorded on template diagnostics.</param>
        /// <param name="environment">
        /// Values exposed as <c>.Env</c>. Null values are omitted.
        /// </param>
        /// <param name="projectName">
        /// The value exposed as <c>.Project</c>. Null becomes an empty string.
        /// </param>
        /// <returns>
        /// <paramref name="source"/> when it contains no template action.
        /// Otherwise, the rendered text.
        /// </returns>
        /// <exception cref="TemplateParseException">
        /// The template source is malformed.
        /// </exception>
        /// <exception cref="TemplateRenderException">
        /// The template could not be rendered.
        /// </exception>
        public static string Render(
            string source,
            string filePath,
            IReadOnlyDictionary<string, string?> environment,
            string? projectName)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(filePath);
            ArgumentNullException.ThrowIfNull(environment);
            if (!source.Contains("{{", StringComparison.Ordinal))
                return source;

            Template template = Template.Parse(
                source,
                new TemplateParseOptions
                {
                    Name = filePath,
                });
            TemplateValue root = TemplateValue.Map(
            [
                new KeyValuePair<string, TemplateValue>(
                    "Project",
                    TemplateValue.String(projectName ?? string.Empty)),
                new KeyValuePair<string, TemplateValue>(
                    "Env",
                    TemplateValue.MapStrings(StringValues(environment))),
            ]);
            return template.Render(root, SprigFunctions.CreateRenderOptions());
        }

        private static IEnumerable<KeyValuePair<string, string>> StringValues(
            IReadOnlyDictionary<string, string?> environment)
        {
            foreach (KeyValuePair<string, string?> pair in environment)
            {
                if (pair.Value is null)
                    continue;

                yield return new KeyValuePair<string, string>(pair.Key, pair.Value);
            }
        }
    }
}
