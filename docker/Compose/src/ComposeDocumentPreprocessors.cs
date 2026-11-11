namespace Neotales.Docker.Compose
{

    /// <summary>Creates deterministic caller-owned Compose document preprocessors.</summary>
    public static class ComposeDocumentPreprocessors
    {

        /// <summary>
        /// Creates a preprocessor that expands values from the supplied mapping only. It never reads or
        /// changes the process environment, runs commands, or expands command-line arguments.
        /// </summary>
        /// <param name="values">
        /// The values keyed by environment variable name.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeDocumentPreprocessor ExpandEnvironment(IReadOnlyDictionary<string, string?> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return (source, _) => Neotales.Env.Expand(
                source,
                new Neotales.EnvExpandOptions
                {
                    WindowsExpansion = false,
                    CommandSubstitution = false,
                    UnixAssignment = false,
                    UnixArgsExpansion = false,
                    GetVariable = key => values.TryGetValue(key, out var value) ? value : null,
                });
        }
    }
}
