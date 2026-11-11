using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.Compose
{

    /// <summary>Defines the source of a top-level Compose config or secret.</summary>
    public enum ComposeFileResourceSource
    {
        /// <summary>Use a resource that already exists outside the project.</summary>
        External,

        /// <summary>Read the resource from a file.</summary>
        File,

        /// <summary>Read the resource from an environment variable.</summary>
        Environment,

        /// <summary>Inline the resource content.</summary>
        Content,
    }

    /// <summary>Describes a top-level Compose config or secret.</summary>
    /// <param name="Source">
    /// Whether the resource's material comes from a file, the environment or inline content.
    /// </param>
    /// <param name="Value">
    /// The literal the document spells the resource with.
    /// </param>
    public sealed record ComposeFileResourceDefinition(
        ComposeFileResourceSource Source,
        string? Value = null);

    /// <summary>Describes the long syntax for a published service port.</summary>
    public sealed record ComposePortMapping(
        int Target,
        int? Published = null,
        string Protocol = "tcp",
        string? HostIp = null);

    /// <summary>Describes the long syntax for a service volume.</summary>
    public sealed record ComposeVolumeMapping(
        ComposeMountType Type,
        string? Source,
        string Target,
        bool ReadOnly = false);

    /// <summary>Defines a typed service health check.</summary>
    public sealed record ComposeHealthcheckDefinition(
        IReadOnlyList<string> Test,
        TimeSpan? Interval = null,
        TimeSpan? Timeout = null,
        TimeSpan? StartPeriod = null,
        TimeSpan? StartInterval = null,
        int? Retries = null,
        bool Disable = false);

    /// <summary>Defines the supported service-level resource limits.</summary>
    public sealed record ComposeResourceLimits(
        decimal? Cpus = null,
        long? MemoryLimit = null,
        long? MemoryReservation = null,
        long? PidsLimit = null,
        long? CpuShares = null,
        long? CpuPeriod = null,
        long? CpuQuota = null,
        string? CpuSet = null);

    /// <summary>Target document shape for generated Compose files.</summary>
    public enum ComposeFileTarget
    {
        /// <summary>Generate a current Compose Specification file for local use.</summary>
        LocalSpecification,

        /// <summary>Generate a Compose 3.8 file suitable for stack deploy planning.</summary>
        SwarmStack,
    }

    /// <summary>Builds a cacheable Compose source file in code.</summary>
    public sealed class ComposeFileBuilder
    {
        private readonly Dictionary<string, Value> root = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Value> services = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Value> volumes = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Value> networks = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Value> configs = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Value> secrets = new(StringComparer.Ordinal);

        private ComposeFileBuilder(ComposeFileTarget target)
        {
            this.Target = target;
            if (target == ComposeFileTarget.SwarmStack)
                this.root["version"] = Value.Scalar("3.8");
        }

        /// <summary>Gets the document target.</summary>
        public ComposeFileTarget Target
        {
            get;
        }

        /// <summary>Creates a Compose Specification file builder.</summary>
        /// <returns>The builder.</returns>
        public static ComposeFileBuilder Local()
            => new(ComposeFileTarget.LocalSpecification);

        /// <summary>Creates a Compose 3.8 stack file builder.</summary>
        /// <returns>The builder.</returns>
        public static ComposeFileBuilder Stack()
            => new(ComposeFileTarget.SwarmStack);

        /// <summary>Sets the Compose project name.</summary>
        /// <param name="name">The project name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithName(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.root["name"] = Value.Scalar(name);
            return this;
        }

        /// <summary>Sets an explicit file version.</summary>
        /// <param name="version">The version string.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithVersion(string version)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(version);
            this.root["version"] = Value.Scalar(version);
            return this;
        }

        /// <summary>Adds or updates one service.</summary>
        /// <param name="name">The service name.</param>
        /// <param name="configure">The service configuration.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithService(
            string name,
            Action<ComposeServiceFileBuilder> configure)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(configure);
            var builder = new ComposeServiceFileBuilder(name, this.Target);
            if (this.services.TryGetValue(name, out var existing))
                builder.Import(existing);
            configure(builder);
            this.services[name] = builder.Build();
            return this;
        }

        /// <summary>Adds a top-level volume.</summary>
        /// <param name="name">The volume name.</param>
        /// <param name="driver">Optional volume driver.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithVolume(string name, string? driver = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.volumes[name] = OptionalDriver(driver);
            return this;
        }

        /// <summary>Adds a top-level network.</summary>
        /// <param name="name">The network name.</param>
        /// <param name="driver">Optional network driver.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithNetwork(string name, string? driver = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.networks[name] = OptionalDriver(driver);
            return this;
        }

        /// <summary>Adds a top-level config definition.</summary>
        /// <param name="name">The config resource name.</param>
        /// <param name="resource">The config source.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithConfig(
            string name,
            ComposeFileResourceDefinition resource)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(resource);
            ValidateStackResource(this.Target, resource, "config");
            ValidateResourceValue(resource);
            this.configs[name] = ResourceValue(resource);
            return this;
        }

        /// <summary>Adds a top-level secret definition.</summary>
        /// <param name="name">The secret resource name.</param>
        /// <param name="resource">The secret source.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithSecret(
            string name,
            ComposeFileResourceDefinition resource)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(resource);
            if (resource.Source == ComposeFileResourceSource.Content)
                throw new DockerConfigurationException("A secret cannot be sourced from content.");
            ValidateStackResource(this.Target, resource, "secret");
            ValidateResourceValue(resource);
            this.secrets[name] = ResourceValue(resource);
            return this;
        }

        /// <summary>Adds an <c>x-</c> extension field with a string value.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(string name, string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return this.WithExtensionValue(name, Value.Scalar(value));
        }

        /// <summary>Adds an <c>x-</c> extension field with a boolean value.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(string name, bool value)
            => this.WithExtensionValue(name, Value.Boolean(value));

        /// <summary>Adds an <c>x-</c> extension field with an integer value.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(string name, long value)
            => this.WithExtensionValue(name, Value.Number(value));

        /// <summary>Adds an <c>x-</c> extension field with a decimal value.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(string name, decimal value)
            => this.WithExtensionValue(name, Value.Number(value));

        /// <summary>Adds an <c>x-</c> extension field with a string sequence.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(
            string name,
            IEnumerable<string> value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return this.WithExtensionValue(
                name,
                Value.Sequence(value.Select(Value.Scalar)));
        }

        /// <summary>Adds an <c>x-</c> extension field with a string mapping.</summary>
        /// <param name="name">The extension key.</param>
        /// <param name="value">The extension value.</param>
        /// <returns>The builder instance.</returns>
        public ComposeFileBuilder WithExtension(
            string name,
            IReadOnlyDictionary<string, string> value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return this.WithExtensionValue(
                name,
                Value.Mapping(value.ToDictionary(
                    pair => pair.Key,
                    pair => Value.Scalar(pair.Value),
                    StringComparer.Ordinal)));
        }

        /// <summary>Builds and parses the generated YAML into a document.</summary>
        /// <param name="filePath">Path recorded on diagnostics.</param>
        /// <returns>The parsed document.</returns>
        public ComposeDocument BuildDocument(string filePath = "compose.yaml")
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            return ComposeDocument.Parse(this.ToYaml(), filePath);
        }

        /// <summary>Renders a cacheable Compose YAML file.</summary>
        /// <returns>The YAML text.</returns>
        public string ToYaml()
        {
            var builder = new StringBuilder();
            WriteYaml(builder, Value.Mapping(this.Materialize()), 0);
            return builder.ToString();
        }

        /// <summary>Renders a cacheable Compose JSON file.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
                WriteJson(writer, Value.Mapping(this.Materialize()));
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        /// <summary>Writes a cacheable Compose YAML file.</summary>
        /// <param name="path">The target path.</param>
        public void WriteYaml(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            File.WriteAllText(path, this.ToYaml());
        }

        /// <summary>Writes a cacheable Compose JSON file.</summary>
        /// <param name="path">The target path.</param>
        public void WriteJson(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            File.WriteAllText(path, this.ToJson());
        }

        private static void ValidateStackResource(
            ComposeFileTarget target,
            ComposeFileResourceDefinition resource,
            string resourceType)
        {
            if (target == ComposeFileTarget.SwarmStack &&
                resource.Source is not (ComposeFileResourceSource.External or ComposeFileResourceSource.File))
            {
                throw new DockerConfigurationException(
                    $"Stack {resourceType} resources support only file and external sources.");
            }
        }

        private static void ValidateResourceValue(ComposeFileResourceDefinition resource)
        {
            if (resource.Source == ComposeFileResourceSource.External)
            {
                if (resource.Value is not null)
                    throw new DockerConfigurationException("An external resource cannot have a source value.");
                return;
            }

            if (string.IsNullOrWhiteSpace(resource.Value))
            {
                throw new DockerConfigurationException(
                    $"A {resource.Source.ToString().ToLowerInvariant()} resource requires a value.");
            }
        }

        private static Value ResourceValue(ComposeFileResourceDefinition resource)
        {
            var mapping = new Dictionary<string, Value>(StringComparer.Ordinal);
            if (resource.Source == ComposeFileResourceSource.External)
            {
                mapping["external"] = Value.Boolean(true);
                return Value.Mapping(mapping);
            }

            mapping[resource.Source.ToString().ToLowerInvariant()] = Value.Scalar(resource.Value);
            return Value.Mapping(mapping);
        }

        private static Value OptionalDriver(string? driver)
        {
            if (string.IsNullOrWhiteSpace(driver))
                return Value.Mapping(new Dictionary<string, Value>(StringComparer.Ordinal));
            return Value.Mapping(new Dictionary<string, Value>(StringComparer.Ordinal)
            {
                ["driver"] = Value.Scalar(driver),
            });
        }

        private static void WriteYaml(StringBuilder builder, Value value, int depth)
        {
            if (value.Kind == ValueKind.Mapping)
            {
                foreach (var item in value.MappingValue)
                {
                    Indent(builder, depth);
                    builder.Append(EscapeKey(item.Key));
                    if (item.Value.Kind == ValueKind.Scalar)
                    {
                        builder.Append(": ");
                        WriteYamlScalar(builder, item.Value.ScalarValue);
                        builder.Append('\n');
                        continue;
                    }

                    if (item.Value.Kind == ValueKind.Mapping
                        && item.Value.MappingValue.Count == 0)
                    {
                        builder.Append(": {}\n");
                        continue;
                    }

                    builder.Append(":\n");
                    WriteYaml(builder, item.Value, depth + 1);
                }

                return;
            }

            if (value.Kind == ValueKind.Sequence)
            {
                foreach (var item in value.SequenceValue)
                {
                    Indent(builder, depth);
                    builder.Append("- ");
                    if (item.Kind == ValueKind.Scalar)
                    {
                        WriteYamlScalar(builder, item.ScalarValue);
                        builder.Append('\n');
                        continue;
                    }

                    if (item.Kind == ValueKind.Mapping && item.MappingValue.Count == 0)
                    {
                        builder.Append("{}\n");
                        continue;
                    }

                    builder.Append('\n');
                    WriteYaml(builder, item, depth + 1);
                }
            }
        }

        private static void WriteYamlScalar(StringBuilder builder, string? value)
        {
            if (value is null)
            {
                builder.Append("null");
                return;
            }

            builder.Append('"');
            foreach (var item in value)
            {
                if (item is '"' or '\\')
                    builder.Append('\\');
                builder.Append(item);
            }

            builder.Append('"');
        }

        private static string EscapeKey(string key)
            => key.All(item => char.IsLetterOrDigit(item) || item is '_' or '-' or '.')
                ? key
                : '"' + key.Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("\"", "\\\"", StringComparison.Ordinal) + '"';

        private static void WriteJson(Utf8JsonWriter writer, Value value)
        {
            if (value.Kind == ValueKind.Scalar)
            {
                if (value.ScalarType == ComposeFileBuilder.ValueScalarType.Boolean)
                    writer.WriteBooleanValue(bool.Parse(value.ScalarValue!));
                else if (value.ScalarType == ComposeFileBuilder.ValueScalarType.Number)
                    writer.WriteNumberValue(decimal.Parse(value.ScalarValue!, CultureInfo.InvariantCulture));
                else
                    writer.WriteStringValue(value.ScalarValue);
                return;
            }

            if (value.Kind == ValueKind.Sequence)
            {
                writer.WriteStartArray();
                foreach (var item in value.SequenceValue)
                    WriteJson(writer, item);
                writer.WriteEndArray();
                return;
            }

            writer.WriteStartObject();
            foreach (var item in value.MappingValue)
            {
                writer.WritePropertyName(item.Key);
                WriteJson(writer, item.Value);
            }

            writer.WriteEndObject();
        }

        private static void Indent(StringBuilder builder, int depth)
            => builder.Append(' ', depth * 2);

        private ComposeFileBuilder WithExtensionValue(string name, Value value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (!name.StartsWith("x-", StringComparison.Ordinal))
                throw new DockerConfigurationException("Compose extensions must start with 'x-'.");
            this.root[name] = value;
            return this;
        }

        private Dictionary<string, Value> Materialize()
        {
            var materialized = new Dictionary<string, Value>(this.root, StringComparer.Ordinal);
            materialized["services"] = Value.Mapping(this.services);
            if (this.volumes.Count != 0)
                materialized["volumes"] = Value.Mapping(this.volumes);
            if (this.networks.Count != 0)
                materialized["networks"] = Value.Mapping(this.networks);
            if (this.configs.Count != 0)
                materialized["configs"] = Value.Mapping(this.configs);
            if (this.secrets.Count != 0)
                materialized["secrets"] = Value.Mapping(this.secrets);
            return materialized;
        }

        /// <summary>
        /// Which shape a value being written has.
        /// </summary>
        internal enum ValueKind
        {

            /// <summary>
            /// The value is a single scalar.
            /// </summary>
            Scalar,

            /// <summary>
            /// The value is a sequence of values.
            /// </summary>
            Sequence,

            /// <summary>
            /// The value is a mapping of values.
            /// </summary>
            Mapping,
        }

        /// <summary>
        /// Which scalar a value being written holds, because `true` and `1` are not the same document.
        /// </summary>
        internal enum ValueScalarType
        {

            /// <summary>
            /// The scalar is text, or a value with no more specific type.
            /// </summary>
            String,

            /// <summary>
            /// The scalar is a number, written in invariant culture.
            /// </summary>
            Number,

            /// <summary>
            /// The scalar is `true` or `false`.
            /// </summary>
            Boolean,
        }

        /// <summary>
        /// A Compose value while a document is being built: a scalar, a sequence or a mapping.
        /// </summary>
        internal sealed class Value
        {
            private Value(string? scalar, ValueScalarType scalarType = ValueScalarType.String)
            {
                this.Kind = ValueKind.Scalar;
                this.ScalarValue = scalar;
                this.ScalarType = scalarType;
                this.SequenceValue = [];
                this.MappingValue = new Dictionary<string, Value>(StringComparer.Ordinal);
            }

            private Value(IReadOnlyList<Value> sequence)
            {
                this.Kind = ValueKind.Sequence;
                this.ScalarValue = null;
                this.SequenceValue = sequence;
                this.MappingValue = new Dictionary<string, Value>(StringComparer.Ordinal);
            }

            private Value(IReadOnlyDictionary<string, Value> mapping)
            {
                this.Kind = ValueKind.Mapping;
                this.ScalarValue = null;
                this.SequenceValue = [];
                this.MappingValue = mapping;
            }

            /// <summary>
            /// Gets which shape this value has.
            /// </summary>
            internal ValueKind Kind
            {
                get;
            }

            /// <summary>
            /// Gets the scalar text, or null when this value is not a scalar.
            /// </summary>
            internal string? ScalarValue
            {
                get;
            }

            /// <summary>
            /// Gets which kind of scalar this is, so `true` and `1` stay distinguishable in the rendered
            /// document.
            /// </summary>
            internal ValueScalarType ScalarType
            {
                get;
            }

            /// <summary>
            /// Gets the sequence items, empty when this value is not a sequence.
            /// </summary>
            internal IReadOnlyList<Value> SequenceValue
            {
                get;
            }

            /// <summary>
            /// Gets the mapping entries, empty when this value is not a mapping.
            /// </summary>
            internal IReadOnlyDictionary<string, Value> MappingValue
            {
                get;
            }

            /// <summary>
            /// A string scalar, which is how every scalar other than a number or a boolean is written.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Scalar(string? value)
                => new(value);

            /// <summary>
            /// A numeric scalar, written in invariant culture so the document does not depend on the
            /// machine's locale.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Number(long value)
                => new(value.ToString(CultureInfo.InvariantCulture), ValueScalarType.Number);

            /// <summary>
            /// A numeric scalar, written in invariant culture so the document does not depend on the
            /// machine's locale.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Number(decimal value)
                => new(value.ToString(CultureInfo.InvariantCulture), ValueScalarType.Number);

            /// <summary>
            /// A boolean scalar, written as `true` or `false`.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Boolean(bool value)
                => new(value ? "true" : "false", ValueScalarType.Boolean);

            /// <summary>
            /// A sequence of values.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Sequence(IEnumerable<Value> value)
                => new(value.ToArray());

            /// <summary>
            /// A mapping of values, with keys compared ordinally.
            /// </summary>
            /// <param name="value">
            /// The value the attribute is set to.
            /// </param>
            /// <returns>
            /// The requested value.
            /// </returns>
            internal static Value Mapping(IReadOnlyDictionary<string, Value> value)
                => new(new Dictionary<string, Value>(value, StringComparer.Ordinal));
        }
    }

    /// <summary>Builds one service entry for <see cref="ComposeFileBuilder"/>.</summary>
    public sealed class ComposeServiceFileBuilder
    {
        private readonly Dictionary<string, ComposeFileBuilder.Value> service = new(StringComparer.Ordinal);

        private readonly Dictionary<string, ComposeFileBuilder.Value> environment = new(StringComparer.Ordinal);

        private readonly List<ComposeFileBuilder.Value> ports = [];

        private readonly List<ComposeFileBuilder.Value> volumes = [];

        private readonly List<ComposeFileBuilder.Value> profiles = [];

        private readonly List<ComposeFileBuilder.Value> dependsOn = [];

        private readonly Dictionary<string, List<ComposeFileBuilder.Value>> networks = new(
            StringComparer.Ordinal);

        private readonly List<ComposeFileBuilder.Value> configs = [];

        private readonly List<ComposeFileBuilder.Value> secrets = [];

        private readonly ComposeFileTarget target;

        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeServiceFileBuilder"/> class. Creates a
        /// builder for one service entry.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="target">
        /// The path inside the container, or the host path a bind mount reads from.
        /// </param>
        internal ComposeServiceFileBuilder(string name, ComposeFileTarget target)
        {
            this.Name = name;
            this.target = target;
        }

        /// <summary>Gets the service name.</summary>
        public string Name
        {
            get;
        }

        /// <summary>Sets the image.</summary>
        /// <param name="image">The image reference.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithImage(string image)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(image);
            this.service["image"] = ComposeFileBuilder.Value.Scalar(image);
            return this;
        }

        /// <summary>Sets a local build context. Not valid for stack files.</summary>
        /// <param name="context">The build context path.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithBuild(string context)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(context);
            if (this.target == ComposeFileTarget.SwarmStack)
            {
                throw new DockerConfigurationException(
                    "Build contexts are not emitted into Compose stack files.");
            }

            this.service["build"] = ComposeFileBuilder.Value.Scalar(context);
            return this;
        }

        /// <summary>Sets the pull policy.</summary>
        /// <param name="policy">The pull policy.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithPullPolicy(string policy)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(policy);
            this.service["pull_policy"] = ComposeFileBuilder.Value.Scalar(policy);
            return this;
        }

        /// <summary>Sets the restart policy.</summary>
        /// <param name="restart">The restart policy.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithRestart(string restart)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(restart);
            this.service["restart"] = ComposeFileBuilder.Value.Scalar(restart);
            return this;
        }

        /// <summary>Adds one command argument.</summary>
        /// <param name="arguments">Command arguments.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithCommand(params string[] arguments)
        {
            ArgumentNullException.ThrowIfNull(arguments);
            this.service["command"] = ComposeFileBuilder.Value.Sequence(
                arguments.Select(ComposeFileBuilder.Value.Scalar));
            return this;
        }

        /// <summary>Adds or replaces one environment variable.</summary>
        /// <param name="name">The environment variable name.</param>
        /// <param name="value">The value, or null.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithEnvironment(string name, string? value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.environment[name] = ComposeFileBuilder.Value.Scalar(value);
            return this;
        }

        /// <summary>Adds or replaces environment variables.</summary>
        /// <param name="values">The environment values. A null value passes the variable through.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithEnvironment(
            IReadOnlyDictionary<string, string?> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            foreach (var value in values)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value.Key);
                this.environment[value.Key] = ComposeFileBuilder.Value.Scalar(value.Value);
            }

            return this;
        }

        /// <summary>Adds a network and its optional service aliases.</summary>
        /// <param name="network">The top-level network name.</param>
        /// <param name="aliases">Additional names for the service on this network.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithNetwork(string network, params string[] aliases)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(network);
            ArgumentNullException.ThrowIfNull(aliases);
            if (aliases.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Network aliases cannot be empty.", nameof(aliases));
            if (!this.networks.TryGetValue(network, out var values))
            {
                values = [];
                this.networks[network] = values;
            }

            foreach (var alias in aliases.Where(alias =>
                !values.Any(value => value.ScalarValue == alias)))
            {
                values.Add(ComposeFileBuilder.Value.Scalar(alias));
            }

            return this;
        }

        /// <summary>Adds a config reference in long syntax.</summary>
        /// <param name="source">The top-level config name.</param>
        /// <param name="target">The optional path inside the service container.</param>
        /// <param name="readOnly">Whether the config is mounted read-only.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithConfig(
            string source,
            string? target = null,
            bool readOnly = true)
        {
            return this.WithResourceReference(this.configs, source, target, readOnly);
        }

        /// <summary>Adds a secret reference in long syntax.</summary>
        /// <param name="source">The top-level secret name.</param>
        /// <param name="target">The optional path inside the service container.</param>
        /// <param name="readOnly">Whether the secret is mounted read-only.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithSecret(
            string source,
            string? target = null,
            bool readOnly = true)
        {
            return this.WithResourceReference(this.secrets, source, target, readOnly);
        }

        /// <summary>Adds a port mapping string.</summary>
        /// <param name="port">The port mapping.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithPort(string port)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(port);
            this.ports.Add(ComposeFileBuilder.Value.Scalar(port));
            return this;
        }

        /// <summary>Adds a typed port mapping in long syntax.</summary>
        /// <param name="port">The port mapping.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithPort(ComposePortMapping port)
        {
            ArgumentNullException.ThrowIfNull(port);
            if (port.Target is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), "Target port must be from 1 to 65535.");
            if (port.Published is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), "Published port must be from 1 to 65535.");
            if (port.Protocol is not ("tcp" or "udp"))
                throw new ArgumentException("Port protocol must be tcp or udp.", nameof(port));
            if (port.HostIp is not null && string.IsNullOrWhiteSpace(port.HostIp))
                throw new ArgumentException("Host IP cannot be empty.", nameof(port));
            var mapping = new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal)
            {
                ["target"] = ComposeFileBuilder.Value.Number(port.Target),
            };
            if (port.Published is not null)
                mapping["published"] = ComposeFileBuilder.Value.Number(port.Published.Value);
            if (port.Protocol.Length != 0)
                mapping["protocol"] = ComposeFileBuilder.Value.Scalar(port.Protocol);
            if (port.HostIp is not null)
                mapping["host_ip"] = ComposeFileBuilder.Value.Scalar(port.HostIp);
            this.ports.Add(ComposeFileBuilder.Value.Mapping(mapping));
            return this;
        }

        /// <summary>Adds a volume mapping string.</summary>
        /// <param name="volume">The volume mapping.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithVolume(string volume)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(volume);
            this.volumes.Add(ComposeFileBuilder.Value.Scalar(volume));
            return this;
        }

        /// <summary>Adds a typed volume mapping in long syntax.</summary>
        /// <param name="volume">The volume mapping.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithVolume(ComposeVolumeMapping volume)
        {
            ArgumentNullException.ThrowIfNull(volume);
            if (!Enum.IsDefined(volume.Type))
                throw new ArgumentException("Volume type is invalid.", nameof(volume));
            ArgumentException.ThrowIfNullOrWhiteSpace(volume.Target, nameof(volume.Target));
            if (volume.Type != ComposeMountType.Tmpfs && string.IsNullOrWhiteSpace(volume.Source))
                throw new ArgumentException("Bind and named volumes require a source.", nameof(volume));
            var mapping = new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal)
            {
                ["type"] = ComposeFileBuilder.Value.Scalar(volume.Type.ToString().ToLowerInvariant()),
                ["target"] = ComposeFileBuilder.Value.Scalar(volume.Target),
                ["read_only"] = ComposeFileBuilder.Value.Boolean(volume.ReadOnly),
            };
            if (volume.Source is not null)
                mapping["source"] = ComposeFileBuilder.Value.Scalar(volume.Source);
            this.volumes.Add(ComposeFileBuilder.Value.Mapping(mapping));
            return this;
        }

        /// <summary>Adds a profile.</summary>
        /// <param name="profile">The profile name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithProfile(string profile)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(profile);
            this.profiles.Add(ComposeFileBuilder.Value.Scalar(profile));
            return this;
        }

        /// <summary>Adds a dependency.</summary>
        /// <param name="service">The dependency service name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithDependsOn(string service)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            this.dependsOn.Add(ComposeFileBuilder.Value.Scalar(service));
            return this;
        }

        /// <summary>Sets a typed health check.</summary>
        /// <param name="healthcheck">The health check definition.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithHealthcheck(
            ComposeHealthcheckDefinition healthcheck)
        {
            ArgumentNullException.ThrowIfNull(healthcheck);
            if (!healthcheck.Disable && healthcheck.Test.Count == 0)
                throw new ArgumentException("A health check requires a test command.", nameof(healthcheck));
            if (healthcheck.Test.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Health check test arguments cannot be empty.", nameof(healthcheck));
            if (healthcheck.Disable && healthcheck.Test.Count != 0)
                throw new ArgumentException("A disabled health check cannot have a test command.", nameof(healthcheck));
            ValidateDuration(healthcheck.Interval, nameof(healthcheck.Interval));
            ValidateDuration(healthcheck.Timeout, nameof(healthcheck.Timeout));
            ValidateDuration(healthcheck.StartPeriod, nameof(healthcheck.StartPeriod));
            ValidateDuration(healthcheck.StartInterval, nameof(healthcheck.StartInterval));
            if (healthcheck.Retries is < 0)
                throw new ArgumentOutOfRangeException(nameof(healthcheck), "Health check retries cannot be negative.");
            var mapping = new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal);
            if (!healthcheck.Disable)
            {
                mapping["test"] = ComposeFileBuilder.Value.Sequence(
                    healthcheck.Test.Select(ComposeFileBuilder.Value.Scalar));
            }

            AddDuration(mapping, "interval", healthcheck.Interval);
            AddDuration(mapping, "timeout", healthcheck.Timeout);
            AddDuration(mapping, "start_period", healthcheck.StartPeriod);
            AddDuration(mapping, "start_interval", healthcheck.StartInterval);
            if (healthcheck.Retries is not null)
                mapping["retries"] = ComposeFileBuilder.Value.Number(healthcheck.Retries.Value);
            if (healthcheck.Disable)
                mapping["disable"] = ComposeFileBuilder.Value.Boolean(true);
            this.service["healthcheck"] = ComposeFileBuilder.Value.Mapping(mapping);
            return this;
        }

        /// <summary>Sets service-level CPU and memory limits.</summary>
        /// <param name="resources">The supported resource limits.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithResources(ComposeResourceLimits resources)
        {
            ArgumentNullException.ThrowIfNull(resources);
            if (resources.Cpus is <= 0)
                throw new ArgumentOutOfRangeException(nameof(resources), "CPUs must be positive.");
            if (resources.MemoryLimit is < 0 || resources.MemoryReservation is < 0 ||
                resources.PidsLimit is < 0 || resources.CpuShares is <= 0 ||
                resources.CpuPeriod is <= 0 || resources.CpuQuota is <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(resources));
            }

            if (resources.CpuSet is not null &&
                !System.Text.RegularExpressions.Regex.IsMatch(
                    resources.CpuSet,
                    "^[0-9]+([,-][0-9]+)*$",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            {
                throw new ArgumentException("CPU set must contain comma-separated CPU indexes.", nameof(resources));
            }

            AddNumber(this.service, "cpus", resources.Cpus);
            AddNumber(this.service, "mem_limit", resources.MemoryLimit);
            AddNumber(this.service, "mem_reservation", resources.MemoryReservation);
            AddNumber(this.service, "pids_limit", resources.PidsLimit);
            AddNumber(this.service, "cpu_shares", resources.CpuShares);
            AddNumber(this.service, "cpu_period", resources.CpuPeriod);
            AddNumber(this.service, "cpu_quota", resources.CpuQuota);
            if (resources.CpuSet is not null)
                this.service["cpuset"] = ComposeFileBuilder.Value.Scalar(resources.CpuSet);
            return this;
        }

        /// <summary>Sets deploy replicas for local scaling or Swarm deployment.</summary>
        /// <param name="replicas">The replica count.</param>
        /// <returns>The builder instance.</returns>
        public ComposeServiceFileBuilder WithDeployReplicas(int replicas)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(replicas);

            this.service["deploy"] = ComposeFileBuilder.Value.Mapping(
                new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal)
                {
                    ["replicas"] = ComposeFileBuilder.Value.Number(replicas),
                });
            return this;
        }

        /// <summary>
        /// Copies every field of a parsed mapping into this service, so a caller can edit a document it
        /// did not write.
        /// </summary>
        /// <param name="value">
        /// The value the attribute is set to.
        /// </param>
        internal void Import(ComposeFileBuilder.Value value)
        {
            if (value.Kind != ComposeFileBuilder.ValueKind.Mapping)
                return;
            this.service.Clear();
            foreach (var item in value.MappingValue)
                this.service[item.Key] = item.Value;
            this.ImportMapping("environment", this.environment);
            this.ImportSequence("ports", this.ports);
            this.ImportSequence("volumes", this.volumes);
            this.ImportSequence("profiles", this.profiles);
            this.ImportSequence("depends_on", this.dependsOn);
            this.ImportSequence("configs", this.configs);
            this.ImportSequence("secrets", this.secrets);
            this.ImportNetworks();
        }

        /// <summary>
        /// Renders the service entry as a mapping.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal ComposeFileBuilder.Value Build()
        {
            if (this.environment.Count != 0)
                this.service["environment"] = ComposeFileBuilder.Value.Mapping(this.environment);
            if (this.ports.Count != 0)
                this.service["ports"] = ComposeFileBuilder.Value.Sequence(this.ports);
            if (this.volumes.Count != 0)
                this.service["volumes"] = ComposeFileBuilder.Value.Sequence(this.volumes);
            if (this.profiles.Count != 0)
                this.service["profiles"] = ComposeFileBuilder.Value.Sequence(this.profiles);
            if (this.dependsOn.Count != 0)
                this.service["depends_on"] = ComposeFileBuilder.Value.Sequence(this.dependsOn);
            if (this.networks.Count != 0)
            {
                var mapping = this.networks.ToDictionary(
                    item => item.Key,
                    item => item.Value.Count == 0
                        ? ComposeFileBuilder.Value.Mapping(
                            new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal))
                        : ComposeFileBuilder.Value.Mapping(
                            new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal)
                            {
                                ["aliases"] = ComposeFileBuilder.Value.Sequence(item.Value),
                            }),
                    StringComparer.Ordinal);
                this.service["networks"] = ComposeFileBuilder.Value.Mapping(mapping);
            }

            if (this.configs.Count != 0)
                this.service["configs"] = ComposeFileBuilder.Value.Sequence(this.configs);
            if (this.secrets.Count != 0)
                this.service["secrets"] = ComposeFileBuilder.Value.Sequence(this.secrets);
            return ComposeFileBuilder.Value.Mapping(this.service);
        }

        private static void ValidateDuration(TimeSpan? duration, string parameterName)
        {
            if (duration?.Ticks < 0)
                throw new ArgumentOutOfRangeException(parameterName, "Duration cannot be negative.");
            if (duration?.Ticks > long.MaxValue / 100L)
                throw new ArgumentOutOfRangeException(parameterName, "Duration is too large.");
        }

        private static void AddDuration(
            Dictionary<string, ComposeFileBuilder.Value> mapping,
            string name,
            TimeSpan? duration)
        {
            if (duration is not null)
            {
                mapping[name] = ComposeFileBuilder.Value.Scalar(
                    (duration.Value.Ticks * 100L).ToString(CultureInfo.InvariantCulture) + "ns");
            }
        }

        private static void AddNumber(
            Dictionary<string, ComposeFileBuilder.Value> mapping,
            string name,
            long? value)
        {
            if (value is not null)
                mapping[name] = ComposeFileBuilder.Value.Number(value.Value);
        }

        private static void AddNumber(
            Dictionary<string, ComposeFileBuilder.Value> mapping,
            string name,
            decimal? value)
        {
            if (value is not null)
                mapping[name] = ComposeFileBuilder.Value.Number(value.Value);
        }

        private ComposeServiceFileBuilder WithResourceReference(
            List<ComposeFileBuilder.Value> references,
            string source,
            string? target,
            bool readOnly)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source);
            if (target is not null && string.IsNullOrWhiteSpace(target))
                throw new ArgumentException("Resource target cannot be empty.", nameof(target));
            var mapping = new Dictionary<string, ComposeFileBuilder.Value>(StringComparer.Ordinal)
            {
                ["source"] = ComposeFileBuilder.Value.Scalar(source),
            };
            if (target is not null)
                mapping["target"] = ComposeFileBuilder.Value.Scalar(target);
            if (!readOnly)
                mapping["read_only"] = ComposeFileBuilder.Value.Boolean(false);
            references.Add(ComposeFileBuilder.Value.Mapping(mapping));
            return this;
        }

        private void ImportMapping(
            string name,
            Dictionary<string, ComposeFileBuilder.Value> destination)
        {
            destination.Clear();
            if (!this.service.TryGetValue(name, out var value) ||
                value.Kind != ComposeFileBuilder.ValueKind.Mapping)
            {
                return;
            }

            this.service.Remove(name);
            foreach (var item in value.MappingValue)
                destination[item.Key] = item.Value;
        }

        private void ImportSequence(string name, List<ComposeFileBuilder.Value> destination)
        {
            destination.Clear();
            if (!this.service.TryGetValue(name, out var value) ||
                value.Kind != ComposeFileBuilder.ValueKind.Sequence)
            {
                return;
            }

            this.service.Remove(name);
            destination.AddRange(value.SequenceValue);
        }

        private void ImportNetworks()
        {
            this.networks.Clear();
            if (!this.service.TryGetValue("networks", out var value) ||
                value.Kind != ComposeFileBuilder.ValueKind.Mapping)
            {
                return;
            }

            this.service.Remove("networks");
            foreach (var network in value.MappingValue)
            {
                var aliases = new List<ComposeFileBuilder.Value>();
                if (network.Value.Kind == ComposeFileBuilder.ValueKind.Mapping &&
                    network.Value.MappingValue.TryGetValue("aliases", out var configured) &&
                    configured.Kind == ComposeFileBuilder.ValueKind.Sequence)
                {
                    aliases.AddRange(configured.SequenceValue);
                }

                this.networks[network.Key] = aliases;
            }
        }
    }
}
