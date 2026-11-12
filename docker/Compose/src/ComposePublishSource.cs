using System.Globalization;
using System.Text.Json;

namespace Neotales.Docker.Compose
{
    /// <summary>Writes a real Compose document, not the executor's diagnostic/config-hash representation. JSON is a YAML 1.2 subset.</summary>
    internal static class ComposePublishSource
    {
        /// <summary>Writes the retained source with selected services and the resolved project name.</summary>
        /// <param name="project">The resolved source project.</param>
        /// <returns>UTF-8 Compose file content.</returns>
        internal static byte[] Write(ComposeProject project)
        {
            var root = project.PublishSource ?? throw new DockerConfigurationException("Compose publication requires a project resolved from source documents.");
            var entries = root.Entries.Where(entry => entry.Key.Value != "name").Select(entry => entry.Key.Value == "services" && entry.Value is ComposeMappingNode services
                ? entry with
                {
                    Value = services with
                    {
                        Entries = services.Entries.Where(service => project.Services.ContainsKey(service.Key.Value)).ToArray(),
                    },
                } : entry).ToList();
            entries.Insert(0, new(new("name", null, root.Span), new ComposeScalarNode(project.Name, null, root.Span)));
            root = root with
            {
                Entries = entries,
            };
            var snapshot = ComposeProject.Resolve(new ComposeResolvedDocument(root, []), new ComposeResolveOptions { ProjectName = project.Name, Services = project.Services.Keys.ToHashSet(StringComparer.Ordinal) });
            if (ComposeConfigRenderer.Render(snapshot) != ComposeConfigRenderer.Render(project))
                throw new DockerConfigurationException("The project was modified after source resolution; resolve an updated source document before publication.");
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                WriteNode(writer, root);
            return stream.ToArray();
        }

        private static void WriteNode(Utf8JsonWriter writer, ComposeNode node)
        {
            // Resolved source has already been interpolated. Compose consumers must
            // see literal dollars, not reinterpret them in their own environment.
            switch (node)
            {
                case ComposeScalarNode scalar:
                    if (scalar.Plain && (scalar.Value.Length == 0 || scalar.Value is "null" or "~"))
                        writer.WriteNullValue();
                    else if (scalar.Plain && bool.TryParse(scalar.Value, out var boolean))
                        writer.WriteBooleanValue(boolean);
                    else if (scalar.Plain && decimal.TryParse(scalar.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                        writer.WriteNumberValue(number);
                    else
                        writer.WriteStringValue(scalar.Value.Replace("$", "$$", StringComparison.Ordinal));
                    break;
                case ComposeMappingNode mapping:
                    writer.WriteStartObject();
                    foreach (var entry in mapping.Entries)
                    {
                        writer.WritePropertyName(entry.Key.Value);
                        WriteNode(writer, entry.Value);
                    }

                    writer.WriteEndObject();
                    break;
                case ComposeSequenceNode sequence:
                    writer.WriteStartArray();
                    foreach (var item in sequence.Items)
                        WriteNode(writer, item);
                    writer.WriteEndArray();
                    break;
                default:
                    throw new DockerConfigurationException("Unresolved YAML aliases cannot be published.");
            }
        }
    }
}
