namespace Neotales.Docker.BuildKit
{
    /// <summary>A cache source available to the BuildKit daemon, such as a registry reference.</summary>
    public sealed class BuildKitCacheImport
    {
        /// <summary>Initializes a new instance of the <see cref="BuildKitCacheImport"/> class.</summary>
        /// <param name="type">The importer type.</param>
        /// <param name="attributes">Importer attributes, such as ref for a registry.</param>
        public BuildKitCacheImport(string type, IReadOnlyDictionary<string, string> attributes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(type);
            ArgumentNullException.ThrowIfNull(attributes);
            if (attributes.Keys.Any(string.IsNullOrWhiteSpace))
                throw new BuildKitConfigurationException("BuildKit cache importer attributes cannot have empty names.");
            this.Type = type;
            this.Attributes = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>(attributes, StringComparer.Ordinal));
        }

        /// <summary>Gets the importer type.</summary>
        public string Type
        {
            get;
        }

        /// <summary>Gets importer-specific attributes.</summary>
        public IReadOnlyDictionary<string, string> Attributes
        {
            get;
        }
    }
}
