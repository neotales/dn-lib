using System.Collections.ObjectModel;
using System.Text.Json;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Executes a Swarm stack deployment through Docker Engine APIs. This is the
    /// C# equivalent path for <c>docker stack deploy</c>; it never shells out to
    /// Docker and never initializes the host Swarm.
    /// </summary>
    public sealed class DockerComposeStackExecutor
    {
        private readonly IComposeSwarmEngine engine;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeStackExecutor"/> class.
        /// </summary>
        /// <param name="engine">The engine the operation runs against, which may be a different one
        ///     from the client's.</param>
        public DockerComposeStackExecutor(IComposeSwarmEngine engine)
        {
            this.engine = engine ?? throw new ArgumentNullException(nameof(engine));
        }

        /// <summary>
        /// Creates stack networks, configs, secrets, and services. Existing services are updated in
        /// place, and optional pruning removes stack-owned services that are no longer present in the
        /// document.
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
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <param name="materializationPolicy">
        /// The authority allowed to resolve config and secret material. A policy that denies everything
        /// is used when this is omitted.
        /// </param>
        /// <param name="prune">
        /// Removes stack-owned services the document no longer declares.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public async Task<IReadOnlyList<ComposeSwarmServiceResult>> DeployAsync(
            ComposeDocument document,
            ComposeProject project,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options,
            ComposeMaterializationPolicy materializationPolicy,
            bool prune = false,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(materializationPolicy);
            ComposeStackPlanner.RequireStackPlanning(document, project, options);

            await this.EnsureNetworksAsync(project, cancellationToken).ConfigureAwait(false);
            var configIds = await this.EnsureConfigsAsync(
                project,
                options,
                materializationPolicy,
                cancellationToken).ConfigureAwait(false);
            var secretIds = await this.EnsureSecretsAsync(
                project,
                options,
                materializationPolicy,
                cancellationToken).ConfigureAwait(false);
            var plan = ComposeSwarmPlanner.Create(
                project,
                capabilities,
                options with
                {
                    ExternalConfigIds = configIds,
                    ExternalSecretIds = secretIds,
                });
            var existing = await this.ListStackServicesAsync(project.Name, cancellationToken).ConfigureAwait(false);
            var results = new List<ComposeSwarmServiceResult>();
            foreach (var service in plan.Services)
            {
                if (existing.TryGetValue(service.Parameters.Name, out var current))
                {
                    var version = current.Version?.Index
                        ?? throw new DockerConfigurationException(
                            $"Swarm service '{service.Service}' has no resource version.");
                    await this.engine.UpdateServiceAsync(
                        current.Id,
                        version,
                        service.Parameters,
                        cancellationToken).ConfigureAwait(false);
                    results.Add(new(
                        service.Service,
                        current.Id,
                        false,
                        service.Parameters.Name));
                }
                else
                {
                    var response = await this.engine.CreateServiceAsync(
                        service.Parameters,
                        cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(response.Id))
                    {
                        throw new DockerConfigurationException(
                            $"Swarm service '{service.Service}' was created without an ID.");
                    }

                    results.Add(new(
                        service.Service,
                        response.Id,
                        true,
                        service.Parameters.Name));
                }
            }

            if (prune)
            {
                await this.PruneServicesAsync(plan, existing, cancellationToken).ConfigureAwait(false);
            }

            return results;
        }

        private static string RequireId(string id, string kind, string name)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                return id;
            }

            throw new DockerConfigurationException(
                $"Swarm {kind} '{name}' was created without an ID.");
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> StackFilter(string projectName)
            => new Dictionary<string, IReadOnlyList<string>>
            {
                ["label"] = [$"com.docker.stack.namespace={projectName}"],
            };

        private static IReadOnlyDictionary<string, string> ResourceLabels(
            string projectName,
            IReadOnlyDictionary<string, string> labels)
        {
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["com.docker.stack.namespace"] = projectName,
                ["com.docker.compose.project"] = projectName,
            };
            foreach (var pair in labels)
            {
                result[pair.Key] = pair.Value;
            }

            return new ReadOnlyDictionary<string, string>(result);
        }

        private static void AddExplicitIds(
            SortedDictionary<string, string> target,
            IReadOnlyDictionary<string, string>? source)
        {
            if (source is null)
            {
                return;
            }

            foreach (var pair in source)
            {
                target[pair.Key] = pair.Value;
            }
        }

        private static string? ServiceName(SwarmServiceResponse service)
        {
            if (service.Specification.ValueKind == JsonValueKind.Object
                && service.Specification.TryGetProperty("Name", out var name)
                && name.GetString() is { Length: > 0 } value)
            {
                return value;
            }

            return null;
        }

        private async Task EnsureNetworksAsync(ComposeProject project, CancellationToken cancellationToken)
        {
            var existing = await this.engine.ListNetworksAsync(
                new NetworkListParameters
                {
                    Filters = StackFilter(project.Name),
                },
                cancellationToken).ConfigureAwait(false);
            var existingNames = existing.Select(network => network.Name).ToHashSet(StringComparer.Ordinal);
            if (project.Services.Values.Any(service => service.Networks.Count == 0))
            {
                await this.CreateNetworkIfMissingAsync(
                    project.Name,
                    $"{project.Name}_default",
                    new Dictionary<string, string>(),
                    existingNames,
                    cancellationToken).ConfigureAwait(false);
            }

            foreach (var network in project.Networks.Values.Where(network => !network.External))
            {
                await this.CreateNetworkIfMissingAsync(
                    project.Name,
                    ComposeSwarmPlanner.StackResourceName(project.Name, network),
                    network.Labels,
                    existingNames,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task CreateNetworkIfMissingAsync(
            string projectName,
            string name,
            IReadOnlyDictionary<string, string> labels,
            HashSet<string> existingNames,
            CancellationToken cancellationToken)
        {
            if (existingNames.Contains(name))
            {
                return;
            }

            await this.engine.CreateNetworkAsync(
                new NetworkCreateParameters
                {
                    Name = name,
                    Driver = "overlay",
                    Labels = ResourceLabels(projectName, labels),
                },
                cancellationToken).ConfigureAwait(false);
            existingNames.Add(name);
        }

        private async Task<IReadOnlyDictionary<string, string>> EnsureConfigsAsync(
            ComposeProject project,
            ComposeSwarmExecutionOptions options,
            ComposeMaterializationPolicy materializationPolicy,
            CancellationToken cancellationToken)
        {
            var ids = new SortedDictionary<string, string>(StringComparer.Ordinal);
            AddExplicitIds(ids, options.ExternalConfigIds);
            var existing = await this.engine.ListConfigsAsync(
                new ConfigListParameters
                {
                    Filters = StackFilter(project.Name),
                },
                cancellationToken).ConfigureAwait(false);
            foreach (var config in existing)
            {
                if (config.Specification?.Name is { Length: > 0 } name)
                {
                    ids[name] = config.Id;
                }
            }

            foreach (var config in project.Configs.Values.Where(config => !config.External))
            {
                var name = ComposeSwarmPlanner.SwarmResourceName(project.Name, config);
                if (ids.ContainsKey(name))
                {
                    continue;
                }

                var material = await ComposeMaterializer.MaterializeAsync(
                    config,
                    ComposeMaterialKind.Config,
                    materializationPolicy,
                    cancellationToken).ConfigureAwait(false);
                ids[name] = await this.CreateConfigAsync(
                    project.Name,
                    name,
                    config,
                    material,
                    cancellationToken).ConfigureAwait(false);
            }

            return new ReadOnlyDictionary<string, string>(ids);
        }

        private async Task<IReadOnlyDictionary<string, string>> EnsureSecretsAsync(
            ComposeProject project,
            ComposeSwarmExecutionOptions options,
            ComposeMaterializationPolicy materializationPolicy,
            CancellationToken cancellationToken)
        {
            var ids = new SortedDictionary<string, string>(StringComparer.Ordinal);
            AddExplicitIds(ids, options.ExternalSecretIds);
            var existing = await this.engine.ListSecretsAsync(
                new SecretListParameters
                {
                    Filters = StackFilter(project.Name),
                },
                cancellationToken).ConfigureAwait(false);
            foreach (var secret in existing)
            {
                if (secret.Specification?.Name is { Length: > 0 } name)
                {
                    ids[name] = secret.Id;
                }
            }

            foreach (var secret in project.Secrets.Values.Where(secret => !secret.External))
            {
                var name = ComposeSwarmPlanner.SwarmResourceName(project.Name, secret);
                if (ids.ContainsKey(name))
                {
                    continue;
                }

                var material = await ComposeMaterializer.MaterializeAsync(
                    secret,
                    ComposeMaterialKind.Secret,
                    materializationPolicy,
                    cancellationToken).ConfigureAwait(false);
                ids[name] = await this.CreateSecretAsync(
                    project.Name,
                    name,
                    secret,
                    material,
                    cancellationToken).ConfigureAwait(false);
            }

            return new ReadOnlyDictionary<string, string>(ids);
        }

        private async Task<string> CreateConfigAsync(
            string projectName,
            string name,
            ComposeResource resource,
            ComposeMaterial material,
            CancellationToken cancellationToken)
        {
            var data = material.Value
                ?? throw new DockerConfigurationException(
                    $"Stack config '{name}' did not produce material bytes.");
            var response = await this.engine.CreateConfigAsync(
                new ConfigCreateParameters
                {
                    Name = name,
                    Labels = ResourceLabels(projectName, resource.Labels),
                    Data = data,
                },
                cancellationToken).ConfigureAwait(false);
            return RequireId(response.Id, "config", name);
        }

        private async Task<string> CreateSecretAsync(
            string projectName,
            string name,
            ComposeResource resource,
            ComposeMaterial material,
            CancellationToken cancellationToken)
        {
            var data = material.Value
                ?? throw new DockerConfigurationException(
                    $"Stack secret '{name}' did not produce material bytes.");
            var response = await this.engine.CreateSecretAsync(
                new SecretCreateParameters
                {
                    Name = name,
                    Labels = ResourceLabels(projectName, resource.Labels),
                    Data = data,
                },
                cancellationToken).ConfigureAwait(false);
            return RequireId(response.Id, "secret", name);
        }

        private async Task<Dictionary<string, SwarmServiceResponse>> ListStackServicesAsync(
            string projectName,
            CancellationToken cancellationToken)
        {
            var services = await this.engine.ListServicesAsync(
                new SwarmServiceListParameters
                {
                    Filters = StackFilter(projectName),
                },
                cancellationToken).ConfigureAwait(false);
            return services
                .Where(service => ServiceName(service) is not null)
                .ToDictionary(service => ServiceName(service)!, StringComparer.Ordinal);
        }

        private async Task PruneServicesAsync(
            ComposeSwarmPlan plan,
            Dictionary<string, SwarmServiceResponse> existing,
            CancellationToken cancellationToken)
        {
            var desired = plan.Services.Select(service => service.Parameters.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var service in existing.Values)
            {
                if (desired.Contains(ServiceName(service)!))
                {
                    continue;
                }

                await this.engine.RemoveServiceAsync(service.Id, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
