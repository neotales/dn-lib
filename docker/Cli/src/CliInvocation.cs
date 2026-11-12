using System.CommandLine;
using System.CommandLine.Parsing;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Applies root flags that every command shares.
    /// </summary>
    internal static class CliInvocation
    {
        /// <summary>
        /// Reads <c>--raw-error</c> for the command about to run.
        /// </summary>
        /// <param name="parseResult">The parsed invocation.</param>
        public static void Apply(ParseResult parseResult)
        {
            ArgumentNullException.ThrowIfNull(parseResult);
            CliFailures.UseRawErrors(ReadRawError(parseResult));
        }

        private static bool ReadRawError(ParseResult parseResult)
        {
            CommandResult? current = parseResult.CommandResult;
            while (current is not null)
            {
                foreach (Option option in current.Command.Options)
                {
                    if (option is not Option<bool> rawError
                        || !string.Equals(
                            option.Name,
                            "--raw-error",
                            StringComparison.Ordinal))
                    {
                        continue;
                    }

                    return parseResult.GetValue(rawError);
                }

                current = current.Parent as CommandResult;
            }

            return false;
        }
    }
}
