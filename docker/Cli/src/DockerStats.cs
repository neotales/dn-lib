using System.Globalization;
using System.Text.Json;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Formats one <c>docker stats</c> sample from a daemon statistics object.
    /// </summary>
    internal static class DockerStats
    {
        private static readonly string[] headers =
        [
            "CONTAINER ID",
            "NAME",
            "CPU %",
            "MEM USAGE / LIMIT",
            "MEM %",
            "NET I/O",
            "BLOCK I/O",
            "PIDS",
        ];

        /// <summary>Writes the <c>docker stats</c> header.</summary>
        /// <param name="console">The console to write to.</param>
        public static void WriteHeader(CliConsole console)
        {
            ArgumentNullException.ThrowIfNull(console);
            console.WriteLine(Format(headers));
        }

        /// <summary>Writes one statistics sample.</summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="sample">The daemon sample.</param>
        public static void WriteSample(CliConsole console, ContainerStatsResponse sample)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(sample);
            if (sample.CompactSample is ContainerStatsSample compact)
            {
                console.WriteLine(FormatSample(compact));
                return;
            }

            console.WriteLine(FormatSampleElements(sample));
        }

        /// <summary>Returns the eight <c>docker stats</c> cells.</summary>
        /// <param name="sample">The daemon sample.</param>
        /// <returns>Id, name, CPU, memory, memory percent, network, block, and pids.</returns>
        public static string[] Cells(ContainerStatsResponse sample)
        {
            ArgumentNullException.ThrowIfNull(sample);
            if (sample.CompactSample is ContainerStatsSample compact)
                return Cells(compact);

            return CellsFromElements(sample);
        }

        /// <summary>
        /// Writes one <c>docker stats</c> row.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="sample">The sample to render.</param>
        internal static void WriteSample(
            CliConsole console,
            ContainerStatsSample sample)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(sample);
            console.WriteLine(FormatSample(sample));
        }

        /// <summary>
        /// Returns the <c>docker stats</c> columns for a sample.
        /// </summary>
        /// <param name="sample">The sample to split into columns.</param>
        /// <returns>
        /// The eight columns in the order <c>docker stats</c> prints them: id,
        /// name, CPU, memory usage over limit, memory percentage, network,
        /// block I/O, and process count.
        /// </returns>
        /// <remarks>
        /// A memory limit of zero reports zero per cent rather than dividing by it.
        /// The daemon sends an unlimited container that way, and a row reading
        /// <c>NaN</c> is worse than a row reading zero.
        /// </remarks>
        internal static string[] Cells(ContainerStatsSample sample)
        {
            ArgumentNullException.ThrowIfNull(sample);
            return
            [
                ShortId(sample.Id),
                ContainerName(sample.Name, sample.Id),
                Percent(CpuPercent(sample)),
                DockerCliText.BinarySize(sample.MemoryUsage)
                    + " / "
                    + DockerCliText.BinarySize(sample.MemoryLimit),
                Percent(
                    sample.MemoryLimit > 0
                        ? sample.MemoryUsage * 100d / sample.MemoryLimit
                        : 0d),
                DockerCliText.HumanSize(sample.NetworkReceived)
                    + " / "
                    + DockerCliText.HumanSize(sample.NetworkSent),
                DockerCliText.HumanSize(sample.BlockRead)
                    + " / "
                    + DockerCliText.HumanSize(sample.BlockWrite),
                Text(sample.PidsCurrent),
            ];
        }

        private static string[] CellsFromElements(ContainerStatsResponse sample)
        {
            long memory = MemoryUsage(sample.MemoryStats);
            long limit = Long(sample.MemoryStats, "limit");
            (long read, long write) = BlockIo(sample.BlockIoStats);
            (long received, long sent) = NetworkIo(sample.Networks);
            return
            [
                ShortId(sample.Id),
                ContainerName(sample.Name, sample.Id),
                Percent(CpuPercent(sample.CpuStats, sample.PreviousCpuStats)),
                DockerCliText.BinarySize(memory)
                    + " / "
                    + DockerCliText.BinarySize(limit),
                Percent(limit > 0 ? memory * 100d / limit : 0d),
                DockerCliText.HumanSize(received)
                    + " / "
                    + DockerCliText.HumanSize(sent),
                DockerCliText.HumanSize(read)
                    + " / "
                    + DockerCliText.HumanSize(write),
                Text(Long(sample.PidsStats, "current")),
            ];
        }

        private static string FormatSample(ContainerStatsSample sample)
        {
            System.Text.StringBuilder builder = new();
            string memoryText = DockerCliText.BinarySize(sample.MemoryUsage)
                + " / "
                + DockerCliText.BinarySize(sample.MemoryLimit);
            string networkText = DockerCliText.HumanSize(sample.NetworkReceived)
                + " / "
                + DockerCliText.HumanSize(sample.NetworkSent);
            string blockText = DockerCliText.HumanSize(sample.BlockRead)
                + " / "
                + DockerCliText.HumanSize(sample.BlockWrite);
            string cpuText = Percent(CpuPercent(sample));
            string memoryPercentText = Percent(
                sample.MemoryLimit > 0
                    ? sample.MemoryUsage * 100d / sample.MemoryLimit
                    : 0d);

            AppendCell(builder, ShortId(sample.Id), 0);
            AppendCell(builder, ContainerName(sample.Name, sample.Id), 1);
            AppendCell(builder, cpuText, 2);
            AppendCell(builder, memoryText, 3);
            AppendCell(builder, memoryPercentText, 4);
            AppendCell(builder, networkText, 5);
            AppendCell(builder, blockText, 6);
            builder.Append(Text(sample.PidsCurrent));
            return builder.ToString();
        }

        private static string FormatSampleElements(ContainerStatsResponse sample)
        {
            System.Text.StringBuilder builder = new();
            JsonElement memoryStats = sample.MemoryStats;
            long memory = MemoryUsage(memoryStats);
            long limit = Long(memoryStats, "limit");
            (long read, long write) = BlockIo(sample.BlockIoStats);
            (long received, long sent) = NetworkIo(sample.Networks);

            AppendCell(builder, ShortId(sample.Id), 0);
            AppendCell(builder, ContainerName(sample.Name, sample.Id), 1);
            string memoryText = DockerCliText.BinarySize(memory)
                + " / "
                + DockerCliText.BinarySize(limit);
            string networkText = DockerCliText.HumanSize(received)
                + " / "
                + DockerCliText.HumanSize(sent);
            string blockText = DockerCliText.HumanSize(read)
                + " / "
                + DockerCliText.HumanSize(write);

            string cpuText = Percent(
                CpuPercent(sample.CpuStats, sample.PreviousCpuStats));
            string memoryPercentText = Percent(
                limit > 0 ? memory * 100d / limit : 0d);
            AppendCell(builder, cpuText, 2);
            AppendCell(builder, memoryText, 3);
            AppendCell(builder, memoryPercentText, 4);
            AppendCell(builder, networkText, 5);
            AppendCell(builder, blockText, 6);
            builder.Append(Text(Long(sample.PidsStats, "current")));
            return builder.ToString();
        }

        private static void AppendCell(
            System.Text.StringBuilder builder,
            string value,
            int index)
        {
            builder.Append(value);
            if (index == headers.Length - 1)
                return;

            int width = Math.Max(headers[index].Length + 3, 10);
            int padding = width - value.Length;
            if (padding > 0)
                builder.Append(' ', padding);
        }

        private static string Format(IReadOnlyList<string> cells)
        {
            System.Text.StringBuilder builder = new();
            int last = cells.Count - 1;
            for (int index = 0; index < cells.Count; index++)
            {
                if (index == last)
                {
                    builder.Append(cells[index]);
                    continue;
                }

                int width = Math.Max(headers[index].Length + 3, 10);
                builder.Append(cells[index].PadRight(width));
            }

            return builder.ToString();
        }

        private static double CpuPercent(ContainerStatsSample sample)
        {
            long online = sample.OnlineCpus > 0
                ? sample.OnlineCpus
                : sample.PercpuCount;
            long cpuDelta = sample.CpuTotal - sample.PreviousCpuTotal;
            long systemDelta = sample.SystemCpuUsage - sample.PreviousSystemCpuUsage;
            if (cpuDelta <= 0 || systemDelta <= 0 || online <= 0)
                return 0d;

            return cpuDelta * online * 100d / systemDelta;
        }

        private static double CpuPercent(JsonElement cpu, JsonElement previous)
        {
            long total = Nested(cpu, "cpu_usage", "total_usage");
            long previousTotal = Nested(previous, "cpu_usage", "total_usage");
            long system = Long(cpu, "system_cpu_usage");
            long previousSystem = Long(previous, "system_cpu_usage");
            long online = Long(cpu, "online_cpus");
            if (online <= 0)
                online = Count(cpu, "cpu_usage", "percpu_usage");

            long cpuDelta = total - previousTotal;
            long systemDelta = system - previousSystem;
            if (cpuDelta <= 0 || systemDelta <= 0 || online <= 0)
                return 0d;

            return cpuDelta * online * 100d / systemDelta;
        }

        private static long MemoryUsage(JsonElement memory)
        {
            long usage = Long(memory, "usage");
            if (memory.ValueKind != JsonValueKind.Object
                || !memory.TryGetProperty("stats", out JsonElement stats)
                || stats.ValueKind != JsonValueKind.Object)
            {
                return usage;
            }

            if (stats.TryGetProperty("total_inactive_file", out JsonElement cgroup1)
                && cgroup1.TryGetInt64(out long inactive)
                && inactive < usage)
            {
                return usage - inactive;
            }

            if (stats.TryGetProperty("inactive_file", out JsonElement cgroup2)
                && cgroup2.TryGetInt64(out long file)
                && file < usage)
            {
                return usage - file;
            }

            return usage;
        }

        private static (long received, long sent) NetworkIo(JsonElement networks)
        {
            if (networks.ValueKind != JsonValueKind.Object)
                return (0, 0);

            long received = 0;
            long sent = 0;
            foreach (JsonProperty property in networks.EnumerateObject())
            {
                received += Long(property.Value, "rx_bytes");
                sent += Long(property.Value, "tx_bytes");
            }

            return (received, sent);
        }

        private static (long read, long write) BlockIo(JsonElement block)
        {
            if (block.ValueKind != JsonValueKind.Object
                || !block.TryGetProperty(
                    "io_service_bytes_recursive",
                    out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                return (0, 0);
            }

            long read = 0;
            long write = 0;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                string operation = String(entry, "op");
                long value = Long(entry, "value");
                if (operation.Equals("read", StringComparison.OrdinalIgnoreCase))
                    read += value;
                else if (operation.Equals("write", StringComparison.OrdinalIgnoreCase))
                    write += value;
            }

            return (read, write);
        }

        private static long Nested(JsonElement element, string objectName, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(objectName, out JsonElement child))
            {
                return 0;
            }

            return Long(child, name);
        }

        private static long Count(JsonElement element, string objectName, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(objectName, out JsonElement child)
                || child.ValueKind != JsonValueKind.Object
                || !child.TryGetProperty(name, out JsonElement value)
                || value.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            return value.GetArrayLength();
        }

        private static long Long(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(name, out JsonElement value)
                || !value.TryGetInt64(out long number))
            {
                return 0;
            }

            return number;
        }

        private static string String(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(name, out JsonElement value)
                || value.ValueKind != JsonValueKind.String)
            {
                return string.Empty;
            }

            return value.GetString() ?? string.Empty;
        }

        private static string ContainerName(string name, string id)
        {
            string trimmed = name.TrimStart('/');
            if (!string.IsNullOrEmpty(trimmed))
                return trimmed;

            return ShortId(id);
        }

        private static string ShortId(string id)
        {
            const string prefix = "sha256:";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
                id = id[prefix.Length..];

            return id.Length <= 12 ? id : id[..12];
        }

        private static string Percent(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        private static string Text(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
