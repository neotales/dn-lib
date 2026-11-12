using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// The Engine effect a plan operation asks for.
    /// </summary>
    public enum ComposePlanOperationKind
    {
        /// <summary>
        /// Pull the image a service names.
        /// </summary>
        PullImage,

        /// <summary>
        /// Create a network the project owns.
        /// </summary>
        CreateNetwork,

        /// <summary>
        /// Create a volume the project owns.
        /// </summary>
        CreateVolume,

        /// <summary>
        /// Create a container for a service.
        /// </summary>
        CreateContainer,

        /// <summary>
        /// Start a container that was just created.
        /// </summary>
        StartContainer,

        /// <summary>
        /// Stop a running container.
        /// </summary>
        StopContainer,

        /// <summary>
        /// Remove a container, with or without its volumes.
        /// </summary>
        RemoveContainer,

        /// <summary>
        /// Remove a network the project owns.
        /// </summary>
        RemoveNetwork,

        /// <summary>
        /// Remove a volume the project owns.
        /// </summary>
        RemoveVolume,
    }

    /// <summary>A single explicit Engine intent. A plan is data only and cannot contact Docker.</summary>
    public sealed record ComposePlanOperation(
        string Id,
        ComposePlanOperationKind Kind,
        string ResourceName,
        IReadOnlyDictionary<string, string> Labels,
        IReadOnlyDictionary<string, string> Intent,
        bool IsDestructive,
        bool IsExternallyVisible);

    /// <summary>
    /// One reason a plan operation was refused by a policy.
    /// </summary>
    /// <param name="Code">
    /// A stable code such as `CP3001`, which a caller matches on rather than parsing the message.
    /// </param>
    /// <param name="Message">
    /// What is wrong, in one sentence, with no fix applied for the caller.
    /// </param>
    /// <param name="Operation">
    /// The plan operation being evaluated or refused.
    /// </param>
    public sealed record ComposePolicyViolation(string Code, string Message, ComposePlanOperation Operation);

    /// <summary>Called before an operation is included in a plan; returning a violation rejects planning.</summary>
    public interface IComposePlanPolicy
    {
        /// <summary>
        /// Returns the violation that refuses this operation, or null to allow it.
        /// </summary>
        /// <param name="operation">
        /// The plan operation being evaluated.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        ComposePolicyViolation? Evaluate(ComposePlanOperation operation);
    }

    /// <summary>Default allow-list policy with explicit host-impact switches.</summary>
    public sealed record ComposePlanPolicy : IComposePlanPolicy
    {

        /// <summary>
        /// Gets a value indicating whether a bind mount may reach outside the project directory.
        /// </summary>
        public bool AllowHostPaths
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a service may request a host device.
        /// </summary>
        public bool AllowDevices
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a service may ask for privileged mode.
        /// </summary>
        public bool AllowPrivilegedServices
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a port may be published on the host, which exposes a
        /// container outside the host firewall.
        /// </summary>
        public bool AllowPublishedPorts
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the plan may pull an image rather than requiring it to be
        /// present.
        /// </summary>
        public bool AllowImagePulls { get; init; } = true;

        /// <summary>
        /// Gets a value indicating whether a build context may reach outside the project directory.
        /// </summary>
        public bool AllowBuildContexts
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a mount of the Docker socket is permitted, which is
        /// equivalent to host root.
        /// </summary>
        public bool AllowDockerSocketMounts
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the `extends` and `include` fields may be expanded into the
        /// plan.
        /// </summary>
        public bool AllowCompositionFields
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a `pre_start` lifecycle hook is permitted, because it runs a
        /// command before the service is started.
        /// </summary>
        public bool AllowPreStartHooks
        {
            get; init;
        }

        /// <inheritdoc/>
        public ComposePolicyViolation? Evaluate(ComposePlanOperation operation)
        {
            var denied = (operation.Kind == ComposePlanOperationKind.PullImage && !this.AllowImagePulls)
                || (operation.Intent.ContainsKey("hostPath") && !this.AllowHostPaths)
                || (operation.Intent.ContainsKey("device") && !this.AllowDevices)
                || (operation.Intent.ContainsKey("privileged") && !this.AllowPrivilegedServices)
                || (operation.Intent.ContainsKey("publishedPort") && !this.AllowPublishedPorts)
                || (operation.Intent.ContainsKey("buildContext") && !this.AllowBuildContexts)
                || (operation.Intent.ContainsKey("dockerSocket") && !this.AllowDockerSocketMounts)
                || (operation.Intent.ContainsKey("compositionUnsupported") && !this.AllowCompositionFields)
                || (operation.Intent.ContainsKey("preStartUnsupported") && !this.AllowPreStartHooks);
            return denied ? new("CP4001", $"Policy rejected {operation.Kind} for '{operation.ResourceName}'.", operation) : null;
        }
    }

    /// <summary>
    /// Caller-owned switches that shape a plan without changing the project.
    /// </summary>
    public sealed record ComposePlanOptions
    {

        /// <summary>
        /// Gets the policy every operation passes before it is expressed.
        /// </summary>
        public IComposePlanPolicy? Policy
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the image pull operations are included in the plan.
        /// </summary>
        public bool PullImages { get; init; } = true;

        /// <summary>
        /// Gets a value indicating whether the removal operations are included, which is what a `down`
        /// needs.
        /// </summary>
        public bool IncludeDownOperations
        {
            get; init;
        }
    }

    /// <summary>Serializable, deterministic and daemon-free description of a Compose lifecycle.</summary>
    public sealed record ComposePlan(
        string ProjectName,
        string ConfigurationDigest,
        string ConfigJson,
        IReadOnlyList<ComposePlanOperation> Operations);

    /// <summary>
    /// Renders the Engine request a plan operation would send, as text, without contacting Docker.
    /// </summary>
    public static class ComposeConfigRenderer
    {

        private const string Redacted = "<redacted>";
        private static readonly Regex sensitiveName = new(
            "(?:password|passwd|secret|token|credential|api[_-]?key|auth)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Renders the supported normalized model as canonical JSON, never exposing secret-like values.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static string Render(ComposeProject project)
        {
            ArgumentNullException.ThrowIfNull(project);
            var config = new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["name"] = project.Name,
                ["services"] = project.Services.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => Service(pair.Value), StringComparer.Ordinal),
                ["networks"] = Resources(project.Networks),
                ["volumes"] = Resources(project.Volumes),
                ["configs"] = Resources(project.Configs),
                ["secrets"] = Resources(project.Secrets),
                ["models"] = project.Models.Keys.OrderBy(name => name, StringComparer.Ordinal),
            };
            return JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" });
        }

        private static object Service(ComposeService service)
            => new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["image"] = service.Image,
                ["command"] = service.Command,
                ["entrypoint"] = service.Entrypoint,
                ["working_dir"] = service.WorkingDirectory,
                ["user"] = service.User,
                ["restart"] = service.Restart is null
                ? null
                : new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["name"] = service.Restart.Name,
                    ["maximum_retry_count"] = service.Restart.MaximumRetryCount,
                },
                ["dns"] = service.Dns,
                ["env_file"] = service.EnvFiles,
                ["hostname"] = service.Hostname,
                ["extra_hosts"] = service.ExtraHosts,
                ["expose"] = service.Expose,
                ["tty"] = service.Tty,
                ["stdin_open"] = service.StdinOpen,
                ["cap_add"] = service.CapAdd,
                ["cap_drop"] = service.CapDrop,
                ["read_only"] = service.ReadOnly,
                ["init"] = service.Init,
                ["shm_size"] = service.ShmSize,
                ["stop_signal"] = service.StopSignal,
                ["stop_grace_period_ns"] = service.StopGracePeriodNanoseconds,
                ["tmpfs"] = service.Tmpfs,
                ["ulimits"] = service.Ulimits.Select(limit => new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["name"] = limit.Name,
                    ["soft"] = limit.Soft,
                    ["hard"] = limit.Hard,
                }),
                ["group_add"] = service.GroupAdd,
                ["sysctls"] = service.Sysctls,
                ["security_opt"] = service.SecurityOpt,
                ["platform"] = service.Platform,
                ["dns_search"] = service.DnsSearch,
                ["logging"] = service.Logging is null
                ? null
                : new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["driver"] = service.Logging.Driver,
                    ["options"] = service.Logging.Options,
                },
                ["network_mode"] = service.NetworkMode,
                ["ipc"] = service.Ipc,
                ["pid"] = service.Pid,
                ["userns_mode"] = service.UsernsMode,
                ["cpus"] = service.Cpus,
                ["mem_limit"] = service.MemoryLimit,
                ["mem_reservation"] = service.MemoryReservation,
                ["pids_limit"] = service.PidsLimit,
                ["cpu_shares"] = service.CpuShares,
                ["cpu_period"] = service.CpuPeriod,
                ["cpu_quota"] = service.CpuQuota,
                ["cpuset"] = service.CpuSet,
                ["mac_address"] = service.MacAddress,
                ["use_api_socket"] = service.UseApiSocket,
                ["domainname"] = service.Domainname,
                ["dns_opt"] = service.DnsOpt,
                ["uts"] = service.Uts,
                ["volumes_from"] = service.VolumesFrom,
                ["pull_policy"] = service.PullPolicy,
                ["gpus"] = service.Gpus.Select(gpu => new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["driver"] = gpu.Driver,
                    ["count"] = gpu.Count,
                    ["device_ids"] = gpu.DeviceIds,
                    ["capabilities"] = gpu.Capabilities,
                    ["options"] = gpu.Options,
                }),
                ["healthcheck"] = service.Healthcheck is null
                ? null
                : new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["test"] = service.Healthcheck.Test,
                    ["interval_ns"] = service.Healthcheck.IntervalNanoseconds,
                    ["timeout_ns"] = service.Healthcheck.TimeoutNanoseconds,
                    ["start_period_ns"] = service.Healthcheck.StartPeriodNanoseconds,
                    ["start_interval_ns"] = service.Healthcheck.StartIntervalNanoseconds,
                    ["retries"] = service.Healthcheck.Retries,
                    ["disable"] = service.Healthcheck.Disable,
                },
                ["privileged"] = service.Privileged,
                ["devices"] = service.Devices,
                ["environment"] = service.Environment.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => sensitiveName.IsMatch(pair.Key) ? Redacted : pair.Value, StringComparer.Ordinal),
                ["ports"] = service.Ports.Select(port => new SortedDictionary<string, object?>(StringComparer.Ordinal) { ["target"] = port.Target, ["published"] = port.Published, ["protocol"] = port.Protocol, ["host_ip"] = port.HostIp }),
                ["volumes"] = service.Mounts.Select(mount => new SortedDictionary<string, object?>(StringComparer.Ordinal) { ["type"] = mount.Type.ToString().ToLowerInvariant(), ["source"] = mount.Source, ["target"] = mount.Target, ["read_only"] = mount.ReadOnly }),
                ["depends_on"] = service.DependsOn.OrderBy(dependency => dependency.Service, StringComparer.Ordinal).ToDictionary(dependency => dependency.Service, dependency => dependency.Condition, StringComparer.Ordinal),
                ["networks"] = service.Networks.OrderBy(network => network.Name, StringComparer.Ordinal).ToDictionary(network => network.Name, network => network.Aliases, StringComparer.Ordinal),
                ["network_settings"] = service.Networks.OrderBy(network => network.Name, StringComparer.Ordinal).ToDictionary(network => network.Name, network => new SortedDictionary<string, object?>(StringComparer.Ordinal) { ["mac_address"] = network.MacAddress, ["priority"] = network.Priority }, StringComparer.Ordinal),
                ["configs"] = service.Configs.Select(reference => reference.Source),
                ["secrets"] = service.Secrets.Select(reference => reference.Source),
                ["material_mounts"] = service.Configs.Concat(service.Secrets).Select(reference => new SortedDictionary<string, object?>(StringComparer.Ordinal) { ["source"] = reference.Source, ["target"] = reference.Target, ["read_only"] = true }),
                ["labels"] = service.Labels.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => sensitiveName.IsMatch(pair.Key) ? Redacted : pair.Value, StringComparer.Ordinal),
                ["annotations"] = service.Annotations.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => sensitiveName.IsMatch(pair.Key) ? Redacted : pair.Value, StringComparer.Ordinal),
                ["isolation"] = service.Isolation,
                ["runtime"] = service.Runtime,
                ["oom_kill_disable"] = service.OomKillDisable,
                ["oom_score_adj"] = service.OomScoreAdj,
                ["attach"] = service.Attach,
                ["label_file"] = service.LabelFiles,
                ["profiles"] = service.Profiles.OrderBy(profile => profile, StringComparer.Ordinal),
                ["deploy"] = service.Deploy is null
                ? null
                : new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["replicas"] = service.Deploy.Replicas,
                    ["endpoint_mode"] = service.Deploy.EndpointMode,
                    ["placement_constraints"] = service.Deploy.PlacementConstraints
                        .OrderBy(value => value, StringComparer.Ordinal),
                    ["update"] = PlanUpdate(service.Deploy.UpdateConfig),
                    ["rollback"] = PlanUpdate(service.Deploy.RollbackConfig),
                    ["preserved_fields"] = service.Deploy.Preserved.Keys.OrderBy(key => key, StringComparer.Ordinal),
                },
                ["composition"] = service.Composition is null
                ? null
                : new SortedDictionary<string, object?>
                {
                    ["provider"] = service.Composition.Provider,
                    ["provider_options"] = service.Composition.ProviderOptions
                        .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                        .ToDictionary(pair => pair.Key, pair => sensitiveName.IsMatch(pair.Key) ? Redacted : pair.Value, StringComparer.Ordinal),
                    ["models"] = service.Composition.Models,
                    ["extends_service"] = service.Composition.ExtendSource,
                    ["extends_file"] = service.Composition.ExtendFile,
                    ["links"] = service.Composition.Links,
                },
                ["lifecycle"] = new SortedDictionary<string, object?>
                {
                    ["pre_start"] = service.Lifecycle.PreStart.Select(Hook),
                    ["post_start"] = service.Lifecycle.PostStart.Select(Hook),
                    ["pre_stop"] = service.Lifecycle.PreStop.Select(Hook),
                },
                ["resource_namespaces"] = service.Resources is null
                ? null
                : new SortedDictionary<string, object?>
                {
                    ["blkio_config"] = service.Resources.BlockIO,
                    ["credential_spec"] = service.Resources.CredentialSpec,
                    ["device_cgroup_rules"] = service.Resources.DeviceCgroupRules,
                    ["cpu_count"] = service.Resources.CpuCount,
                    ["cpu_percent"] = service.Resources.CpuPercent,
                    ["cpu_rt_period"] = service.Resources.CpuRealTimePeriod,
                    ["cpu_rt_runtime"] = service.Resources.CpuRealTimeRuntime,
                    ["cgroup"] = service.Resources.Cgroup,
                    ["storage_opt"] = service.Resources.StorageOptions,
                    ["memswap_limit"] = service.Resources.MemorySwapLimit,
                    ["mem_swappiness"] = service.Resources.MemorySwappiness,
                },
                ["develop_watch"] = service.DevelopWatch.OrderBy(rule => rule.Path, StringComparer.Ordinal).ThenBy(rule => rule.Target, StringComparer.Ordinal).Select(rule => new SortedDictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = rule.Path,
                    ["target"] = rule.Target,
                    ["action"] = WatchAction(rule.Action),
                    ["ignore"] = rule.Ignore.OrderBy(value => value, StringComparer.Ordinal),
                    ["initial_sync"] = rule.InitialSync,
                }),
            };

        private static object Hook(ComposeLifecycleHook hook)
            => new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["command"] = hook.Command,
                ["user"] = hook.User,
                ["working_dir"] = hook.WorkingDirectory,
                ["environment"] = hook.Environment,
                ["privileged"] = hook.Privileged,
            };

        private static SortedDictionary<string, object?>? PlanUpdate(
            ComposeUpdateSettings? settings)
        {
            if (settings is null)
                return null;

            return new SortedDictionary<string, object?>(StringComparer.Ordinal)
            {
                ["parallelism"] = settings.Parallelism,
                ["delay_ns"] = settings.DelayNanoseconds,
                ["failure_action"] = settings.FailureAction,
                ["monitor_ns"] = settings.MonitorNanoseconds,
                ["max_failure_ratio"] = settings.MaxFailureRatio,
                ["order"] = settings.Order,
            };
        }

        private static string WatchAction(ComposeWatchAction action)
            => action switch
            {
                ComposeWatchAction.Sync => "sync",
                ComposeWatchAction.Rebuild => "rebuild",
                ComposeWatchAction.Restart => "restart",
                ComposeWatchAction.SyncAndRestart => "sync+restart",
                _ => throw new ArgumentOutOfRangeException(nameof(action)),
            };

        private static object Resources(
            IReadOnlyDictionary<string, ComposeResource> resources)
            => resources
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(
                    pair => pair.Key,
                    pair => new SortedDictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["name"] = pair.Value.Name,
                        ["driver"] = pair.Value.Driver,
                        ["driver_opts"] = pair.Value.DriverOptions
                            .OrderBy(label => label.Key, StringComparer.Ordinal)
                            .ToDictionary(
                                label => label.Key,
                                label => sensitiveName.IsMatch(label.Key)
                                    ? Redacted
                                    : label.Value,
                                StringComparer.Ordinal),
                        ["attachable"] = pair.Value.Attachable,
                        ["enable_ipv4"] = pair.Value.EnableIPv4,
                        ["enable_ipv6"] = pair.Value.EnableIPv6,
                        ["internal"] = pair.Value.Internal,
                        ["ipam"] = pair.Value.Ipam,
                        ["external"] = pair.Value.External,
                        ["file"] = pair.Value.File,
                        ["environment"] = pair.Value.Environment is null
                            ? null
                            : Redacted,
                        ["content"] = pair.Value.Content is null ? null : Redacted,
                        ["labels"] = pair.Value.Labels
                            .OrderBy(label => label.Key, StringComparer.Ordinal)
                            .ToDictionary(
                                label => label.Key,
                                label => sensitiveName.IsMatch(label.Key)
                                    ? Redacted
                                    : label.Value,
                                StringComparer.Ordinal),
                    },
                    StringComparer.Ordinal);
    }

    /// <summary>
    /// Turns a resolved project into the ordered Engine operations that would realise it.
    /// </summary>
    public static class ComposePlanner
    {
        private static readonly IReadOnlyDictionary<string, string> emptyIntent = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));

        /// <summary>
        /// Builds the ordered operations that would realise the project. It contacts no daemon.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposePlan Create(ComposeProject project, ComposePlanOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(project);
            if (project.Diagnostics.Any(diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error))
                throw new DockerConfigurationException("Compose project contains validation errors and cannot be planned.");
            options ??= new ComposePlanOptions();
            var config = ComposeConfigRenderer.Render(project);
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config))).ToLowerInvariant();
            var operations = new List<ComposePlanOperation>();
            foreach (var resource in project.Networks.Values.Where(resource => !resource.External).OrderBy(resource => resource.Key, StringComparer.Ordinal))
                Add(Create("network", ComposePlanOperationKind.CreateNetwork, ResourceName(project.Name, resource), ResourceLabels(project, null, digest, resource.Labels), NetworkIntent(resource), false, true));
            foreach (var resource in project.Volumes.Values.Where(resource => !resource.External).OrderBy(resource => resource.Key, StringComparer.Ordinal))
                Add(Create("volume", ComposePlanOperationKind.CreateVolume, ResourceName(project.Name, resource), ResourceLabels(project, null, digest, resource.Labels), VolumeIntent(resource), false, true));
            foreach (var name in project.DependencyOrder)
            {
                var service = project.Services[name];
                var labels = ResourceLabels(project, service.Name, digest, service.Labels);
                if (options.PullImages && ComposeProject.PlansImagePull(service))
                {
                    Add(Create(
                        "pull",
                        ComposePlanOperationKind.PullImage,
                        service.Image!,
                        labels,
                        PullIntent(service.PullPolicy),
                        false,
                        true));
                }

                for (var replica = 1; replica <= service.Replicas; replica++)
                {
                    var container = ContainerName(project.Name, service.Name, replica, service.ContainerName);
                    Add(Create(
                        "container",
                        ComposePlanOperationKind.CreateContainer,
                        container,
                        labels,
                        Intent(service),
                        false,
                        true));
                    Add(Create(
                        "start",
                        ComposePlanOperationKind.StartContainer,
                        container,
                        labels,
                        emptyIntent,
                        false,
                        true));
                }
            }

            if (options.IncludeDownOperations)
            {
                foreach (var name in project.DependencyOrder.Reverse())
                {
                    var service = project.Services[name];
                    for (var replica = service.Replicas; replica >= 1; replica--)
                    {
                        Add(Create(
                            "remove-container",
                            ComposePlanOperationKind.RemoveContainer,
                            ContainerName(project.Name, service.Name, replica, service.ContainerName),
                            ResourceLabels(project, service.Name, digest, service.Labels),
                            emptyIntent,
                            true,
                            true));
                    }
                }

                foreach (var resource in project.Networks.Values.Where(resource => !resource.External).OrderByDescending(resource => resource.Key, StringComparer.Ordinal))
                {
                    Add(Create(
                        "remove-network",
                        ComposePlanOperationKind.RemoveNetwork,
                        ResourceName(project.Name, resource),
                        ResourceLabels(project, null, digest, resource.Labels),
                        emptyIntent,
                        true,
                        true));
                }

                foreach (var resource in project.Volumes.Values.Where(resource => !resource.External).OrderByDescending(resource => resource.Key, StringComparer.Ordinal))
                {
                    Add(Create(
                        "remove-volume",
                        ComposePlanOperationKind.RemoveVolume,
                        ResourceName(project.Name, resource),
                        ResourceLabels(project, null, digest, resource.Labels),
                        emptyIntent,
                        true,
                        true));
                }
            }

            return new ComposePlan(project.Name, digest, config, operations);

            void Add(ComposePlanOperation operation)
            {
                var violation = options.Policy?.Evaluate(operation);
                if (violation is not null)
                    throw new DockerConfigurationException($"{violation.Code}: {violation.Message}");
                operations.Add(operation);
            }
        }

        /// <summary>
        /// The container name for one replica, which is what makes an owned container recognisable
        /// later.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="replica">
        /// The one-based replica number the container name is built for.
        /// </param>
        /// <param name="explicitName">
        /// A `container_name` from the document, which replaces the generated name.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string ContainerName(string project, string service, int replica = 1, string? explicitName = null)
            => explicitName ?? $"{project}-{service}-{replica}";

        private static ComposePlanOperation Create(
            string prefix,
            ComposePlanOperationKind kind,
            string resource,
            IReadOnlyDictionary<string, string> labels,
            IReadOnlyDictionary<string, string> intent,
            bool destructive,
            bool externallyVisible)
            => new($"{prefix}:{resource}", kind, resource, labels, intent, destructive, externallyVisible);

        private static string ResourceName(string project, ComposeResource resource)
            => resource.Name == resource.Key ? $"{project}_{resource.Key}" : resource.Name;

        private static IReadOnlyDictionary<string, string> ResourceLabels(
            ComposeProject project,
            string? service,
            string digest,
            IReadOnlyDictionary<string, string> labels)
        {
            var result = new SortedDictionary<string, string>(
                labels.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                StringComparer.Ordinal)
            {
                ["com.docker.compose.project"] = project.Name,
                ["com.docker.compose.version"] = "neotales",
                ["com.neotales.compose.config-digest"] = digest,
            };
            if (service is not null)
                result["com.docker.compose.service"] = service;

            return new ReadOnlyDictionary<string, string>(result);
        }

        private static IReadOnlyDictionary<string, string> VolumeIntent(ComposeResource resource)
        {
            var intent = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (resource.Driver is { Length: > 0 })
                intent["driver"] = resource.Driver;
            if (resource.DriverOptions.Count > 0)
                intent["driverOptions"] = JsonSerializer.Serialize(resource.DriverOptions);
            return new ReadOnlyDictionary<string, string>(intent);
        }

        private static IReadOnlyDictionary<string, string> NetworkIntent(ComposeResource resource)
        {
            var intent = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (resource.Driver is { Length: > 0 })
                intent["driver"] = resource.Driver;
            if (resource.DriverOptions.Count > 0)
                intent["driverOptions"] = JsonSerializer.Serialize(resource.DriverOptions);
            if (resource.Attachable is { } attachable)
                intent["attachable"] = attachable.ToString();
            if (resource.EnableIPv4 is { } enableIPv4)
                intent["enableIPv4"] = enableIPv4.ToString();
            if (resource.EnableIPv6 is { } enableIPv6)
                intent["enableIPv6"] = enableIPv6.ToString();
            if (resource.Internal is { } internalMode)
                intent["internal"] = internalMode.ToString();
            if (resource.Ipam is not null)
                intent["ipam"] = JsonSerializer.Serialize(resource.Ipam);
            return new ReadOnlyDictionary<string, string>(intent);
        }

        private static IReadOnlyDictionary<string, string> Intent(ComposeService service)
        {
            var intent = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (service.Ports.Any(port => port.Published is not null))
                intent["publishedPort"] = "true";
            if (service.Mounts.Any(mount => mount.Type == ComposeMountType.Bind) || service.Secrets.Count > 0 || service.Configs.Count > 0)
                intent["hostPath"] = "true";
            if (service.UseApiSocket || service.Mounts.Any(mount => mount.Source is "/var/run/docker.sock" or "/run/docker.sock"))
                intent["dockerSocket"] = "true";
            if (service.Privileged
                || service.CapAdd.Count > 0
                || service.SecurityOpt.Any(option =>
                    option.Contains("unconfined", StringComparison.OrdinalIgnoreCase))
                || ComposeProject.IsHostNamespace(service.NetworkMode)
                || ComposeProject.IsHostNamespace(service.Ipc)
                || ComposeProject.IsHostNamespace(service.Pid)
                || ComposeProject.IsHostNamespace(service.UsernsMode)
                || ComposeProject.IsHostNamespace(service.Uts))
            {
                intent["privileged"] = "true";
            }

            if (service.Devices.Count > 0 || service.Gpus.Count > 0)
                intent["device"] = "true";
            if (service.Build is not null)
                intent["buildContext"] = "true";
            if (service.Composition is not null)
            {
                intent["compositionUnsupported"] = string.Join(
                    ",",
                    new[]
                    {
                        service.Composition.Provider is null ? null : "provider",
                        service.Composition.Models.Count == 0 ? null : "models",
                        service.Composition.ExtendSource is null ? null : "extends",
                        service.Composition.Links.Count == 0 ? null : "links",
                    }.Where(value => value is not null));
            }

            if (service.Lifecycle.PreStart.Count > 0)
                intent["preStartUnsupported"] = "true";
            return new ReadOnlyDictionary<string, string>(intent);
        }

        private static IReadOnlyDictionary<string, string> PullIntent(string? pullPolicy)
        {
            if (pullPolicy is not { Length: > 0 })
                return emptyIntent;

            return new ReadOnlyDictionary<string, string>(
                new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["pull_policy"] = pullPolicy,
                });
        }
    }
}
