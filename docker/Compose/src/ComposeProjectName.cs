using System.Text;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Normalizes a Compose project name. Docker Compose lowercases the name, keeps
    /// only letters, digits, hyphens, and underscores, drops leading characters
    /// that cannot start a name, and falls back to "default" when nothing is left.
    /// </summary>
    internal static class ComposeProjectName
    {
        /// <summary>Sanitizes a name derived from a directory or file.</summary>
        /// <param name="name">The derived name.</param>
        /// <returns>A name that satisfies the project name pattern.</returns>
        internal static string Sanitize(string name)
        {
            var builder = new StringBuilder(name.Length);
            foreach (var character in name.ToLowerInvariant())
            {
                if (char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
                    builder.Append(character);
            }

            var sanitized = builder.ToString().TrimStart('-', '_');
            return sanitized.Length == 0 ? "default" : sanitized;
        }
    }
}
