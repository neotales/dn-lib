using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Runs one Engine call per name and keeps going after a daemon error.
    /// </summary>
    internal static class CliBatch
    {
        /// <summary>
        /// Invokes <paramref name="action"/> for each name.
        /// </summary>
        /// <param name="console">Where names and errors are written.</param>
        /// <param name="names">The objects to operate on, in command-line order.</param>
        /// <param name="action">The Engine call for one name.</param>
        /// <param name="cancellationToken">Cancels the remaining names.</param>
        /// <param name="failureSummary">
        /// Optional text printed before the failed names, including the colon.
        /// </param>
        /// <returns>0 when every name succeeded. Otherwise 1.</returns>
        public static async Task<int> EachAsync(
            CliConsole console,
            IEnumerable<string> names,
            Func<string, CancellationToken, Task> action,
            CancellationToken cancellationToken,
            string? failureSummary = null)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(names);
            ArgumentNullException.ThrowIfNull(action);

            List<string> failed = [];
            foreach (string name in names)
            {
                try
                {
                    await action(name, cancellationToken).ConfigureAwait(false);
                    console.WriteLine(name);
                }
                catch (DockerApiException exception)
                {
                    console.Error(CliFailures.Describe(exception));
                    failed.Add(name);
                }
            }

            if (failed.Count == 0)
                return 0;

            if (!string.IsNullOrEmpty(failureSummary))
                console.Error(failureSummary + string.Join(", ", failed));

            return 1;
        }
    }
}
