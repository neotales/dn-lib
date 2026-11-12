using System.Globalization;
using System.Text.RegularExpressions;

namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// Reads a completed fraction out of Docker progress text.
    /// </summary>
    public static partial class ProgressText
    {
        /// <summary>
        /// Parses the first <c>current/total</c> byte pair in <paramref name="texts"/>.
        /// </summary>
        /// <param name="texts">Progress strings, such as a Docker progress bar.</param>
        /// <returns>
        /// A fraction from 0 to 1, or <see langword="null"/> when no pair is present.
        /// </returns>
        public static double? Fraction(params string?[] texts)
        {
            ArgumentNullException.ThrowIfNull(texts);
            foreach (string? text in texts)
            {
                double? fraction = Parse(text);
                if (fraction is not null)
                    return fraction;
            }

            return null;
        }

        private static double? Parse(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            Match match = Bytes().Match(text);
            if (!match.Success)
                return null;

            double total = Scale(match.Groups[3].Value, match.Groups[4].Value);
            if (total <= 0)
                return null;

            double current = Scale(match.Groups[1].Value, match.Groups[2].Value);
            return Math.Clamp(current / total, 0d, 1d);
        }

        private static double Scale(string number, string unit)
        {
            double value = double.Parse(number, CultureInfo.InvariantCulture);
            double multiplier = unit.ToUpperInvariant() switch
            {
                "KB" => 1_000d,
                "MB" => 1_000_000d,
                "GB" => 1_000_000_000d,
                "TB" => 1_000_000_000_000d,
                _ => 1d,
            };
            return value * multiplier;
        }

        [GeneratedRegex(
            @"(\d+(?:\.\d+)?)\s*([kKmMgGtT]?B)\s*/\s*(\d+(?:\.\d+)?)\s*([kKmMgGtT]?B)",
            RegexOptions.CultureInvariant)]
        private static partial Regex Bytes();
    }
}
