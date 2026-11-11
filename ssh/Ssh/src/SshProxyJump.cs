using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Neotales.Ssh
{

    /// <summary>
    /// Parses the OpenSSH <c>ProxyJump</c> and <c>ProxyCommand</c> forms into the
    /// hops and the command line a connection has to go through.
    /// </summary>
    internal static class SshProxyJump
    {
        /// <summary>One hop in a jump chain: an optional user, a host, and an optional port.</summary>
        /// <param name="User">The user to authenticate as, or <see langword="null"/> to use the default.</param>
        /// <param name="Host">The host to connect to.</param>
        /// <param name="Port">The port to connect to, or <see langword="null"/> to use 22.</param>
        internal readonly record struct Hop(string? User, string Host, int? Port);

        /// <summary>Parses a jump chain.</summary>
        /// <param name="value">The <c>ProxyJump</c> value, a comma separated list of hops.</param>
        /// <returns>
        /// The hops in the order they are traversed. The literal <c>none</c> yields an
        /// empty list, which is how OpenSSH writes "no jump".
        /// </returns>
        /// <exception cref="FormatException">A hop is empty, a bracket is unbalanced, or a port is not a number.</exception>
        public static IReadOnlyList<Hop> Parse(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            value = value.Trim();
            if (value.Equals("none", StringComparison.OrdinalIgnoreCase))
                return [];

            var hops = new List<Hop>();
            foreach (var part in Split(value))
            {
                if (part.Length == 0)
                    throw new FormatException("ProxyJump contains an empty hop.");

                hops.Add(ParseHop(part));
            }

            if (hops.Count == 0)
                throw new FormatException("ProxyJump does not contain a hop.");

            return hops;
        }

        /// <summary>Expands the percent tokens in a <c>ProxyCommand</c>.</summary>
        /// <param name="command">The command template, in which <c>%h</c>, <c>%p</c>, <c>%r</c> and <c>%%</c> are tokens.</param>
        /// <param name="host">The destination host, for <c>%h</c>.</param>
        /// <param name="port">The destination port, for <c>%p</c>.</param>
        /// <param name="username">The destination user, for <c>%r</c>.</param>
        /// <returns>The expanded command.</returns>
        public static string Expand(string command, string host, int port, string username)
        {
            var output = new StringBuilder(command.Length);
            for (var index = 0; index < command.Length; index++)
            {
                if (command[index] != '%' || index + 1 >= command.Length)
                {
                    output.Append(command[index]);
                    continue;
                }

                index++;
                switch (command[index])
                {
                    case 'h':
                        output.Append(host);
                        break;
                    case 'p':
                        output.Append(port.ToString(CultureInfo.InvariantCulture));
                        break;
                    case 'r':
                        output.Append(username);
                        break;
                    case '%':
                        output.Append('%');
                        break;
                    default:
                        output.Append('%');
                        output.Append(command[index]);
                        break;
                }
            }

            return output.ToString();
        }

        private static List<string> Split(string value)
        {
            var parts = new List<string>();
            var current = new StringBuilder();
            var brackets = 0;
            foreach (var character in value)
            {
                if (character == '[')
                    brackets++;
                else if (character == ']' && brackets > 0)
                    brackets--;

                if (character == ',' && brackets == 0)
                {
                    parts.Add(current.ToString().Trim());
                    current.Clear();
                    continue;
                }

                current.Append(character);
            }

            if (brackets != 0)
                throw new FormatException("ProxyJump contains an unbalanced host bracket.");

            parts.Add(current.ToString().Trim());
            return parts;
        }

        private static Hop ParseHop(string token)
        {
            if (token.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase))
                return ParseUri(token);

            var body = token;
            string? user = null;
            var at = token.IndexOf('@');
            if (at >= 0)
            {
                if (at != token.LastIndexOf('@'))
                    throw InvalidHop(token, "multiple '@' separators");

                user = token[..at];
                ValidateUser(user, token);
                body = token[(at + 1)..];
            }

            var endpoint = ParseEndpoint(body, token);
            return new Hop(user, endpoint.host, endpoint.port);
        }

        private static Hop ParseUri(string token)
        {
            const string prefix = "ssh://";
            var authority = token[prefix.Length..];
            if (authority.Length == 0)
                throw InvalidHop(token, "the URI authority is empty");
            if (authority.IndexOfAny(['/', '?', '#']) >= 0)
                throw InvalidHop(token, "a path, query, or fragment is not allowed");

            string? user = null;
            var at = authority.IndexOf('@');
            if (at >= 0)
            {
                if (at != authority.LastIndexOf('@'))
                    throw InvalidHop(token, "multiple '@' separators");

                user = DecodeUserInfo(authority[..at], token);
                authority = authority[(at + 1)..];
            }

            var endpoint = ParseEndpoint(authority, token);
            return new Hop(user, endpoint.host, endpoint.port);
        }

        private static string DecodeUserInfo(string value, string token)
        {
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] != '%')
                    continue;
                if (index + 2 >= value.Length || !Uri.IsHexDigit(value[index + 1]) || !Uri.IsHexDigit(value[index + 2]))
                    throw InvalidHop(token, "the URI userinfo contains invalid escaping");
                index += 2;
            }

            string decoded;
            try
            {
                decoded = Uri.UnescapeDataString(value);
            }
            catch (UriFormatException exception)
            {
                throw new FormatException($"ProxyJump hop '{token}' has invalid URI userinfo.", exception);
            }

            ValidateUser(decoded, token);
            return decoded;
        }

        /// <summary>
        /// The characters a hop's user name may not contain. A jump command is built
        /// by expanding a template and run through a process, so a user name that
        /// carries a shell metacharacter or a space is an injection into somebody
        /// else's command line, and this is where it is refused rather than quoted.
        /// </summary>
        private const string UserShellMetacharacters = "'`\";&<>|(){}";

        private static void ValidateUser(string user, string token)
        {
            if (user.Length == 0)
                throw InvalidHop(token, "the user is empty");
            if (user[0] == '-')
                throw InvalidHop(token, "the user is invalid");

            for (var index = 0; index < user.Length; index++)
            {
                var character = user[index];
                if (char.IsControl(character) || UserShellMetacharacters.Contains(character))
                    throw InvalidHop(token, "the user contains an invalid character");
                if (char.IsWhiteSpace(character) && index + 1 < user.Length && user[index + 1] == '-')
                    throw InvalidHop(token, "the user contains an invalid character");
                if (character == '\\' && index == user.Length - 1)
                    throw InvalidHop(token, "the user contains an invalid character");
            }
        }

        private static (string host, int? port) ParseEndpoint(string body, string token)
        {
            if (body.Length == 0)
                throw InvalidHop(token, "the host is empty");

            string host;
            string? portText = null;
            if (body.StartsWith('['))
            {
                var end = body.IndexOf(']');
                if (end <= 1 || end != body.LastIndexOf(']'))
                    throw InvalidHop(token, "the bracketed host is invalid");
                if (body.IndexOf('[', 1) >= 0)
                    throw InvalidHop(token, "the bracketed host is invalid");

                host = body[1..end];
                if (!IPAddress.TryParse(host, out var address) ||
                    address.AddressFamily != AddressFamily.InterNetworkV6)
                {
                    throw InvalidHop(token, "the bracketed host is not an IPv6 address");
                }

                var rest = body[(end + 1)..];
                if (rest.Length > 0)
                {
                    if (!rest.StartsWith(':'))
                        throw InvalidHop(token, "the text after the bracketed host is invalid");
                    portText = rest[1..];
                }
            }
            else
            {
                var colon = body.IndexOf(':');
                if (colon != body.LastIndexOf(':'))
                    throw InvalidHop(token, "an unbracketed IPv6 address is invalid");

                if (colon >= 0)
                {
                    host = body[..colon];
                    portText = body[(colon + 1)..];
                }
                else
                {
                    host = body;
                }
            }

            ValidateHost(host, token);
            int? port = portText is null ? null : ParsePort(portText, token);
            return (host, port);
        }

        private static void ValidateHost(string host, string token)
        {
            if (host.Length == 0)
                throw InvalidHop(token, "the host is empty");
            if (host.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)) ||
                host.IndexOfAny(['@', '/', '\\', '?', '#', '[', ']', '%', ',', ';']) >= 0)
            {
                throw InvalidHop(token, "the host contains an invalid character");
            }
        }

        private static int ParsePort(string value, string token)
        {
            if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var port) ||
                port is < 1 or > 65535)
            {
                throw InvalidHop(token, "the port is invalid");
            }

            return port;
        }

        private static FormatException InvalidHop(string token, string reason)
        {
            return new FormatException($"ProxyJump hop '{token}' is invalid: {reason}.");
        }
    }
}
