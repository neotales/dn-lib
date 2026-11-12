namespace Neotales.Docker.Compose
{
    /// <summary>Constrains remotely supplied client-side file reads to the fetched resource, and retains its own project directory.</summary>
    public static partial class ComposeResolver
    {
        private static ComposeMappingNode RebaseRemoteFiles(ComposeMappingNode root, string directory, string boundary)
        {
            return root with
            {
                Entries = root.Entries.Select(entry => entry.Key.Value switch
            {
                "services" when entry.Value is ComposeMappingNode services => entry with { Value = services with { Entries = services.Entries.Select(service => service.Value is ComposeMappingNode map ? service with { Value = RebaseService(map) } : service).ToArray() } },
                "configs" or "secrets" when entry.Value is ComposeMappingNode resources => entry with { Value = resources with { Entries = resources.Entries.Select(resource => resource.Value is ComposeMappingNode map ? resource with { Value = RebaseMapField(map, "file", directory) } : resource).ToArray() } },
                _ => entry,
            }).ToArray(),
            };

            ComposeMappingNode RebaseService(ComposeMappingNode service)
            {
                return service with
                {
                    Entries = service.Entries.Select(entry => entry.Key.Value switch
                {
                    "env_file" or "label_file" => entry with { Value = Paths(entry.Value) },
                    "extends" when entry.Value is ComposeMappingNode map => entry with { Value = RebaseMapField(map, "file", directory) },
                    "build" when entry.Value is ComposeScalarNode scalar => entry with { Value = LocalContext(scalar) },
                    "build" when entry.Value is ComposeMappingNode map => entry with { Value = RebaseBuild(map) },
                    _ => entry,
                }).ToArray(),
                };
            }

            ComposeMappingNode RebaseBuild(ComposeMappingNode build)
            {
                var context = (build.Entries.LastOrDefault(entry => entry.Key.Value == "context")?.Value as ComposeScalarNode)?.Value ?? ".";
                var local = !context.Contains("://", StringComparison.Ordinal);
                if (local && build.Entries.LastOrDefault(entry => entry.Key.Value == "dockerfile")?.Value is ComposeScalarNode dockerfile)
                    ComposeRemoteIncludes.RequireContained(Path.GetFullPath(dockerfile.Value, Path.GetFullPath(context, directory)), boundary);
                return build with
                {
                    Entries = build.Entries.Select(entry => entry.Key.Value == "context" && entry.Value is ComposeScalarNode scalar ? entry with { Value = LocalContext(scalar) } : entry).ToArray(),
                };
            }

            ComposeNode Paths(ComposeNode node)
                => node switch
                {
                    ComposeScalarNode scalar => PathValue(scalar, directory),
                    ComposeSequenceNode sequence => sequence with { Items = sequence.Items.Select(Paths).ToArray() },
                    ComposeMappingNode map => RebaseMapField(map, "path", directory),
                    _ => node,
                };

            ComposeMappingNode RebaseMapField(ComposeMappingNode map, string key, string basis)
                => map with
                {
                    Entries = map.Entries.Select(entry => entry.Key.Value == key && entry.Value is ComposeScalarNode scalar ? entry with { Value = PathValue(scalar, basis) } : entry).ToArray(),
                };

            ComposeScalarNode LocalContext(ComposeScalarNode scalar)
                => scalar.Value.Contains("://", StringComparison.Ordinal) ? scalar : PathValue(scalar, directory);

            ComposeScalarNode PathValue(ComposeScalarNode scalar, string basis)
            {
                var path = Path.GetFullPath(scalar.Value, basis);
                ComposeRemoteIncludes.RequireContained(path, boundary);
                return scalar with
                {
                    Value = path,
                    Plain = false,
                };
            }
        }
    }
}
