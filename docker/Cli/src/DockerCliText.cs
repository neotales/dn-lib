using System.Globalization;
using System.Text;
using System.Text.Json;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Formats list output the way the Docker CLI tables do.
    /// </summary>
    internal static class DockerCliText
    {
        private static readonly string[] binaryUnits =
            ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

        private static readonly string[] decimalUnits =
            ["B", "kB", "MB", "GB", "TB", "PB", "EB", "ZB", "YB"];

        /// <summary>
        /// Returns one <c>docker ps</c> row.
        /// </summary>
        /// <param name="container">The container summary from the Engine.</param>
        /// <param name="now">The clock used for the created column.</param>
        /// <returns>The seven default <c>docker ps</c> cells.</returns>
        public static string[] ContainerCells(
            ContainerListResponse container,
            DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(container);
            return
            [
                ShortId(container.Id),
                ContainerImage(container.Image, container.ImageId),
                Quote(Ellipsis(container.Command, 20)),
                Ago(container.Created, now),
                string.IsNullOrEmpty(container.Status)
                    ? container.State
                    : container.Status,
                FormatPorts(container.Ports),
                ContainerName(container.Names),
            ];
        }

        /// <summary>
        /// Returns one <c>docker images</c> row per tag.
        /// </summary>
        /// <param name="image">The image summary from the Engine.</param>
        /// <param name="now">The clock used for the created column.</param>
        /// <returns>Rows of repository, tag, id, created, and size.</returns>
        public static IEnumerable<string[]> ImageRows(
            ImagesListResponse image,
            DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(image);
            string id = ShortId(image.Id);
            string created = image.Created <= 0
                ? "N/A"
                : Ago(image.Created, now);
            string size = HumanSize(image.Size);
            if (image.RepositoryTags.Count == 0)
            {
                if (image.RepositoryDigests.Count == 0)
                {
                    yield return ["<none>", "<none>", id, created, size];
                    yield break;
                }

                foreach (string digest in image.RepositoryDigests)
                {
                    int at = digest.IndexOf('@');
                    string repository = at > 0 ? digest[..at] : digest;
                    yield return [repository, "<none>", id, created, size];
                }

                yield break;
            }

            foreach (string tag in image.RepositoryTags)
            {
                (string repository, string version) = SplitTag(tag);
                yield return [repository, version, id, created, size];
            }
        }

        /// <summary>
        /// Returns one <c>docker history</c> row.
        /// </summary>
        /// <param name="entry">One layer history record.</param>
        /// <param name="now">The clock used for the created column.</param>
        /// <returns>Image, created, created-by, size, and comment.</returns>
        public static string[] HistoryCells(
            ImageHistoryResponse entry,
            DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(entry);
            string created = entry.Created <= 0
                ? "N/A"
                : Ago(entry.Created, now);
            return
            [
                HistoryId(entry.Id),
                created,
                Ellipsis(entry.CreatedBy, 45),
                HumanSize(entry.Size),
                entry.Comment,
            ];
        }

        /// <summary>
        /// Returns one <c>docker events</c> line.
        /// </summary>
        /// <param name="item">The event from the Engine.</param>
        /// <returns>Time, type, action, actor, and sorted attributes.</returns>
        public static string FormatEvent(DockerEventResponse item)
        {
            ArgumentNullException.ThrowIfNull(item);
            string id = item.Actor?.Id ?? string.Empty;
            string attributes = EventAttributes(item.Actor?.Attributes);
            string line = EventTime(item)
                + " "
                + item.Type
                + " "
                + item.Action
                + " "
                + id;
            if (attributes.Length == 0)
                return line;

            return line + " " + attributes;
        }

        /// <summary>
        /// Writes a Docker-style table. Columns are separated by three spaces.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="headers">The column titles.</param>
        /// <param name="rows">The body rows.</param>
        public static void WriteTable(
            CliConsole console,
            IReadOnlyList<string> headers,
            IReadOnlyList<string[]> rows)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(headers);
            ArgumentNullException.ThrowIfNull(rows);

            int count = headers.Count;
            int[] widths = new int[count];
            for (int index = 0; index < count; index++)
                widths[index] = headers[index].Length;

            foreach (string[] row in rows)
            {
                for (int index = 0; index < count; index++)
                {
                    if (row[index].Length > widths[index])
                        widths[index] = row[index].Length;
                }
            }

            console.WriteLine(FormatRow(headers, widths));
            foreach (string[] row in rows)
                console.WriteLine(FormatRow(row, widths));
        }

        /// <summary>
        /// Returns Docker's human duration plus <c> ago</c>.
        /// </summary>
        /// <param name="unixSeconds">A Unix timestamp in seconds.</param>
        /// <param name="now">The clock to subtract from.</param>
        /// <returns>Text such as <c>1 second ago</c>.</returns>
        public static string Ago(long unixSeconds, DateTimeOffset now)
        {
            DateTimeOffset created = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            return HumanDuration(now - created) + " ago";
        }

        /// <summary>
        /// Returns a binary size using Docker's <c>KiB</c> units.
        /// </summary>
        /// <param name="bytes">The size in bytes.</param>
        /// <returns>Text such as <c>384KiB</c> or <c>31.33GiB</c>.</returns>
        public static string BinarySize(long bytes)
        {
            double size = Math.Abs(bytes);
            ReadOnlySpan<string> units = binaryUnits;
            int index = 0;
            while (size >= 1024d && index < units.Length - 1)
            {
                size /= 1024d;
                index++;
            }

            string number = size.ToString("G4", CultureInfo.InvariantCulture);
            if (bytes < 0)
                number = "-" + number;

            return number + units[index];
        }

        /// <summary>
        /// Writes one raw Engine object the way <c>docker inspect</c> does.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="value">The daemon JSON object.</param>
        public static void WriteRawInspect(CliConsole console, JsonElement value)
        {
            WriteRawInspectAsync(console, value).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Writes one raw Engine object without buffering the formatted response.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="value">The daemon JSON object.</param>
        /// <param name="cancellationToken">A token that cancels output.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        public static async Task WriteRawInspectAsync(
            CliConsole console,
            JsonElement value,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(console);
            cancellationToken.ThrowIfCancellationRequested();

            if (console.Out is StreamWriter streamWriter)
            {
                await streamWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
                await WriteRawInspectArrayAsync(
                    value,
                    streamWriter.BaseStream,
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                streamWriter.Write('\n');
                await streamWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            using (TextWriterStream stream = new(console.Out, cancellationToken))
            {
                await WriteRawInspectArrayAsync(value, stream, cancellationToken)
                    .ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            console.Out.WriteLine();
            console.Out.Flush();
        }

        /// <summary>
        /// Returns a size in the same units Docker prints.
        /// </summary>
        /// <param name="bytes">The size in bytes.</param>
        /// <returns>Text such as <c>21.8kB</c> or <c>0B</c>.</returns>
        public static string HumanSize(long bytes)
        {
            double size = bytes;
            ReadOnlySpan<string> units = decimalUnits;
            int index = 0;
            while (size >= 1000d && index < units.Length - 1)
            {
                size /= 1000d;
                index++;
            }

            string number = size.ToString("G3", CultureInfo.InvariantCulture);
            return number + units[index];
        }

        private static async Task WriteRawInspectArrayAsync(
            JsonElement value,
            Stream destination,
            CancellationToken cancellationToken)
        {
            await using var writer = new Utf8JsonWriter(
                destination,
                new JsonWriterOptions
                {
                    Indented = true,
                    IndentSize = 4,
                    NewLine = "\n",
                });
            writer.WriteStartArray();
            value.WriteTo(writer);
            writer.WriteEndArray();
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private static string EventTime(DockerEventResponse item)
        {
            long nanos = item.TimeNanoseconds;
            if (nanos <= 0)
                nanos = item.Time * 1_000_000_000L;

            long seconds = Math.DivRem(nanos, 1_000_000_000L, out long fraction);
            if (fraction < 0)
            {
                seconds--;
                fraction += 1_000_000_000L;
            }

            DateTimeOffset stamp = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return stamp.UtcDateTime.ToString(
                    "yyyy-MM-dd'T'HH:mm:ss",
                    CultureInfo.InvariantCulture)
                + "."
                + fraction.ToString("D9", CultureInfo.InvariantCulture)
                + "Z";
        }

        private static string EventAttributes(
            IReadOnlyDictionary<string, string>? attributes)
        {
            if (attributes is null || attributes.Count == 0)
                return string.Empty;

            string[] keys = attributes.Keys
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();
            StringBuilder builder = new();
            builder.Append('(');
            for (int index = 0; index < keys.Length; index++)
            {
                if (index > 0)
                    builder.Append(", ");

                builder.Append(keys[index]);
                builder.Append('=');
                builder.Append(attributes[keys[index]]);
            }

            builder.Append(')');
            return builder.ToString();
        }

        private static string FormatRow(
            IReadOnlyList<string> cells,
            IReadOnlyList<int> widths)
        {
            StringBuilder builder = new();
            int last = cells.Count - 1;
            for (int index = 0; index < cells.Count; index++)
            {
                if (index == last)
                {
                    builder.Append(cells[index]);
                    continue;
                }

                int column = Math.Max(widths[index] + 3, 10);
                builder.Append(cells[index].PadRight(column));
            }

            return builder.ToString();
        }

        private static string ContainerImage(string image, string imageId)
        {
            if (string.IsNullOrEmpty(image))
                return "<no image>";

            if (ShortId(image) == ShortId(imageId) && ShortId(image).Length > 0)
                return ShortId(image);

            return image;
        }

        private static string ContainerName(IReadOnlyList<string> names)
        {
            foreach (string name in names)
            {
                string trimmed = name.TrimStart('/');
                if (!trimmed.Contains('/', StringComparison.Ordinal))
                    return trimmed;
            }

            return string.Empty;
        }

        private static string FormatPorts(IReadOnlyList<ContainerListPort> ports)
        {
            List<ContainerListPort> ordered = ports
                .OrderBy(port => port.PrivatePort)
                .ThenBy(port => port.Ip, StringComparer.Ordinal)
                .ThenBy(port => port.PublicPort)
                .ThenBy(port => port.Type, StringComparer.Ordinal)
                .ToList();
            List<string> exposed = [];
            List<string> published = [];
            foreach (ContainerListPort port in ordered)
            {
                string protocol = string.IsNullOrEmpty(port.Type)
                    ? "tcp"
                    : port.Type;
                string privatePort = port.PrivatePort.ToString(
                    CultureInfo.InvariantCulture);
                if (port.PublicPort > 0 && port.PublicPort != port.PrivatePort)
                {
                    published.Add(
                        HostEndpoint(port.Ip, port.PublicPort)
                        + "->"
                        + privatePort
                        + "/"
                        + protocol);
                    continue;
                }

                if (port.PublicPort > 0 && !string.IsNullOrEmpty(port.Ip))
                {
                    exposed.Add(
                        HostEndpoint(port.Ip, port.PublicPort)
                        + "->"
                        + privatePort
                        + "/"
                        + protocol);
                    continue;
                }

                exposed.Add(privatePort + "/" + protocol);
            }

            exposed.AddRange(published);
            return string.Join(", ", exposed);
        }

        private static string HostEndpoint(string ip, int port)
        {
            string text = port.ToString(CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(ip))
                return text;

            if (ip.Contains(':', StringComparison.Ordinal))
                return "[" + ip + "]:" + text;

            return ip + ":" + text;
        }

        private static (string repository, string tag) SplitTag(string reference)
        {
            int slash = reference.LastIndexOf('/');
            int colon = reference.LastIndexOf(':');
            if (colon <= slash)
                return (reference, "<none>");

            return (reference[..colon], reference[(colon + 1)..]);
        }

        private static string HistoryId(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "<missing>")
                return string.IsNullOrEmpty(id) ? "<missing>" : id;

            return ShortId(id);
        }

        private static string ShortId(string id)
        {
            const string prefix = "sha256:";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
                id = id[prefix.Length..];

            if (id.Length <= 12)
                return id;

            return id[..12];
        }

        private static string Ellipsis(string value, int maxDisplayWidth)
        {
            if (string.IsNullOrEmpty(value) || maxDisplayWidth <= 0)
                return string.Empty;

            if (maxDisplayWidth == 1)
                return value[..1];

            StringInfo info = new(value);
            if (info.LengthInTextElements <= maxDisplayWidth)
                return value;

            return info.SubstringByTextElements(0, maxDisplayWidth - 1) + "…";
        }

        private static string Quote(string value)
        {
            StringBuilder builder = new();
            builder.Append('"');
            foreach (char character in value)
            {
                switch (character)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (character < ' ')
                        {
                            builder.Append("\\x");
                            builder.Append(((int)character).ToString(
                                "x2",
                                CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(character);
                        }

                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }

        private static string HumanDuration(TimeSpan duration)
        {
            int seconds = (int)duration.TotalSeconds;
            if (seconds < 1)
                return "Less than a second";

            if (seconds == 1)
                return "1 second";

            if (seconds < 60)
                return Text(seconds) + " seconds";

            int minutes = (int)duration.TotalMinutes;
            if (minutes == 1)
                return "About a minute";

            if (minutes < 60)
                return Text(minutes) + " minutes";

            int hours = (int)(duration.TotalHours + 0.5d);
            if (hours == 1)
                return "About an hour";

            if (hours < 48)
                return Text(hours) + " hours";

            if (hours < 24 * 7 * 2)
                return Text(hours / 24) + " days";

            if (hours < 24 * 30 * 2)
                return Text(hours / 24 / 7) + " weeks";

            if (hours < 24 * 365 * 2)
                return Text(hours / 24 / 30) + " months";

            return Text((int)duration.TotalHours / 24 / 365) + " years";
        }

        private static string Text(int value)
            => value.ToString(CultureInfo.InvariantCulture);
    }
}
