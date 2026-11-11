namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Converts a parsed Compose document into a
    /// <see cref="ComposeBridgeDocument"/>. Bake-only files, <c>x-bake</c>,
    /// and other unknown extensions are rejected instead of dropped.
    /// Unknown service fields the Compose loader already drops are ignored.
    /// YAML anchor fragments (<c>x-common: &amp;common</c>) are reuse
    /// syntax and are not treated as unknown extensions.
    /// </summary>
    public static class ComposeBridge
    {
        private static readonly HashSet<string> topLevelKeys = new(StringComparer.Ordinal)
        {
            "name",
            "version",
            "services",
            "networks",
            "volumes",
            "configs",
            "secrets",
            "include",
        };

        private static readonly HashSet<string> bakeOnlyKeys = new(StringComparer.Ordinal)
        {
            "target",
            "targets",
            "group",
            "groups",
        };

        private static readonly HashSet<string> opaqueMaps = new(StringComparer.Ordinal)
        {
            "environment",
            "labels",
            "annotations",
            "args",
            "options",
            "sysctls",
            "extra_hosts",
            "driver_opts",
        };

        /// <summary>
        /// Converts one parsed Compose document. Deploy settings are read
        /// so <c>deploy.replicas</c> can become the service replica count.
        /// </summary>
        /// <param name="document">The document from <see cref="ComposeDocument.Parse"/>.</param>
        /// <returns>The bridge model.</returns>
        public static ComposeBridgeDocument Convert(ComposeDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);
            return Convert([document], options: null);
        }

        /// <summary>
        /// Converts parsed Compose documents, merged in order.
        /// </summary>
        /// <param name="documents">Documents from <see cref="ComposeDocument.Parse"/>.</param>
        /// <param name="options">Optional resolve options. Project name is kept.</param>
        /// <returns>The bridge model.</returns>
        public static ComposeBridgeDocument Convert(
            IReadOnlyList<ComposeDocument> documents,
            ComposeResolveOptions? options)
        {
            ArgumentNullException.ThrowIfNull(documents);
            if (documents.Count == 0)
                throw new DockerConfigurationException("No Compose document was provided.");

            foreach (var document in documents)
            {
                ArgumentNullException.ThrowIfNull(document);
                RejectUnsupported(document);
            }

            var source = options ?? new ComposeResolveOptions();
            var resolveOptions = source with
            {
                EnableSwarmDeploy = true,
            };
            var resolved = ComposeResolver.Resolve(documents, resolveOptions);
            var project = ComposeProject.Resolve(resolved, resolveOptions);
            ThrowIfErrors(project.Diagnostics);
            return FromProject(project);
        }

        private static void RejectUnsupported(ComposeDocument document)
        {
            ThrowIfErrors(document.Diagnostics);
            if (document.Root is not ComposeMappingNode root)
            {
                throw new DockerConfigurationException(
                    "A Compose document must contain exactly one top-level mapping.");
            }

            var problems = new List<string>();
            RejectTopLevel(root, problems);
            RejectExtensions(root, "$", problems);
            if (problems.Count == 0)
                return;

            throw new DockerConfigurationException(
                string.Join(Environment.NewLine, problems));
        }

        private static void RejectTopLevel(
            ComposeMappingNode root,
            List<string> problems)
        {
            var hasServices = false;
            var bakeOnly = false;
            foreach (var entry in root.Entries)
            {
                if (entry.Key.Value == "services")
                    hasServices = true;
                if (bakeOnlyKeys.Contains(entry.Key.Value))
                    bakeOnly = true;
            }

            if (!hasServices && bakeOnly)
                problems.Add("Bake-only files have no Compose services and cannot be converted.");

            foreach (var entry in root.Entries)
            {
                var key = entry.Key.Value;
                if (key.StartsWith("x-", StringComparison.Ordinal))
                    continue;
                if (topLevelKeys.Contains(key))
                    continue;
                if (!hasServices && bakeOnlyKeys.Contains(key))
                    continue;
                if (key == "models")
                {
                    problems.Add(
                        "Compose field 'models' is not represented by the bridge model.");
                    continue;
                }

                problems.Add(
                    $"Unknown Compose field '{key}' is not represented by the bridge model.");
            }
        }

        private static void RejectExtensions(
            ComposeNode node,
            string path,
            List<string> problems)
        {
            if (node is ComposeSequenceNode sequence)
            {
                for (var index = 0; index < sequence.Items.Count; index++)
                {
                    RejectExtensions(
                        sequence.Items[index],
                        $"{path}[{index}]",
                        problems);
                }

                return;
            }

            if (node is not ComposeMappingNode map)
                return;

            foreach (var entry in map.Entries)
            {
                var key = entry.Key.Value;
                var child = $"{path}.{key}";
                if (key == "x-bake")
                {
                    problems.Add(
                        $"Bake extension 'x-bake' at '{child}' changes build "
                        + "behavior and cannot be converted.");
                }
                else if (key.StartsWith("x-", StringComparison.Ordinal)
                    && !HasAnchor(entry.Value))
                {
                    problems.Add(
                        $"Unknown extension '{key}' at '{child}' is not converted.");
                }

                if (opaqueMaps.Contains(key))
                    continue;

                RejectExtensions(entry.Value, child, problems);
            }
        }

        private static bool HasAnchor(ComposeNode node)
            => node switch
            {
                ComposeMappingNode mapping => mapping.Anchor is { Length: > 0 },
                ComposeSequenceNode sequence => sequence.Anchor is { Length: > 0 },
                ComposeScalarNode scalar => scalar.Anchor is { Length: > 0 },
                _ => false,
            };

        private static void ThrowIfErrors(
            IEnumerable<ComposeDiagnostic> diagnostics)
        {
            var errors = new List<string>();
            foreach (var diagnostic in diagnostics)
            {
                if (diagnostic.Severity != ComposeDiagnosticSeverity.Error)
                    continue;
                errors.Add(diagnostic.Message);
            }

            if (errors.Count == 0)
                return;

            throw new DockerConfigurationException(
                string.Join(Environment.NewLine, errors));
        }

        private static ComposeBridgeDocument FromProject(ComposeProject project)
        {
            var services = new List<ComposeBridgeService>();
            foreach (var service in project.Services.Values.OrderBy(
                static item => item.Name,
                StringComparer.Ordinal))
            {
                services.Add(ToService(service));
            }

            var networks = new List<ComposeBridgeNetwork>();
            foreach (var network in project.Networks.Values.OrderBy(
                static item => item.Key,
                StringComparer.Ordinal))
            {
                networks.Add(new ComposeBridgeNetwork(network.Key));
            }

            var volumes = new List<ComposeBridgeVolume>();
            foreach (var volume in project.Volumes.Values.OrderBy(
                static item => item.Key,
                StringComparer.Ordinal))
            {
                volumes.Add(new ComposeBridgeVolume(volume.Key));
            }

            return new ComposeBridgeDocument(
                ComposeBridgeDocument.CurrentApiVersion,
                ComposeBridgeDocument.CurrentKind,
                services,
                networks,
                volumes);
        }

        private static ComposeBridgeService ToService(ComposeService service)
        {
            var replicas = 1;
            if (service.Deploy?.Replicas is int declared)
                replicas = declared;

            var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var pair in service.Environment.OrderBy(
                static item => item.Key,
                StringComparer.Ordinal))
            {
                environment.Add(pair.Key, pair.Value);
            }

            var ports = new List<ComposeBridgePort>();
            foreach (var port in service.Ports)
            {
                if (port.Published is not int published)
                    continue;
                ports.Add(new ComposeBridgePort(
                    published,
                    port.Target,
                    port.Protocol,
                    port.HostIp));
            }

            var volumes = new List<string>();
            foreach (var mount in service.Mounts)
            {
                if (mount.Type != ComposeMountType.Volume)
                    continue;
                if (string.IsNullOrEmpty(mount.Source))
                    continue;
                if (volumes.Contains(mount.Source, StringComparer.Ordinal))
                    continue;
                volumes.Add(mount.Source);
            }

            volumes.Sort(StringComparer.Ordinal);
            return new ComposeBridgeService(
                service.Name,
                service.Image,
                replicas,
                environment,
                ports,
                volumes);
        }
    }
}
