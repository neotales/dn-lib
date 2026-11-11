using System.Collections.ObjectModel;
using System.Text.Json;

namespace Neotales.Docker.Compose
{

    /// <summary>Explicitly enables construction of a Swarm-only execution plan.</summary>
    public sealed record ComposeSwarmExecutionOptions
    {
        /// <summary>Gets a value indicating whether must be set before a Swarm plan can be created.</summary>
        public bool Enabled
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether allows published service ports, which may expose a service outside the Swarm.</summary>
        public bool AllowPublishedPorts
        {
            get; init;
        }

        /// <summary>Gets maps externally managed Docker config names to their immutable Swarm IDs.</summary>
        public IReadOnlyDictionary<string, string>? ExternalConfigIds
        {
            get; init;
        }

        /// <summary>Gets maps externally managed Docker secret names to their immutable Swarm IDs.</summary>
        public IReadOnlyDictionary<string, string>? ExternalSecretIds
        {
            get; init;
        }

        /// <summary>
        /// Gets the authority allowed to resolve config and secret material. A
        /// policy that denies everything is used when this is left unset, so an
        /// unset value never widens what a stack deploy may read.
        /// </summary>
        public ComposeMaterializationPolicy? MaterializationPolicy
        {
            get; init;
        }
    }

    /// <summary>A serializable, non-mutating intent to create a Swarm service.</summary>
    public sealed record ComposeSwarmServicePlan(string Service, SwarmServiceCreateParameters Parameters);

    /// <summary>A serializable intent to create a stack overlay network.</summary>
    public sealed record ComposeStackNetworkPlan(string Network, NetworkCreateParameters Parameters);

    /// <summary>A serializable intent to create a stack config.</summary>
    public sealed record ComposeStackConfigPlan(string Config, ConfigCreateParameters Parameters);

    /// <summary>A serializable intent to create a stack secret.</summary>
    public sealed record ComposeStackSecretPlan(string Secret, SecretCreateParameters Parameters);

    /// <summary>A separate plan type that cannot be passed to the local Compose executor.</summary>
    public sealed record ComposeSwarmPlan(
        string ProjectName,
        string ConfigurationDigest,
        IReadOnlyList<ComposeSwarmServicePlan> Services)
    {
        /// <summary>Gets overlay networks created before services.</summary>
        public IReadOnlyList<ComposeStackNetworkPlan> Networks { get; init; } = [];

        /// <summary>Gets configs created before services.</summary>
        public IReadOnlyList<ComposeStackConfigPlan> Configs { get; init; } = [];

        /// <summary>Gets secrets created before services.</summary>
        public IReadOnlyList<ComposeStackSecretPlan> Secrets { get; init; } = [];
    }

    /// <summary>Builds the vetted local-Compose-to-Swarm service subset without contacting Docker.</summary>
    public static class ComposeSwarmPlanner
    {
        private static readonly Version servicesMinimumApi = new(1, 24);

        /// <summary>
        /// Produces service-create requests for image-based services. Callers must explicitly execute
        /// this plan through a future Swarm executor.
        /// </summary>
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
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeSwarmPlan Create(
            ComposeProject project,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            if (!options.Enabled)
                throw new DockerConfigurationException("Swarm execution requires explicit opt-in.");
            if (!capabilities.SwarmAvailable)
            {
                throw new DockerConfigurationException(
                    "An active Swarm is required for Swarm execution.");
            }

            if (!capabilities.SwarmManager)
            {
                throw new DockerConfigurationException(
                    "An active Swarm manager is required for Swarm execution.");
            }

            if (capabilities.ApiVersion < servicesMinimumApi)
                throw new DockerConfigurationException($"Swarm service execution requires Docker Engine API {servicesMinimumApi} or later.");
            if (project.Diagnostics.Any(diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error))
                throw new DockerConfigurationException("Compose project contains validation errors and cannot be planned.");

            var localPlan = ComposePlanner.Create(project);
            var services = new List<ComposeSwarmServicePlan>();
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                if (string.IsNullOrWhiteSpace(service.Image))
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' requires an image.");
                if (service.ContainerName is not null)
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' cannot use container_name.");
                if (service.Mounts.Any(mount => mount.Type == ComposeMountType.Bind))
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' cannot use local bind mounts.");
                if (service.DependsOn.Count > 0)
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' cannot use local depends_on readiness.");
                RequireResourceIds(project.Name, project.Configs, service.Configs, options.ExternalConfigIds, "config", service.Name);
                RequireResourceIds(project.Name, project.Secrets, service.Secrets, options.ExternalSecretIds, "secret", service.Name);
                if (service.Ports.Any(port => port.HostIp is not null))
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' cannot bind a published port to a host IP.");
                if (!options.AllowPublishedPorts && service.Ports.Any(port => port.Published is not null))
                    throw new DockerConfigurationException($"Swarm service '{service.Name}' has published ports; set AllowPublishedPorts to explicitly permit external exposure.");
                var labels = new SortedDictionary<string, string>(
                    service.Labels.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                    StringComparer.Ordinal)
                {
                    ["com.docker.compose.project"] = project.Name,
                    ["com.docker.compose.service"] = service.Name,
                    ["com.docker.stack.namespace"] = project.Name,
                    ["com.neotales.compose.config-digest"] = localPlan.ConfigurationDigest,
                    ["com.neotales.compose.execution-mode"] = "swarm",
                };
                var configs = service.Configs.Select(reference =>
                {
                    var resource = project.Configs[reference.Source];
                    var name = SwarmResourceName(project.Name, resource);
                    return new
                    {
                        ConfigName = name,
                        ConfigID = ResourceId(resource, name, options.ExternalConfigIds, "config", service.Name),

                        // Engine's Swarm task runtime parses UID/GID even when a
                        // Compose short reference leaves them unspecified. Supply
                        // Docker's normal root-owned, read-only defaults explicitly.
                        File = new
                        {
                            Name = reference.Target,
                            UID = "0",
                            GID = "0",
                            Mode = 292,
                        },
                    };
                }).ToArray();
                var secrets = service.Secrets.Select(reference =>
                {
                    var resource = project.Secrets[reference.Source];
                    var name = SwarmResourceName(project.Name, resource);
                    return new
                    {
                        SecretName = name,
                        SecretID = ResourceId(resource, name, options.ExternalSecretIds, "secret", service.Name),
                        File = new
                        {
                            Name = reference.Target,
                            UID = "0",
                            GID = "0",
                            Mode = 292,
                        },
                    };
                }).ToArray();
                var taskTemplate = JsonSerializer.SerializeToElement(new
                {
                    ContainerSpec = new
                    {
                        Image = service.Image,
                        Command = service.Command,
                        Dir = service.WorkingDirectory,
                        User = service.User,
                        Hostname = service.Hostname,
                        Hosts = service.ExtraHosts,
                        TTY = service.Tty ? true : (bool?)null,
                        OpenStdin = service.StdinOpen ? true : (bool?)null,
                        Env = service.Environment.Select(pair => pair.Value is null ? pair.Key : $"{pair.Key}={pair.Value}").ToArray(),
                        Labels = service.Labels,
                        Configs = configs,
                        Secrets = secrets,
                    },
                    Placement = service.Deploy?.PlacementConstraints.Count > 0 ? new
                    {
                        Constraints = service.Deploy.PlacementConstraints,
                    }
                    : null,
                    Networks = SwarmNetworks(project, service),
                });
                services.Add(new(
                    service.Name,
                    new SwarmServiceCreateParameters
                    {
                        Name = $"{project.Name}_{service.Name}",
                        Labels = new ReadOnlyDictionary<string, string>(labels),
                        TaskTemplate = taskTemplate,
                        Mode = JsonSerializer.SerializeToElement(new { Replicated = new { Replicas = service.Deploy?.Replicas ?? service.Replicas } }),
                        EndpointSpec = EndpointSpec(service),
                        Networks = SwarmNetworks(project, service),
                        UpdateConfig = SwarmUpdateConfig(service.Deploy?.UpdateConfig),
                        RollbackConfig = SwarmUpdateConfig(service.Deploy?.RollbackConfig),
                    }));
            }

            return new ComposeSwarmPlan(project.Name, localPlan.ConfigurationDigest, services);
        }

        /// <summary>
        /// The name a stack resource is created with, which carries the stack namespace prefix.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="resource">
        /// The resource whose material is being resolved.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string StackResourceName(string project, ComposeResource resource)
            => resource.Name == resource.Key ? $"{project}_{resource.Key}" : resource.Name;

        /// <summary>
        /// The name a Swarm config or secret is created with, which carries the stack namespace prefix.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="resource">
        /// The resource whose material is being resolved.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string SwarmResourceName(string project, ComposeResource resource)
            => resource.External ? resource.Name : StackResourceName(project, resource);

        private static void RequireResourceIds(
            string projectName,
            IReadOnlyDictionary<string, ComposeResource> resources,
            IReadOnlyList<ComposeServiceResourceReference> references,
            IReadOnlyDictionary<string, string>? resourceIds,
            string kind,
            string serviceName)
        {
            foreach (var reference in references)
            {
                var resource = resources[reference.Source];
                _ = ResourceId(
                    resource,
                    SwarmResourceName(projectName, resource),
                    resourceIds,
                    kind,
                    serviceName);
            }
        }

        private static string ResourceId(
            ComposeResource resource,
            string name,
            IReadOnlyDictionary<string, string>? resourceIds,
            string kind,
            string serviceName)
        {
            if (resourceIds is not null
                && resourceIds.TryGetValue(name, out var id)
                && !string.IsNullOrWhiteSpace(id))
            {
                return id;
            }

            if (!resource.External)
            {
                throw new DockerConfigurationException(
                    $"Swarm service '{serviceName}' requires {kind} '{resource.Name}' to be external until caller-authorized material provisioning is configured.");
            }

            throw new DockerConfigurationException(
                $"Swarm service '{serviceName}' requires an explicit Docker ID for external {kind} '{name}'.");
        }

        private static JsonElement? SwarmUpdateConfig(ComposeUpdateSettings? settings)
        {
            if (settings is null)
                return null;

            var specification = new Dictionary<string, object?>();
            if (settings.Parallelism is { } parallelism)
                specification["Parallelism"] = parallelism;
            if (settings.DelayNanoseconds is { } delay)
                specification["Delay"] = delay;
            if (settings.FailureAction is { } failureAction)
                specification["FailureAction"] = failureAction;
            if (settings.MonitorNanoseconds is { } monitor)
                specification["Monitor"] = monitor;
            if (settings.MaxFailureRatio is { } ratio)
                specification["MaxFailureRatio"] = ratio;
            if (settings.Order is { } order)
                specification["Order"] = order;

            return specification.Count == 0
                ? null
                : JsonSerializer.SerializeToElement(specification);
        }

        private static JsonElement? SwarmNetworks(ComposeProject project, ComposeService service)
        {
            if (service.Networks.Count == 0)
            {
                return JsonSerializer.SerializeToElement(new[]
                {
                    new
                    {
                        Target = $"{project.Name}_default",
                        Aliases = (IReadOnlyList<string>?)null,
                    },
                });
            }

            var networks = service.Networks.Select(reference => new
            {
                Target = StackResourceName(project.Name, project.Networks[reference.Name]),
                Aliases = reference.Aliases.Count == 0 ? null : reference.Aliases,
            }).ToArray();
            return JsonSerializer.SerializeToElement(networks);
        }

        private static JsonElement? EndpointSpec(ComposeService service)
        {
            if (service.Deploy?.EndpointMode is null && service.Ports.Count == 0)
                return null;
            var specification = new Dictionary<string, object?>();
            if (service.Deploy?.EndpointMode is { } mode)
                specification["Mode"] = mode;
            if (service.Ports.Count > 0)
            {
                specification["Ports"] = service.Ports.Select(PortSpec).ToArray();
            }

            return JsonSerializer.SerializeToElement(specification);
        }

        private static IReadOnlyDictionary<string, object> PortSpec(ComposePort port)
        {
            var specification = new Dictionary<string, object>
            {
                ["Protocol"] = port.Protocol,
                ["TargetPort"] = port.Target,
            };
            if (port.Published is { } published)
                specification["PublishedPort"] = published;
            return specification;
        }
    }
}
