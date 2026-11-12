using Neotales.Docker.Compose;

namespace Neotales.Docker.Cli.Compose
{
    /// <summary>
    /// Builds a Compose application from <see cref="ComposeRequest"/>.
    /// </summary>
    public static class ComposeSessions
    {
        private static readonly string[] defaultFileNames =
        [
            "compose.gotmpl",
            "compose.yaml",
            "compose.yml",
            "docker-compose.gotmpl",
            "docker-compose.yaml",
            "docker-compose.yml",
        ];

        /// <summary>
        /// Creates a builder for <paramref name="request"/>.
        /// </summary>
        /// <param name="request">The files and flags for this invocation.</param>
        /// <returns>A builder that has not contacted the daemon.</returns>
        /// <exception cref="DockerConfigurationException">
        /// No Compose file was provided and none of the default names exist.
        /// </exception>
        public static ComposeAppBuilder CreateBuilder(ComposeRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.Files);
            ArgumentNullException.ThrowIfNull(request.EnvFiles);
            ArgumentNullException.ThrowIfNull(request.Profiles);
            ArgumentNullException.ThrowIfNull(request.Environment);
            ArgumentNullException.ThrowIfNull(request.ValuesFiles);

            string directory = string.IsNullOrWhiteSpace(request.ProjectDirectory)
                ? Directory.GetCurrentDirectory()
                : request.ProjectDirectory;
            ComposeAppBuilder builder = new ComposeAppBuilder()
                .WithProjectDirectory(directory);
            NdockerComposeConfig config = NdockerComposeConfig.Load(directory);
            builder.WithEnvExpansion(
                new ComposeEnvExpansionOptions
                {
                    CommandSubstitution = config.CommandSubstitution,
                    ResolveCommand = NdockerComposeConfig.ResolveCommand,
                })
                .WithUrlResolver(config.ResolveUrl);

            foreach (string file in ResolveFiles(request.Files, directory))
                builder.AddFile(file);

            foreach (string envFile in request.EnvFiles)
                builder.AddDotEnv(envFile);

            foreach (string valuesFile in request.ValuesFiles)
                builder.AddValuesFile(valuesFile);

            foreach (KeyValuePair<string, string?> pair in request.Environment)
                builder.AddEnv(pair.Key, pair.Value);

            foreach (string profile in request.Profiles)
                builder.WithProfile(profile);

            if (!string.IsNullOrWhiteSpace(request.ProjectName))
                builder.WithProjectName(request.ProjectName);

            if (request.Sprig)
                builder.AddPreprocessor(Preprocessor(request));

            return builder;
        }

        /// <summary>
        /// Opens a local Compose application for <paramref name="request"/>.
        /// </summary>
        /// <param name="client">The Engine client.</param>
        /// <param name="request">The files and flags for this invocation.</param>
        /// <returns>The local application bound to the resolved project.</returns>
        public static ComposeLocalApp Open(DockerClient client, ComposeRequest request)
            => CreateBuilder(request).BuildLocal(client);

        /// <summary>
        /// Returns the container name Compose recorded for <paramref name="service"/>.
        /// </summary>
        /// <param name="app">The local project.</param>
        /// <param name="service">The Compose service name.</param>
        /// <param name="cancellationToken">A token that cancels the container list.</param>
        /// <returns>The container name without a leading slash.</returns>
        /// <exception cref="DockerConfigurationException">
        /// The service has no owned container.
        /// </exception>
        public static async Task<string> RequireContainerAsync(
            ComposeLocalApp app,
            string service,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(app);
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            IReadOnlyList<ContainerListResponse> containers = await app
                .PsAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            foreach (ContainerListResponse container in containers)
            {
                if (!string.Equals(ServiceName(container), service, StringComparison.Ordinal))
                    continue;

                if (container.Names.Count == 0)
                    break;

                return container.Names[0].TrimStart('/');
            }

            throw new DockerConfigurationException(
                $"Compose service '{service}' has no owned container.");
        }

        /// <summary>
        /// Reads the Compose service label, then the first container name.
        /// </summary>
        /// <param name="container">The container list entry.</param>
        /// <returns>The service name, a container name, or the container ID.</returns>
        public static string ServiceName(ContainerListResponse container)
        {
            ArgumentNullException.ThrowIfNull(container);
            if (container.Labels.TryGetValue(
                    "com.docker.compose.service",
                    out string? service)
                && !string.IsNullOrEmpty(service))
                return service;

            if (container.Names.Count > 0)
                return container.Names[0].TrimStart('/');

            return container.Id;
        }

        private static ComposeDocumentPreprocessor Preprocessor(ComposeRequest request)
        {
            Dictionary<string, string?> environment = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string?> pair in request.Environment)
                environment[pair.Key] = pair.Value;

            string? projectName = request.ProjectName;
            return (source, path) =>
                SprigCompose.Render(source, path, environment, projectName);
        }

        private static IReadOnlyList<string> ResolveFiles(
            IReadOnlyList<string> files,
            string directory)
        {
            if (files.Count > 0)
                return files;

            foreach (string name in defaultFileNames)
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path))
                    return [path];
            }

            throw new DockerConfigurationException(
                "No Compose file found in '"
                + directory
                + "'. Looked for "
                + string.Join(", ", defaultFileNames)
                + ".");
        }
    }

    /// <summary>
    /// Compose files, profiles, and environment selected by one CLI invocation.
    /// </summary>
    public sealed class ComposeRequest
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeRequest"/> class
        /// with every collection empty and the environment map present.
        /// </summary>
        /// <remarks>
        /// The defaults are assigned here rather than in each property initialiser
        /// because <see cref="Environment"/> is a non-nullable
        /// <see cref="IReadOnlyDictionary{TKey, TValue}"/> whose initialiser does
        /// not fit in the hundred columns this repository formats to. Written as an
        /// initialiser it is a line the formatter breaks one way and SA1500 rejects
        /// the other, which is a shape no arrangement of braces satisfies.
        /// </remarks>
        public ComposeRequest()
        {
            this.Files = [];
            this.EnvFiles = [];
            this.ValuesFiles = [];
            this.Profiles = [];
            this.Environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Gets the Compose files. Empty means the default file names.
        /// </summary>
        public IReadOnlyList<string> Files
        {
            get; init;
        }

        /// <summary>
        /// Gets the Compose project name. Null leaves naming to the builder.
        /// </summary>
        public string? ProjectName
        {
            get; init;
        }

        /// <summary>
        /// Gets the project directory. Null uses the process working directory.
        /// </summary>
        public string? ProjectDirectory
        {
            get; init;
        }

        /// <summary>
        /// Gets dotenv files applied to Compose interpolation.
        /// </summary>
        public IReadOnlyList<string> EnvFiles
        {
            get; init;
        }

        /// <summary>
        /// Gets JSON or YAML values files for <c>.gotmpl</c> Compose files.
        /// </summary>
        public IReadOnlyList<string> ValuesFiles
        {
            get; init;
        }

        /// <summary>
        /// Gets the Compose profiles to enable.
        /// </summary>
        public IReadOnlyList<string> Profiles
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether Sprig renders the files first.
        /// </summary>
        public bool Sprig
        {
            get; init;
        }

        /// <summary>
        /// Gets extra variables from <c>-e</c>. May be empty.
        /// </summary>
        public IReadOnlyDictionary<string, string?> Environment
        {
            get; init;
        }
    }
}
