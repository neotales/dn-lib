using System.Text.Json;
using System.Text.Json.Nodes;

namespace Neotales.Docker.Cli.Compose
{
    /// <summary>Reads Compose settings without executing external command or URL helpers.</summary>
    internal sealed class NdockerComposeConfig
    {
        private readonly IReadOnlySet<string> externalUrlSchemes;

        private NdockerComposeConfig(bool commandSubstitution, IReadOnlySet<string> externalUrlSchemes)
        {
            this.CommandSubstitution = commandSubstitution;
            this.externalUrlSchemes = externalUrlSchemes;
        }

        /// <summary>Gets a value indicating whether command syntax is recognized and rejected explicitly rather than executed.</summary>
        public bool CommandSubstitution
        {
            get;
        }

        /// <summary>Loads user settings, then project settings. No command is started.</summary>
        /// <param name="projectDirectory">The Compose project directory.</param>
        /// <returns>The merged settings.</returns>
        public static NdockerComposeConfig Load(string projectDirectory)
        {
            var merged = new JsonObject();
            foreach (var path in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "ndocker", "ndocker.json"),
                Path.Combine(projectDirectory, "ndocker.json"),
            })
            {
                if (!File.Exists(path))
                    continue;
                try
                {
                    if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject source)
                        throw new DockerConfigurationException("ndocker configuration must be a JSON object.");
                    foreach (var pair in source)
                        merged[pair.Key] = pair.Value?.DeepClone();
                }
                catch (JsonException)
                {
                    throw new DockerConfigurationException("ndocker configuration is not valid JSON.");
                }
            }

            var schemes = merged["urlCommands"] is JsonObject mappings ? mappings.Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return new NdockerComposeConfig(merged["commandSubstitution"]?.GetValue<bool>() ?? false, schemes);
        }

        /// <summary>Rejects external command substitution, including helpers named docker, docker compose, or ssh.</summary>
        /// <param name="commandText">The command expression, never executed or echoed into diagnostics.</param>
        /// <returns>No output; command execution is not supported.</returns>
        public static string? ResolveCommand(string commandText)
            => throw new DockerConfigurationException("External command substitution is rejected by ndocker. Supply values through the Compose library's environment inputs instead.");

        /// <summary>Preserves ordinary URLs and refuses configured external URL helpers.</summary>
        /// <param name="value">The environment value.</param>
        /// <returns>The unchanged value when no helper was configured.</returns>
        public string ResolveUrl(string value)
        {
            var separator = value.IndexOf("://", StringComparison.Ordinal);
            if (separator > 0 && this.externalUrlSchemes.Contains(value[..separator]))
                throw new DockerConfigurationException("External URL helpers are rejected by ndocker. Supply resolved values through the Compose library's environment inputs instead.");
            return value;
        }
    }
}
