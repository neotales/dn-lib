using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains a Docker container resource statistics sample.</summary>
    [JsonConverter(typeof(ContainerStatsResponseJsonConverter))]
    public sealed class ContainerStatsResponse
    {
        private string? cpuStatsJson;
        private string? memoryStatsJson;
        private string? previousCpuStatsJson;
        private string? networksJson;
        private string? blockIoStatsJson;
        private string? pidsStatsJson;
        private string? rawJson;
        private ContainerStatsSample? sample;

        /// <summary>Gets when Docker collected the sample.</summary>
        [JsonPropertyName("read")]
        public DateTimeOffset Read
        {
            get; init;
        }

        /// <summary>Gets the container name.</summary>
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the container ID.</summary>
        [JsonPropertyName("id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the raw CPU statistics object.</summary>
        [JsonPropertyName("cpu_stats")]
        public JsonElement CpuStats
        {
            get => this.GetElement("cpu_stats", this.cpuStatsJson);
            init => this.cpuStatsJson = ElementJson(value);
        }

        /// <summary>Gets the raw memory statistics object.</summary>
        [JsonPropertyName("memory_stats")]
        public JsonElement MemoryStats
        {
            get => this.GetElement("memory_stats", this.memoryStatsJson);
            init => this.memoryStatsJson = ElementJson(value);
        }

        /// <summary>Gets the previous CPU sample used to compute a percentage.</summary>
        [JsonPropertyName("precpu_stats")]
        public JsonElement PreviousCpuStats
        {
            get => this.GetElement("precpu_stats", this.previousCpuStatsJson);
            init => this.previousCpuStatsJson = ElementJson(value);
        }

        /// <summary>Gets per-interface network counters.</summary>
        [JsonPropertyName("networks")]
        public JsonElement Networks
        {
            get => this.GetElement("networks", this.networksJson);
            init => this.networksJson = ElementJson(value);
        }

        /// <summary>Gets block-device counters.</summary>
        [JsonPropertyName("blkio_stats")]
        public JsonElement BlockIoStats
        {
            get => this.GetElement("blkio_stats", this.blockIoStatsJson);
            init => this.blockIoStatsJson = ElementJson(value);
        }

        /// <summary>Gets process counters.</summary>
        [JsonPropertyName("pids_stats")]
        public JsonElement PidsStats
        {
            get => this.GetElement("pids_stats", this.pidsStatsJson);
            init => this.pidsStatsJson = ElementJson(value);
        }

        /// <summary>
        /// Gets the sample parsed out of the raw statistics document, or null when the daemon reported
        /// nothing this round.
        /// </summary>
        internal ContainerStatsSample? CompactSample
            => this.sample;

        /// <summary>
        /// Attaches the sample and the raw document the sample was read from.
        /// </summary>
        /// <param name="value">The value being written or read, already rendered as the wire
        ///     format wants it.</param>
        /// <param name="json">The raw document the sample was read from, kept so a caller can
        ///     read a field this model does not carry.</param>
        internal void Initialize(ContainerStatsSample value, string json)
        {
            this.sample = value;
            this.rawJson = json;
        }

        private static string? ElementJson(JsonElement value)
        {
            return value.ValueKind == JsonValueKind.Undefined
                ? null
                : value.GetRawText();
        }

        private JsonElement GetElement(string name, string? elementJson)
        {
            if (this.rawJson is not null)
            {
                JsonDocument document = JsonDocument.Parse(this.rawJson);
                return document.RootElement.TryGetProperty(name, out JsonElement value)
                    ? value
                    : default;
            }

            if (elementJson is null)
                return default;

            JsonDocument elementDocument = JsonDocument.Parse(elementJson);
            return elementDocument.RootElement;
        }
    }

    /// <summary>
    /// Reads a statistics response, keeping the raw document so a sample can still be read from it.
    /// </summary>
    internal sealed class ContainerStatsResponseJsonConverter : JsonConverter<ContainerStatsResponse>
    {
        /// <inheritdoc/>
        public override ContainerStatsResponse Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null!;

            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            JsonElement read = Property(root, "read");
            ContainerStatsResponse response = new()
            {
                Read = read.ValueKind == JsonValueKind.Undefined
                    ? default
                    : read.GetDateTimeOffset(),
                Name = StringProperty(root, "name"),
                Id = StringProperty(root, "id"),
            };
            response.Initialize(
                ContainerStatsSample.FromJson(root),
                root.GetRawText());
            return response;
        }

        /// <inheritdoc/>
        public override void Write(
            Utf8JsonWriter writer,
            ContainerStatsResponse value,
            JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("read", value.Read);
            writer.WriteString("name", value.Name);
            writer.WriteString("id", value.Id);
            WriteElement(writer, "cpu_stats", value.CpuStats);
            WriteElement(writer, "memory_stats", value.MemoryStats);
            WriteElement(writer, "precpu_stats", value.PreviousCpuStats);
            WriteElement(writer, "networks", value.Networks);
            WriteElement(writer, "blkio_stats", value.BlockIoStats);
            WriteElement(writer, "pids_stats", value.PidsStats);
            writer.WriteEndObject();
        }

        private static JsonElement Property(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement value)
                ? value
                : default;
        }

        private static string StringProperty(JsonElement root, string name)
        {
            JsonElement value = Property(root, name);
            return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? string.Empty
                : value.GetString() ?? string.Empty;
        }

        private static void WriteElement(
            Utf8JsonWriter writer,
            string name,
            JsonElement value)
        {
            writer.WritePropertyName(name);
            value.WriteTo(writer);
        }
    }

    /// <summary>
    /// Initializes a sample from the fields a statistics document carries.
    /// </summary>
    [JsonConverter(typeof(ContainerStatsSampleJsonConverter))]
    internal sealed class ContainerStatsSample
    {
        /// <summary>
        /// Gets when the sample was taken, which is how a caller drops a stale sample.
        /// </summary>
        public DateTimeOffset Read
        {
            get; init;
        }

        /// <summary>
        /// Gets the container name at the time of the sample.
        /// </summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the container id at the time of the sample.
        /// </summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets the cumulative CPU time, which only means something against the previous sample.
        /// </summary>
        public long CpuTotal
        {
            get; init;
        }

        /// <summary>
        /// Gets the cumulative CPU time the daemon reported in the sample before this one.
        /// </summary>
        public long PreviousCpuTotal
        {
            get; init;
        }

        /// <summary>
        /// Gets the host's cumulative CPU time, for the same reason.
        /// </summary>
        public long SystemCpuUsage
        {
            get; init;
        }

        /// <summary>
        /// Gets the host's cumulative CPU time from the sample before this one.
        /// </summary>
        public long PreviousSystemCpuUsage
        {
            get; init;
        }

        /// <summary>
        /// Gets how many CPUs the host had online when the sample was taken.
        /// </summary>
        public long OnlineCpus
        {
            get; init;
        }

        /// <summary>
        /// Gets how many per CPU entries the sample carried.
        /// </summary>
        public long PercpuCount
        {
            get; init;
        }

        /// <summary>
        /// Gets the container's memory use in bytes, cache included.
        /// </summary>
        public long MemoryUsage
        {
            get; init;
        }

        /// <summary>
        /// Gets the container's memory limit in bytes.
        /// </summary>
        public long MemoryLimit
        {
            get; init;
        }

        /// <summary>
        /// Gets the bytes received across the container's interfaces.
        /// </summary>
        public long NetworkReceived
        {
            get; init;
        }

        /// <summary>
        /// Gets the bytes sent across the container's interfaces.
        /// </summary>
        public long NetworkSent
        {
            get; init;
        }

        /// <summary>
        /// Gets the bytes read from block devices.
        /// </summary>
        public long BlockRead
        {
            get; init;
        }

        /// <summary>
        /// Gets the bytes written to block devices.
        /// </summary>
        public long BlockWrite
        {
            get; init;
        }

        /// <summary>
        /// Gets how many processes or threads the container is running.
        /// </summary>
        public long PidsCurrent
        {
            get; init;
        }

        /// <summary>
        /// Reads one sample out of a statistics document.
        /// </summary>
        /// <param name="root">The build context directory the archive is taken from.</param>
        /// <returns>The value the Engine returned.</returns>
        public static ContainerStatsSample FromJson(JsonElement root)
        {
            JsonElement cpu = Property(root, "cpu_stats");
            JsonElement previousCpu = Property(root, "precpu_stats");
            JsonElement memory = Property(root, "memory_stats");
            JsonElement networks = Property(root, "networks");
            JsonElement blockIo = Property(root, "blkio_stats");
            JsonElement pids = Property(root, "pids_stats");
            JsonElement read = Property(root, "read");
            return new ContainerStatsSample
            {
                Read = read.ValueKind == JsonValueKind.Undefined
                    ? default
                    : read.GetDateTimeOffset(),
                Name = StringProperty(root, "name"),
                Id = StringProperty(root, "id"),
                CpuTotal = Nested(cpu, "cpu_usage", "total_usage"),
                PreviousCpuTotal = Nested(previousCpu, "cpu_usage", "total_usage"),
                SystemCpuUsage = Long(cpu, "system_cpu_usage"),
                PreviousSystemCpuUsage = Long(previousCpu, "system_cpu_usage"),
                OnlineCpus = Long(cpu, "online_cpus"),
                PercpuCount = Count(cpu, "cpu_usage", "percpu_usage"),
                MemoryUsage = GetMemoryUsage(memory),
                MemoryLimit = Long(memory, "limit"),
                NetworkReceived = GetNetworkReceived(networks),
                NetworkSent = GetNetworkSent(networks),
                BlockRead = Block(blockIo, "read"),
                BlockWrite = Block(blockIo, "write"),
                PidsCurrent = Long(pids, "current"),
            };
        }

        private static long GetMemoryUsage(JsonElement memory)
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

        private static long GetNetworkReceived(JsonElement networks)
            => Network(networks, "rx_bytes");

        private static long GetNetworkSent(JsonElement networks)
            => Network(networks, "tx_bytes");

        private static long Network(JsonElement networks, string name)
        {
            if (networks.ValueKind != JsonValueKind.Object)
                return 0;

            long total = 0;
            foreach (JsonProperty property in networks.EnumerateObject())
                total += Long(property.Value, name);

            return total;
        }

        private static long Block(JsonElement block, string operation)
        {
            if (block.ValueKind != JsonValueKind.Object
                || !block.TryGetProperty(
                    "io_service_bytes_recursive",
                    out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            long total = 0;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (String(entry, "op").Equals(operation, StringComparison.OrdinalIgnoreCase))
                    total += Long(entry, "value");
            }

            return total;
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

        private static JsonElement Property(JsonElement root, string name)
        {
            return root.TryGetProperty(name, out JsonElement value)
                ? value
                : default;
        }

        private static string StringProperty(JsonElement root, string name)
        {
            JsonElement value = Property(root, name);
            return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? string.Empty
                : value.GetString() ?? string.Empty;
        }
    }

    /// <summary>
    /// Reads one statistics sample out of a document.
    /// </summary>
    internal sealed class ContainerStatsSampleJsonConverter : JsonConverter<ContainerStatsSample>
    {
        /// <inheritdoc/>
        public override ContainerStatsSample Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null!;

            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            return ContainerStatsSample.FromJson(document.RootElement);
        }

        /// <inheritdoc/>
        public override void Write(
            Utf8JsonWriter writer,
            ContainerStatsSample value,
            JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }
    }
}
