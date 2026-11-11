using Neotales.DotEnv;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Collects Compose files and CLI-style inputs, then builds an executor
    /// that already holds the resolved project.
    /// </summary>
    public sealed class ComposeAppBuilder
    {
        private readonly List<Source> sources = [];

        private readonly List<ComposeDocumentPreprocessor> preprocessors = [];

        private readonly List<DotEnvSource> dotEnvSources = [];

        private readonly List<string> valuesFiles = [];

        private readonly HashSet<string> profiles = new(StringComparer.Ordinal);

        private readonly HashSet<string> services = new(StringComparer.Ordinal);

        private Dictionary<string, string?> environment = new(StringComparer.Ordinal);

        private string? projectName;

        private string? projectDirectory;

        private ComposeValidationMode validationMode = ComposeValidationMode.Default;

        private ComposeParseMode parseMode = ComposeParseMode.Strict;

        private ComposeEnvExpansionOptions expansionOptions = new();

        private Func<string, string?>? urlResolver;

        private bool swarmDeploy;

        private ComposeExecutionOptions executionOptions = new();

        private ComposePlanOptions? planOptions;

        private DockerContextResolverOptions? contextOptions;

        private DockerClientOptions? clientOptions;

        /// <summary>Adds a Compose file. The file is read when an executor is built.</summary>
        /// <param name="path">The compose file path.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddFile(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            this.sources.Add(new Source(path, null, null));
            return this;
        }

        /// <summary>Adds a Compose file. The file is read when an executor is built.</summary>
        /// <param name="path">The compose file path.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithFile(string path)
            => this.AddFile(path);

        /// <summary>Adds Compose YAML that is already in memory.</summary>
        /// <param name="yaml">The compose document text.</param>
        /// <param name="filePath">The path recorded for diagnostics and includes.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddYaml(string yaml, string filePath = "compose.yaml")
        {
            ArgumentNullException.ThrowIfNull(yaml);
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            this.sources.Add(new Source(filePath, yaml, null));
            return this;
        }

        /// <summary>Adds Compose YAML that is already in memory.</summary>
        /// <param name="yaml">The compose document text.</param>
        /// <param name="filePath">The path recorded for diagnostics and includes.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithYaml(string yaml, string filePath = "compose.yaml")
            => this.AddYaml(yaml, filePath);

        /// <summary>Adds Compose JSON that is already in memory.</summary>
        /// <param name="json">The Compose document text.</param>
        /// <param name="filePath">The path recorded for diagnostics and includes.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddJson(string json, string filePath = "compose.json")
        {
            ArgumentNullException.ThrowIfNull(json);
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            this.sources.Add(new Source(filePath, json, null));
            return this;
        }

        /// <summary>
        /// Adds a document written as Compose JSON. It is parsed by the same reader as a YAML file, so
        /// the two forms resolve identically.
        /// </summary>
        /// <param name="json">
        /// The document text. It is parsed as Compose JSON, not as YAML.
        /// </param>
        /// <param name="filePath">
        /// The path the text came from, used for diagnostics and never resolved against the file
        /// system.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithJson(string json, string filePath = "compose.json")
            => this.AddJson(json, filePath);

        /// <summary>Adds Compose YAML from a caller-owned readable stream.</summary>
        /// <param name="stream">The caller-owned stream to snapshot without closing it.</param>
        /// <param name="filePath">The path recorded for diagnostics and includes.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddStream(Stream stream, string filePath = "compose.yaml")
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (!stream.CanRead)
            {
                throw new ArgumentException(
                    "The Compose source stream must be readable.",
                    nameof(stream));
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            this.sources.Add(new Source(filePath, ReadText(stream), null));
            return this;
        }

        /// <summary>Adds an already parsed Compose document.</summary>
        /// <param name="document">The parsed document.</param>
        /// <param name="filePath">The path used when later files reference this source.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddDocument(
            ComposeDocument document,
            string filePath = "compose.yaml")
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            this.sources.Add(new Source(filePath, null, Rebase(document, filePath)));
            return this;
        }

        /// <summary>Adds a dotenv file to the interpolation environment.</summary>
        /// <param name="path">The dotenv path. A trailing '?' makes the file optional.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddDotEnv(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            this.dotEnvSources.Add(new DotEnvSource(path, null));
            return this;
        }

        /// <summary>Adds dotenv content to the interpolation environment.</summary>
        /// <param name="content">The dotenv content.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddDotEnvContent(string content)
        {
            ArgumentNullException.ThrowIfNull(content);
            this.dotEnvSources.Add(new DotEnvSource(null, content));
            return this;
        }

        /// <summary>Adds dotenv content from a caller-owned readable stream.</summary>
        /// <param name="stream">The caller-owned stream to snapshot without closing it.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder AddDotEnvStream(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (!stream.CanRead)
            {
                throw new ArgumentException(
                    "The dotenv source stream must be readable.",
                    nameof(stream));
            }

            this.dotEnvSources.Add(new DotEnvSource(null, ReadText(stream)));
            return this;
        }

        /// <summary>
        /// Sets one environment variable for the project, as if the document had declared it.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="value">
        /// The value the attribute is set to.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddEnv(string name, string? value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.environment[name] = value;
            return this;
        }

        /// <summary>
        /// Adds several environment variables at once, replacing any earlier value for the same name.
        /// </summary>
        /// <param name="values">
        /// The values keyed by environment variable name.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddEnvironment(IReadOnlyDictionary<string, string?> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            foreach (var pair in values)
                this.AddEnv(pair.Key, pair.Value);
            return this;
        }

        /// <summary>
        /// Adds a JSON or YAML values file for <c>.gotmpl</c> Compose files. The file is ignored when
        /// no Compose file ends with <c>.gotmpl</c>.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddValuesFile(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            this.valuesFiles.Add(path);
            return this;
        }

        /// <summary>
        /// Adds a text transformation applied to the document before it is parsed.
        /// </summary>
        /// <param name="preprocessor">
        /// Deterministic text transformation applied to the document before it is parsed.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddPreprocessor(ComposeDocumentPreprocessor preprocessor)
        {
            ArgumentNullException.ThrowIfNull(preprocessor);
            this.preprocessors.Add(preprocessor);
            return this;
        }

        /// <summary>Sets a resolver for URL-backed environment values.</summary>
        /// <param name="resolver">The resolver, or null to disable URL resolution.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithUrlResolver(Func<string, string?>? resolver)
        {
            this.urlResolver = resolver;
            return this;
        }

        /// <summary>
        /// Sets how `${NAME}` references in the document are expanded.
        /// </summary>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithEnvExpansion(ComposeEnvExpansionOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.expansionOptions = options;
            return this;
        }

        /// <summary>Sets the Compose project name.</summary>
        /// <param name="name">The project name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithProjectName(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            this.projectName = name;
            return this;
        }

        /// <summary>
        /// Sets the project directory that relative paths are resolved against.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithProject(string name)
            => this.WithProjectName(name);

        /// <summary>
        /// Sets the project directory that relative paths are resolved against, and returns the
        /// builder.
        /// </summary>
        /// <param name="directory">
        /// The directory the project is resolved in.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithProjectDirectory(string directory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
            this.projectDirectory = directory;
            return this;
        }

        /// <summary>Selects a Docker context when the builder creates a client.</summary>
        /// <param name="contextName">The Docker context name.</param>
        /// <param name="configDirectory">Optional Docker configuration directory.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithContext(
            string contextName,
            string? configDirectory = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(contextName);
            this.contextOptions = new DockerContextResolverOptions
            {
                ContextName = contextName,
                ConfigDirectory = configDirectory,
            };
            this.clientOptions = null;
            return this;
        }

        /// <summary>
        /// Selects a named Docker context as the source of the endpoint and credentials.
        /// </summary>
        /// <param name="contextName">
        /// The name of the compose context whose endpoint, credentials and TLS settings the client is
        /// created from.
        /// </param>
        /// <param name="configDirectory">
        /// The directory relative env_file and include paths are resolved against. Null resolves them
        /// against each source's own directory.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithDockerContext(
            string contextName,
            string? configDirectory = null)
            => this.WithContext(contextName, configDirectory);

        /// <summary>Sets Docker endpoint and context resolution options.</summary>
        /// <param name="options">The context resolution options.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithContextResolution(
            DockerContextResolverOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.contextOptions = options;
            this.clientOptions = null;
            return this;
        }

        /// <summary>Sets the exact client options used by facade overloads.</summary>
        /// <param name="options">The Docker client options.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithClientOptions(DockerClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.clientOptions = options;
            this.contextOptions = null;
            return this;
        }

        /// <summary>
        /// Sets the options the builder-created Docker client is constructed from and returns the
        /// builder.
        /// </summary>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder WithDockerClientOptions(DockerClientOptions options)
            => this.WithClientOptions(options);

        /// <summary>
        /// Replaces the interpolation environment. Process environment is not read.
        /// </summary>
        /// <param name="environment">Values available to interpolation and env files.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithEnvironment(
            IReadOnlyDictionary<string, string?> environment)
        {
            ArgumentNullException.ThrowIfNull(environment);
            this.environment = new Dictionary<string, string?>(
                environment,
                StringComparer.Ordinal);
            return this;
        }

        /// <summary>Enables one Compose profile.</summary>
        /// <param name="profile">The profile name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithProfile(string profile)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(profile);
            this.profiles.Add(profile);
            return this;
        }

        /// <summary>
        /// Activates one Compose profile and returns the builder.
        /// </summary>
        /// <param name="profile">
        /// The profile name, matched case-sensitively as the Compose specification requires.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddProfile(string profile)
            => this.WithProfile(profile);

        /// <summary>Limits the project to one service.</summary>
        /// <param name="service">The service name.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithService(string service)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            this.services.Add(service);
            return this;
        }

        /// <summary>
        /// Keeps only the named service and returns the builder.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddService(string service)
            => this.WithService(service);

        /// <summary>Enables the supplied Compose profiles.</summary>
        /// <param name="values">The profile names.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithProfiles(IEnumerable<string> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            foreach (var profile in values)
                this.WithProfile(profile);
            return this;
        }

        /// <summary>
        /// Activates several Compose profiles at once and returns the builder.
        /// </summary>
        /// <param name="values">
        /// The values keyed by environment variable name.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddProfiles(IEnumerable<string> values)
            => this.WithProfiles(values);

        /// <summary>Selects the supplied Compose services.</summary>
        /// <param name="values">The service names.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithServices(IEnumerable<string> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            foreach (var service in values)
                this.WithService(service);
            return this;
        }

        /// <summary>
        /// Keeps only the named services and returns the builder.
        /// </summary>
        /// <param name="values">
        /// The values keyed by environment variable name.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeAppBuilder AddServices(IEnumerable<string> values)
            => this.WithServices(values);

        /// <summary>Selects how unknown and unsupported keys are diagnosed.</summary>
        /// <param name="mode">The validation mode. Default still reports unknown keys.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithValidationMode(ComposeValidationMode mode)
        {
            this.validationMode = mode;
            return this;
        }

        /// <summary>Selects how unknown top-level keys are parsed.</summary>
        /// <param name="mode">Strict preserves keys for CP3023; Ignore removes them.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithParseMode(ComposeParseMode mode)
        {
            this.parseMode = mode;
            return this;
        }

        /// <summary>Parses the vetted deploy subset while resolving.</summary>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithSwarmDeploy()
        {
            this.swarmDeploy = true;
            return this;
        }

        /// <summary>Sets local execution options copied onto the local executor.</summary>
        /// <param name="options">The execution options.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithExecutionOptions(ComposeExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.executionOptions = options;
            return this;
        }

        /// <summary>Sets plan options used by local apply, create, and down.</summary>
        /// <param name="options">The plan options.</param>
        /// <returns>The builder instance.</returns>
        public ComposeAppBuilder WithPlanOptions(ComposePlanOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.planOptions = options;
            return this;
        }

        /// <summary>
        /// Resolves the documents into a Compose document without contacting a daemon.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeDocument BuildDocument()
            => this.Load(swarm: false).Document;

        /// <summary>
        /// Resolves the documents into a Compose 3 stack document.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeDocument BuildStackDocument()
            => this.Load(swarm: true).Document;

        /// <summary>
        /// Renders the resolved project as a Compose YAML file.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public string BuildYaml()
            => this.BuildDocument().ToYaml();

        /// <summary>
        /// Renders the resolved project as Compose JSON.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public string BuildJson()
            => this.BuildDocument().ToJson();

        /// <summary>
        /// Renders the resolved stack as a Compose 3 stack file.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public string BuildStackYaml()
            => this.BuildStackDocument().ToYaml();

        /// <summary>
        /// Renders the resolved stack as Compose JSON.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public string BuildStackJson()
            => this.BuildStackDocument().ToJson();

        /// <summary>
        /// Writes the resolved project to a path as a Compose YAML file.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        public void WriteYaml(string path)
            => this.BuildDocument().WriteYaml(path);

        /// <summary>
        /// Writes the resolved project to a path as Compose JSON.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        public void WriteJson(string path)
            => this.BuildDocument().WriteJson(path);

        /// <summary>
        /// Writes the resolved stack to a path as a Compose 3 stack file.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        public void WriteStackYaml(string path)
            => this.BuildStackDocument().WriteYaml(path);

        /// <summary>
        /// Writes the resolved stack to a path as Compose JSON.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        public void WriteStackJson(string path)
            => this.BuildStackDocument().WriteJson(path);

        /// <summary>Creates a Docker client from the configured context or options.</summary>
        /// <remarks>The caller owns and must dispose the returned client.</remarks>
        /// <returns>A configured Docker client.</returns>
        public DockerClient CreateClient()
        {
            if (this.contextOptions is null)
            {
                return this.clientOptions is null
                    ? new DockerClientBuilder().Build()
                    : new DockerClient(this.clientOptions);
            }

            var resolved = DockerContextResolver.Resolve(this.contextOptions);
            return new DockerClient(new DockerClientOptions
            {
                Endpoint = resolved.Endpoint,
                UseTls = resolved.UseTls,
                CertificatePath = resolved.CertificatePath,
            });
        }

        /// <summary>Builds a local facade with a client created from the builder options.</summary>
        /// <remarks>Disposing the returned application disposes its internal client.</remarks>
        /// <returns>The local application.</returns>
        public ComposeLocalApp BuildLocal()
        {
            var project = this.Resolve(swarm: false);
            var client = this.CreateClient();
            try
            {
                return this.CreateLocalApp(project, new DockerComposeEngine(client), client);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>Builds a local executor bound to the resolved project.</summary>
        /// <param name="client">The Engine client. The application does not own it.</param>
        /// <returns>The local application.</returns>
        public ComposeLocalApp BuildLocal(DockerClient client)
        {
            ArgumentNullException.ThrowIfNull(client);
            return this.BuildLocal(new DockerComposeEngine(client));
        }

        /// <summary>Builds a local executor bound to the resolved project.</summary>
        /// <param name="engine">The Engine surface.</param>
        /// <returns>The local application.</returns>
        public ComposeLocalApp BuildLocal(IComposeDockerEngine engine)
        {
            ArgumentNullException.ThrowIfNull(engine);
            return this.CreateLocalApp(this.Resolve(swarm: false), engine, ownedClient: null);
        }

        /// <summary>
        /// Builds the local Compose executor for the resolved project over a caller-owned client.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeLocalApp BuildExecutor()
            => this.BuildLocal();

        /// <summary>
        /// Builds the local Compose executor for the resolved project over a caller-owned client.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeLocalApp BuildExecutor(DockerClient client)
            => this.BuildLocal(client);

        /// <summary>
        /// Builds the local Compose executor for the resolved project over a caller-owned client.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeLocalApp BuildExecutor(IComposeDockerEngine engine)
            => this.BuildLocal(engine);

        /// <summary>
        /// Builds a Swarm service executor. The plan is created here, so the caller does not pass a
        /// document or project.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeSwarmApp BuildSwarm(
            IComposeSwarmEngine engine,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(engine);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            var project = this.Resolve(swarm: true);
            var plan = ComposeSwarmPlanner.Create(project, capabilities, options);
            return new ComposeSwarmApp(
                project,
                plan,
                new DockerComposeSwarmExecutor(engine),
                ownedClient: null);
        }

        /// <summary>Builds a Swarm facade with a client created from the builder options.</summary>
        /// <param name="capabilities">Engine and Swarm capabilities.</param>
        /// <param name="options">Swarm execution options.</param>
        /// <returns>The Swarm application, which owns its internal client.</returns>
        public ComposeSwarmApp BuildSwarm(
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            var project = this.Resolve(swarm: true);
            var plan = ComposeSwarmPlanner.Create(project, capabilities, options);
            var client = this.CreateClient();
            try
            {
                return new ComposeSwarmApp(
                    project,
                    plan,
                    new DockerComposeSwarmExecutor(
                        new DockerClientComposeSwarmEngine(client)),
                    client);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Builds the Swarm Compose executor for the resolved project.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeSwarmApp BuildSwarm(
            DockerClient client,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(client);
            return this.BuildSwarm(
                new DockerClientComposeSwarmEngine(client),
                capabilities,
                options);
        }

        /// <summary>
        /// Builds the Swarm Compose executor bound to the resolved plan.
        /// </summary>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeSwarmApp BuildSwarmExecutor(
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildSwarm(capabilities, options);

        /// <summary>
        /// Builds the Swarm Compose executor bound to the resolved plan.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeSwarmApp BuildSwarmExecutor(
            IComposeSwarmEngine engine,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildSwarm(engine, capabilities, options);

        /// <summary>
        /// Builds the Swarm Compose executor bound to the resolved plan.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeSwarmApp BuildSwarmExecutor(
            DockerClient client,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildSwarm(client, capabilities, options);

        /// <summary>
        /// Builds a stack executor for a Compose 3 stack file. The resolved document stays inside the
        /// application.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeStackApp BuildStack(
            IComposeSwarmEngine engine,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(engine);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            var loaded = this.LoadStack();
            return CreateStackApp(
                loaded,
                new DockerComposeStackExecutor(engine),
                capabilities,
                options,
                options.MaterializationPolicy ?? new ComposeMaterializationPolicy(),
                ownedClient: null);
        }

        /// <summary>Builds a stack facade with a client created from the builder options.</summary>
        /// <param name="capabilities">Engine and Swarm capabilities.</param>
        /// <param name="options">Swarm execution options.</param>
        /// <returns>The stack application, which owns its internal client.</returns>
        public ComposeStackApp BuildStack(
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            var loaded = this.LoadStack();
            var client = this.CreateClient();
            try
            {
                return CreateStackApp(
                    loaded,
                    new DockerComposeStackExecutor(
                        new DockerClientComposeSwarmEngine(client)),
                    capabilities,
                    options,
                    options.MaterializationPolicy ?? new ComposeMaterializationPolicy(),
                    client);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Builds the stack executor for the resolved document, which never initialises the host Swarm.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeStackApp BuildStack(
            DockerClient client,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(client);
            return this.BuildStack(
                new DockerClientComposeSwarmEngine(client),
                capabilities,
                options);
        }

        /// <summary>
        /// Builds the stack executor bound to the resolved document.
        /// </summary>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeStackApp BuildStackExecutor(
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildStack(capabilities, options);

        /// <summary>
        /// Builds the stack executor bound to the resolved document.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeStackApp BuildStackExecutor(
            IComposeSwarmEngine engine,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildStack(engine, capabilities, options);

        /// <summary>
        /// Builds the stack executor bound to the resolved document.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public ComposeStackApp BuildStackExecutor(
            DockerClient client,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
            => this.BuildStack(client, capabilities, options);

        private static string ExpandHome(string path)
        {
            if (path == "~")
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (path.StartsWith("~/", StringComparison.Ordinal))
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    path[2..]);
            }

            return path;
        }

        private static string ReadText(Stream stream)
        {
            using var reader = new StreamReader(stream, leaveOpen: true);
            return reader.ReadToEnd();
        }

        private static ComposeDocument Rebase(
            ComposeDocument document,
            string filePath)
            => new(
                document.Root is { } root ? Rebase(root, filePath) : null,
                document.Diagnostics
                    .Select(diagnostic => diagnostic with
                    {
                        Span = Rebase(diagnostic.Span, filePath),
                    })
                    .ToArray(),
                document.Extensions.ToDictionary(
                    pair => pair.Key,
                    pair => Rebase(pair.Value, filePath),
                    StringComparer.Ordinal));

        private static ComposeNode Rebase(ComposeNode node, string filePath)
            => node switch
            {
                ComposeScalarNode scalar => scalar with
                {
                    Span = Rebase(scalar.Span, filePath),
                },
                ComposeAliasNode alias => alias with
                {
                    Span = Rebase(alias.Span, filePath),
                },
                ComposeSequenceNode sequence => sequence with
                {
                    Items = sequence.Items.Select(item => Rebase(item, filePath)).ToArray(),
                    Span = Rebase(sequence.Span, filePath),
                },
                ComposeMappingNode mapping => mapping with
                {
                    Entries = mapping.Entries.Select(entry => entry with
                    {
                        Key = (ComposeScalarNode)Rebase(entry.Key, filePath),
                        Value = Rebase(entry.Value, filePath),
                    }).ToArray(),
                    Span = Rebase(mapping.Span, filePath),
                },
                _ => throw new DockerConfigurationException(
                    $"Unsupported Compose document node '{node.GetType().Name}'."),
            };

        private static ComposeSourceSpan Rebase(
            ComposeSourceSpan span,
            string filePath)
            => span with
            {
                FilePath = filePath,
            };

        private static void RequireClean(ComposeProject project)
        {
            var errors = new List<string>();
            foreach (var diagnostic in project.Diagnostics)
            {
                if (diagnostic.Severity != ComposeDiagnosticSeverity.Error)
                    continue;

                errors.Add($"{diagnostic.Code}: {diagnostic.Message}");
            }

            if (errors.Count == 0)
                return;

            throw new DockerConfigurationException(
                "Compose project contains validation errors and cannot be planned. "
                + string.Join(" ", errors));
        }

        private static ComposeStackApp CreateStackApp(
            Loaded loaded,
            DockerComposeStackExecutor executor,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options,
            ComposeMaterializationPolicy materialization,
            DockerClient? ownedClient)
            => new(
                loaded.Document,
                loaded.Project,
                capabilities,
                options,
                materialization,
                executor,
                ownedClient);

        /// <summary>
        /// Builds the map a go-template in the document is rendered against.
        /// </summary>
        /// <param name="interpolation">The caller's own `${NAME}` values, which win over the
        ///     process environment.</param>
        /// <returns>The variables the template sees, or null when there are none.</returns>
        private static Dictionary<string, string?> TemplateEnvironment(
            IReadOnlyDictionary<string, string?> interpolation)
        {
            Dictionary<string, string?> map = new(StringComparer.Ordinal);
            foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                if (entry.Key is string key)
                    map[key] = entry.Value as string;
            }

            foreach (KeyValuePair<string, string?> pair in interpolation)
                map[pair.Key] = pair.Value;

            return map;
        }

        private ComposeLocalApp CreateLocalApp(
            ComposeProject project,
            IComposeDockerEngine engine,
            DockerClient? ownedClient)
        {
            var executor = new DockerComposeExecutor(engine)
            {
                ExecutionOptions = this.executionOptions,
            };
            return new ComposeLocalApp(project, executor, this.planOptions, ownedClient);
        }

        private Loaded LoadStack()
        {
            var loaded = this.Load(swarm: true);
            var kind = ComposeStackDocument.Classify(loaded.Document);
            if (kind != ComposeDocumentKind.SwarmStack)
            {
                throw new DockerConfigurationException(
                    $"Compose document kind '{kind}' cannot be planned as a stack.");
            }

            return loaded;
        }

        private ComposeProject Resolve(bool swarm)
            => this.Load(swarm).Project;

        private Loaded Load(bool swarm)
        {
            if (this.sources.Count == 0)
            {
                throw new DockerConfigurationException(
                    "At least one Compose file is required.");
            }

            var environment = this.ResolveEnvironment();
            IReadOnlyDictionary<string, object?> values =
                this.LoadTemplateValues(environment);
            IReadOnlyDictionary<string, string?> templateEnvironment =
                TemplateEnvironment(environment);
            var documents = new List<ComposeDocument>(this.sources.Count);
            foreach (var source in this.sources)
            {
                var path = this.ResolvePath(source.Path, environment);
                documents.Add(source.Document ?? ComposeDocument.Parse(
                    this.ReadSource(source, path, environment, values, templateEnvironment),
                    path,
                    new ComposeDocumentParseOptions { ParseMode = this.parseMode }));
            }

            var projectName = this.projectName;
            if (projectName is null && !string.IsNullOrWhiteSpace(this.projectDirectory))
            {
                var directory = new DirectoryInfo(this.ResolvePath(".", environment));
                var name = directory.Name.ToLowerInvariant();
                projectName = name is "compose" or "docker-compose"
                    ? "default"
                    : ComposeProjectName.Sanitize(name);
            }

            var options = new ComposeResolveOptions
            {
                Environment = environment,
                ProjectName = projectName,
                Profiles = this.profiles,
                Services = this.services,
                ValidationMode = this.validationMode,
                ParseMode = this.parseMode,
                EnableSwarmDeploy = swarm || this.swarmDeploy,
            };
            var resolved = ComposeResolver.Resolve(documents, options);
            var project = ComposeProject.Resolve(resolved, options);
            RequireClean(project);
            var document = new ComposeDocument(
                resolved.Root,
                project.Diagnostics,
                project.Extensions);
            return new Loaded(document, project);
        }

        private string ReadSource(
            Source source,
            string path,
            IReadOnlyDictionary<string, string?> environment,
            IReadOnlyDictionary<string, object?> values,
            IReadOnlyDictionary<string, string?> templateEnvironment)
        {
            var yaml = source.Yaml ?? File.ReadAllText(path);
            bool template = ComposeGotmpl.IsTemplate(source.Path)
                || ComposeGotmpl.IsTemplate(path);
            if (template)
                yaml = ComposeGotmpl.Render(yaml, path, values, templateEnvironment);

            foreach (var preprocessor in this.preprocessors)
                yaml = preprocessor(yaml, path);
            if (!this.expansionOptions.Enabled && !template)
                return yaml;

            if (template && !yaml.Contains('$', StringComparison.Ordinal))
                return yaml;

            return this.Expand(
                yaml,
                path,
                template ? templateEnvironment : environment);
        }

        private string Expand(
            string value,
            string source,
            IReadOnlyDictionary<string, string?> environment,
            bool allowCommandSubstitution = true)
        {
            try
            {
                return Neotales.Env.Expand(
                    value,
                    new Neotales.EnvExpandOptions
                    {
                        WindowsExpansion = false,
                        CommandSubstitution = allowCommandSubstitution
                            && this.expansionOptions.CommandSubstitution,
                        UseShell = string.IsNullOrWhiteSpace(this.expansionOptions.Shell)
                            ? string.Empty
                            : Path.GetFileName(this.expansionOptions.Shell),
                        UnixAssignment = false,
                        UnixArgsExpansion = false,
                        GetVariable = key =>
                        {
                            if (this.expansionOptions.ResolveVariable?.Invoke(key) is { } resolved)
                                return resolved;
                            return environment.TryGetValue(key, out var resolvedValue)
                                ? resolvedValue
                                : null;
                        },
                        GetAllVariables = () => environment
                            .Where(pair => pair.Value is not null)
                            .ToDictionary(
                                pair => pair.Key,
                                pair => pair.Value!,
                                StringComparer.Ordinal),
                        ResolveCommand = this.expansionOptions.ResolveCommand,
                    }).ToString();
            }
            catch (Neotales.EnvironmentException exception)
            {
                throw new DockerConfigurationException(
                    $"Compose environment expansion failed for '{source}': {exception.Message}");
            }
        }

        private Dictionary<string, string?> ResolveEnvironment()
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            this.ApplyAutomaticDotEnv(values);
            foreach (var source in this.dotEnvSources)
            {
                var content = source.Content;

                if (content is null)
                {
                    var path = source.Path!;
                    var optional = path.EndsWith('?');
                    if (optional)
                        path = path[..^1];
                    path = this.ResolvePath(path, this.PathEnvironment(values));
                    if (!File.Exists(path))
                    {
                        if (optional)
                            continue;
                        throw new FileNotFoundException($"Dotenv file not found: {path}", path);
                    }

                    content = File.ReadAllText(path);
                }

                foreach (var pair in DotEnvFile.Parse(content).ToDictionary())
                    values[pair.Key] = pair.Value;
            }

            foreach (var pair in this.environment)
                values[pair.Key] = pair.Value;
            HashSet<string> urlResolved = new(StringComparer.Ordinal);
            if (this.urlResolver is not null)
            {
                foreach (string key in values.Keys.ToArray())
                {
                    if (values[key] is { } value)
                    {
                        values[key] = this.urlResolver(value);
                        if (value.Contains("://", StringComparison.Ordinal))
                            urlResolved.Add(key);
                    }
                }
            }

            if (this.expansionOptions.Enabled)
            {
                foreach (var key in values.Keys.ToArray())
                {
                    if (urlResolved.Contains(key))
                        continue;

                    if (values[key] is { } value)
                        values[key] = this.Expand(value, "dotenv environment", values);
                }
            }

            return values;
        }

        private void ApplyAutomaticDotEnv(Dictionary<string, string?> values)
        {
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            foreach (DotEnvSource source in this.dotEnvSources)
            {
                if (source.Path is null)
                    continue;

                string path = source.Path.EndsWith('?')
                    ? source.Path[..^1]
                    : source.Path;
                string? directory = this.SourceDirectory(path);
                if (directory is null)
                    continue;

                seen.Add(Path.GetFullPath(Path.Combine(directory, Path.GetFileName(path))));
            }

            foreach (Source source in this.sources)
            {
                if (source.Yaml is not null || source.Document is not null)
                    continue;

                string? directory = this.SourceDirectory(source.Path);
                if (directory is null)
                    continue;

                string envPath = Path.Combine(directory, ".env");
                if (!File.Exists(envPath) || !seen.Add(Path.GetFullPath(envPath)))
                    continue;

                foreach (KeyValuePair<string, string> pair in DotEnvFile
                    .Parse(File.ReadAllText(envPath))
                    .ToDictionary())
                    values[pair.Key] = pair.Value;
            }
        }

        private IReadOnlyDictionary<string, object?> LoadTemplateValues(
            IReadOnlyDictionary<string, string?> environment)
        {
            bool template = false;
            foreach (Source source in this.sources)
            {
                if (ComposeGotmpl.IsTemplate(source.Path))
                    template = true;
            }

            if (!template)
                return new Dictionary<string, object?>(StringComparer.Ordinal);

            Dictionary<string, object?> merged = new(StringComparer.Ordinal);
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            foreach (Source source in this.sources)
            {
                if (source.Yaml is not null || source.Document is not null)
                    continue;

                if (!ComposeGotmpl.IsTemplate(source.Path))
                    continue;

                string? directory = this.SourceDirectory(source.Path);
                if (directory is null)
                    continue;

                string yaml = Path.Combine(directory, "values.yaml");
                string yml = Path.Combine(directory, "values.yml");
                string chosen = File.Exists(yaml)
                    ? yaml
                    : File.Exists(yml) ? yml : string.Empty;
                if (chosen.Length == 0 || !seen.Add(Path.GetFullPath(chosen)))
                    continue;

                ComposeGotmpl.Merge(
                    merged,
                    ComposeGotmpl.ParseValues(File.ReadAllText(chosen), chosen));
            }

            foreach (string file in this.valuesFiles)
            {
                string path = this.ResolvePath(file, environment);
                ComposeGotmpl.Merge(
                    merged,
                    ComposeGotmpl.ParseValues(File.ReadAllText(path), path));
            }

            return merged;
        }

        private string? SourceDirectory(string path)
        {
            if (path.Contains('$', StringComparison.Ordinal) || path.StartsWith('~'))
                return null;

            if (string.IsNullOrWhiteSpace(this.projectDirectory)
                || this.projectDirectory.Contains('$', StringComparison.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(this.projectDirectory))
                    return null;

                return Path.GetDirectoryName(Path.GetFullPath(path));
            }

            string full = Path.IsPathRooted(path)
                ? path
                : Path.Combine(this.projectDirectory, path);
            return Path.GetDirectoryName(Path.GetFullPath(full));
        }

        private IReadOnlyDictionary<string, string?> PathEnvironment(
                    IReadOnlyDictionary<string, string?> values)
        {
            var result = new Dictionary<string, string?>(values, StringComparer.Ordinal);
            foreach (var pair in this.environment)
                result[pair.Key] = pair.Value;
            return result;
        }

        private string ResolvePath(
            string path,
            IReadOnlyDictionary<string, string?> environment)
        {
            path = this.Expand(
                ExpandHome(path),
                "path",
                environment,
                allowCommandSubstitution: false);
            if (Path.IsPathRooted(path))
                return Path.GetFullPath(path);

            var directory = this.projectDirectory;
            if (string.IsNullOrWhiteSpace(directory))
            {
                directory = Directory.GetCurrentDirectory();
            }
            else
            {
                directory = this.Expand(
                    ExpandHome(directory),
                    "project directory",
                    environment,
                    allowCommandSubstitution: false);
                if (!Path.IsPathRooted(directory))
                    directory = Path.Combine(Directory.GetCurrentDirectory(), directory);
                directory = Path.GetFullPath(directory);
            }

            return Path.GetFullPath(Path.Combine(directory, path));
        }

        private readonly record struct Source(
            string Path,
            string? Yaml,
            ComposeDocument? Document);

        private readonly record struct DotEnvSource(
            string? Path,
            string? Content);

        private readonly record struct Loaded(ComposeDocument Document, ComposeProject Project);
    }

    /// <summary>Local Compose lifecycle bound to one resolved project.</summary>
    public sealed class ComposeLocalApp : IDisposable
    {
        private readonly DockerComposeExecutor executor;

        private readonly ComposePlanOptions? planOptions;

        private readonly DockerClient? ownedClient;

        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeLocalApp"/> class. Creates the facade
        /// over an executor and the project it is bound to.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="executor">
        /// The executor the facade forwards to.
        /// </param>
        /// <param name="planOptions">
        /// The switches that shape the plan without changing the project.
        /// </param>
        /// <param name="ownedClient">
        /// The client the app disposes, or null when the caller keeps ownership of its own.
        /// </param>
        internal ComposeLocalApp(
            ComposeProject project,
            DockerComposeExecutor executor,
            ComposePlanOptions? planOptions,
            DockerClient? ownedClient = null)
        {
            this.Project = project;
            this.executor = executor;
            this.planOptions = planOptions;
            this.ownedClient = ownedClient;
        }

        /// <summary>Gets the resolved project.</summary>
        public ComposeProject Project
        {
            get;
        }

        /// <summary>Gets the underlying executor for operations that take extra arguments.</summary>
        public DockerComposeExecutor Executor
            => this.executor;

        /// <summary>Creates and starts the project. This is the local up path.</summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when the project is up.</returns>
        public Task ApplyAsync(CancellationToken cancellationToken = default)
            => this.executor.ApplyAsync(this.Project, this.planOptions, cancellationToken);

        /// <summary>Creates project resources and containers without starting them.</summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when create finishes.</returns>
        public Task CreateAsync(CancellationToken cancellationToken = default)
            => this.executor.CreateAsync(this.Project, this.planOptions, cancellationToken);

        /// <summary>Starts owned containers.</summary>
        /// <param name="selection">The services to start. Every service in the project is started when
        ///     this is omitted.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when start finishes.</returns>
        public Task StartAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.StartAsync(this.Project, selection, cancellationToken);

        /// <summary>Stops owned containers.</summary>
        /// <param name="selection">The services to stop. Every service in the project is stopped when
        ///     this is omitted.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when stop finishes.</returns>
        public Task StopAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.StopAsync(this.Project, selection, cancellationToken);

        /// <summary>Restarts owned containers.</summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when restart finishes.</returns>
        public Task RestartAsync(CancellationToken cancellationToken = default)
            => this.executor.RestartAsync(this.Project, cancellationToken: cancellationToken);

        /// <summary>Removes the project. This is the local down path.</summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when down finishes.</returns>
        public Task DownAsync(CancellationToken cancellationToken = default)
            => this.executor.DownAsync(this.Project, this.planOptions, cancellationToken);

        /// <summary>
        /// Lists the containers the project owns.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ContainerListResponse>> PsAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.PsAsync(this.Project, selection, cancellationToken);

        /// <summary>
        /// Recreates the selected containers from the current project.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task RecreateAsync(
            ComposeServiceSelection selection,
            CancellationToken cancellationToken = default)
            => this.executor.RecreateAsync(
                this.Project,
                selection,
                this.planOptions,
                cancellationToken);

        /// <summary>
        /// Pulls every image the project's services name.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task PullAsync(CancellationToken cancellationToken = default)
            => this.executor.PullAsync(this.Project, cancellationToken);

        /// <summary>
        /// Pulls every image the project's services name, reporting transfer progress.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeImageProgress> PullWithProgressAsync(
            CancellationToken cancellationToken = default)
            => this.executor.PullWithProgressAsync(this.Project, cancellationToken);

        /// <summary>
        /// Pulls every image the project's services name, reporting Engine progress updates.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<DockerProgressUpdate> PullProgressAsync(
            CancellationToken cancellationToken = default)
            => this.executor.PullProgressAsync(this.Project, cancellationToken);

        /// <summary>
        /// Pushes the images the project's services name, reporting transfer progress.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeImageProgress> PushAsync(
            ImagePushParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.PushAsync(this.Project, parameters, cancellationToken);

        /// <summary>
        /// Pushes the images the project's services name, reporting Engine progress updates.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<DockerProgressUpdate> PushProgressAsync(
            ImagePushParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.PushProgressAsync(this.Project, parameters, cancellationToken);

        /// <summary>
        /// Commits a container's current filesystem to a new image.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<ImageCommitResponse> CommitAsync(
            string service,
            ImageCommitParameters parameters,
            CancellationToken cancellationToken = default)
            => this.executor.CommitAsync(this.Project, service, parameters, cancellationToken);

        /// <summary>
        /// Sends a signal to the selected containers.
        /// </summary>
        /// <param name="signal">
        /// The signal to send, or null for the engine's default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task KillAsync(
            string? signal = null,
            CancellationToken cancellationToken = default)
            => this.executor.KillAsync(this.Project, signal, cancellationToken);

        /// <summary>
        /// Pauses the selected containers.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task PauseAsync(CancellationToken cancellationToken = default)
            => this.executor.PauseAsync(this.Project, cancellationToken);

        /// <summary>
        /// Resumes the selected containers.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task UnpauseAsync(CancellationToken cancellationToken = default)
            => this.executor.UnpauseAsync(this.Project, cancellationToken);

        /// <summary>
        /// Scales each named service to a replica count, creating and removing containers to match.
        /// </summary>
        /// <param name="replicas">
        /// The replica count the service should be left at.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ComposeScaleResult>> ScaleAsync(
            IReadOnlyDictionary<string, int> replicas,
            CancellationToken cancellationToken = default)
            => this.executor.ScaleAsync(this.Project, replicas, cancellationToken);

        /// <summary>
        /// Removes the project's stopped containers.
        /// </summary>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task RmAsync(
            ComposeRmOptions? options = null,
            CancellationToken cancellationToken = default)
            => this.executor.RmAsync(this.Project, options, cancellationToken);

        /// <summary>
        /// Waits for the selected containers to stop and reports their exit codes.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ComposeWaitResult>> WaitAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.WaitAsync(this.Project, selection, cancellationToken);

        /// <summary>
        /// Lists the processes running in each selected container.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ComposeTopResult>> TopAsync(
            ContainerProcessesParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.TopAsync(this.Project, parameters, cancellationToken);

        /// <summary>
        /// Reports the published ports of one service's containers.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="privatePort">
        /// The container port to report the published port for.
        /// </param>
        /// <param name="protocol">
        /// The transport protocol, `tcp` unless the caller says otherwise.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ComposePortBinding>> PortAsync(
            string service,
            int privatePort,
            string protocol = "tcp",
            CancellationToken cancellationToken = default)
            => this.executor.PortAsync(this.Project, service, privatePort, protocol, cancellationToken);

        /// <summary>
        /// Lists the images the selected containers are running.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<string>> ImagesAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.ImagesAsync(this.Project, selection, cancellationToken);

        /// <summary>
        /// Lists the volumes the project owns, or the ones the selected services mount.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<VolumeResponse>> VolumesAsync(
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.executor.VolumesAsync(this.Project, selection, cancellationToken);

        /// <summary>
        /// Streams the merged logs of the selected containers.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeLogFrame> GetLogsAsync(
            ComposeServiceSelection? selection = null,
            ContainerLogsParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.GetLogsAsync(this.Project, selection, parameters, cancellationToken);

        /// <summary>
        /// Streams resource samples for the selected containers.
        /// </summary>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeStatsFrame> GetStatsAsync(
            ComposeServiceSelection? selection = null,
            ContainerStatsParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.GetStatsAsync(this.Project, selection, parameters, cancellationToken);

        /// <summary>
        /// Streams Engine events, narrowed to the ones this project caused.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeEvent> GetEventsAsync(
            DockerEventsParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.GetEventsAsync(this.Project, parameters, cancellationToken);

        /// <summary>
        /// Runs a command in a running Compose container and streams its output.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="command">
        /// The command the hook runs, as the document spelled it.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeExecFrame> ExecAsync(
            string service,
            IReadOnlyList<string> command,
            ComposeExecOptions? options = null,
            CancellationToken cancellationToken = default)
            => this.executor.ExecAsync(this.Project, service, command, options, cancellationToken);

        /// <summary>
        /// Attaches to a running Compose container's streams.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<ComposeAttachedStream> AttachAsync(
            string service,
            ContainerAttachParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.AttachAsync(this.Project, service, parameters, cancellationToken);

        /// <summary>
        /// Reads a path out of a running Compose container as a tar stream.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<ContainerArchiveResponse> CopyFromAsync(
            string service,
            string path,
            CancellationToken cancellationToken = default)
            => this.executor.CopyFromAsync(this.Project, service, path, cancellationToken);

        /// <summary>
        /// Writes a tar stream into a running Compose container.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <param name="archive">
        /// The tar stream sent to or received from the container's archive endpoint.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task CopyToAsync(
            string service,
            string path,
            Stream archive,
            ContainerArchiveExtractParameters? options = null,
            CancellationToken cancellationToken = default)
            => this.executor.CopyToAsync(
                this.Project,
                service,
                path,
                archive,
                options,
                cancellationToken);

        /// <summary>
        /// Exports a Compose container's filesystem as a tar stream, without committing it to an image.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<Stream> ExportAsync(
            string service,
            CancellationToken cancellationToken = default)
            => this.executor.ExportAsync(this.Project, service, cancellationToken);

        /// <summary>
        /// Runs a one-off container for a service, as `compose run` does.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<ComposeRunResult> RunAsync(
            string service,
            ComposeRunOptions? options = null,
            CancellationToken cancellationToken = default)
            => this.executor.RunAsync(this.Project, service, options, cancellationToken);

        /// <summary>Disposes a client created by the builder.</summary>
        public void Dispose()
            => this.ownedClient?.Dispose();
    }

    /// <summary>Swarm service lifecycle bound to one resolved plan.</summary>
    public sealed class ComposeSwarmApp : IDisposable
    {
        private readonly DockerComposeSwarmExecutor executor;

        private readonly DockerClient? ownedClient;

        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeSwarmApp"/> class. Creates the facade
        /// over a Swarm executor and the result of the last operation.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="plan">
        /// The plan the operation belongs to.
        /// </param>
        /// <param name="executor">
        /// The executor the facade forwards to.
        /// </param>
        /// <param name="ownedClient">
        /// The client the app disposes, or null when the caller keeps ownership of its own.
        /// </param>
        internal ComposeSwarmApp(
            ComposeProject project,
            ComposeSwarmPlan plan,
            DockerComposeSwarmExecutor executor,
            DockerClient? ownedClient = null)
        {
            this.Project = project;
            this.Plan = plan;
            this.executor = executor;
            this.ownedClient = ownedClient;
        }

        /// <summary>Gets the resolved project.</summary>
        public ComposeProject Project
        {
            get;
        }

        /// <summary>Gets the plan passed to the executor.</summary>
        public ComposeSwarmPlan Plan
        {
            get;
        }

        /// <summary>Gets the underlying executor.</summary>
        public DockerComposeSwarmExecutor Executor
            => this.executor;

        /// <summary>Creates the planned Swarm services.</summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>The created service identities.</returns>
        public Task<IReadOnlyList<ComposeSwarmServiceResult>> ApplyAsync(
            CancellationToken cancellationToken = default)
            => this.executor.ApplyAsync(this.Plan, cancellationToken);

        /// <summary>Removes service identities returned by <see cref="ApplyAsync"/>.</summary>
        /// <param name="services">The services to remove.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>A task that completes when the services are removed.</returns>
        public Task DownAsync(
            IReadOnlyList<ComposeSwarmServiceResult> services,
            CancellationToken cancellationToken = default)
            => this.executor.DownAsync(services, cancellationToken);

        /// <summary>
        /// Applies a new Swarm plan, rolling the services forward.
        /// </summary>
        /// <param name="existing">
        /// The services already in the stack, keyed by their parameterised name.
        /// </param>
        /// <param name="desired">
        /// The replica count each service should be left at.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<SwarmServiceUpdateResponse> UpdateAsync(
            ComposeSwarmServiceResult existing,
            ComposeSwarmServicePlan desired,
            CancellationToken cancellationToken = default)
            => this.executor.UpdateAsync(existing, desired, cancellationToken);

        /// <summary>
        /// Streams the merged logs of a deployed Swarm service's tasks.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeSwarmLogFrame> GetLogsAsync(
            ComposeSwarmServiceResult service,
            ContainerLogsParameters? parameters = null,
            CancellationToken cancellationToken = default)
            => this.executor.GetLogsAsync(service, parameters, cancellationToken);

        /// <summary>Disposes a client created by the builder.</summary>
        public void Dispose()
            => this.ownedClient?.Dispose();
    }

    /// <summary>Stack deploy lifecycle bound to one resolved stack document.</summary>
    public sealed class ComposeStackApp : IDisposable
    {
        private readonly ComposeDocument document;

        private readonly ComposeDockerCapabilities capabilities;

        private readonly ComposeSwarmExecutionOptions options;

        private readonly ComposeMaterializationPolicy materialization;

        private readonly DockerComposeStackExecutor executor;

        private readonly DockerClient? ownedClient;

        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeStackApp"/> class. Creates the facade
        /// over a stack executor and the loaded stack document.
        /// </summary>
        /// <param name="document">
        /// The parsed document the operation acts on.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="materialization">
        /// The authority allowed to resolve config and secret material.
        /// </param>
        /// <param name="executor">
        /// The executor the facade forwards to.
        /// </param>
        /// <param name="ownedClient">
        /// The client the app disposes, or null when the caller keeps ownership of its own.
        /// </param>
        internal ComposeStackApp(
            ComposeDocument document,
            ComposeProject project,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options,
            ComposeMaterializationPolicy materialization,
            DockerComposeStackExecutor executor,
            DockerClient? ownedClient = null)
        {
            this.document = document;
            this.Project = project;
            this.capabilities = capabilities;
            this.options = options;
            this.materialization = materialization;
            this.executor = executor;
            this.ownedClient = ownedClient;
        }

        /// <summary>Gets the resolved project.</summary>
        public ComposeProject Project
        {
            get;
        }

        /// <summary>Gets the underlying stack executor.</summary>
        public DockerComposeStackExecutor Executor
            => this.executor;

        /// <summary>Deploys the stack through Engine APIs.</summary>
        /// <param name="prune">Removes stack services that are no longer in the document.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>The created or updated service identities.</returns>
        public Task<IReadOnlyList<ComposeSwarmServiceResult>> DeployAsync(
            bool prune = false,
            CancellationToken cancellationToken = default)
            => this.executor.DeployAsync(
                this.document,
                this.Project,
                this.capabilities,
                this.options,
                this.materialization,
                prune,
                cancellationToken);

        /// <summary>Disposes a client created by the builder.</summary>
        public void Dispose()
            => this.ownedClient?.Dispose();
    }
}
