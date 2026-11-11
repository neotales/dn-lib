using System.Globalization;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// One OCI platform in a solve request. A list of these is what a
    /// multi-platform solve asks for, and the same shape Buildx sends when
    /// <c>--platform linux/amd64,linux/arm64</c> is used.
    /// </summary>
    public sealed record BuildKitPlatform
    {
        private BuildKitPlatform(string os, string architecture, string? variant)
        {
            this.Os = os;
            this.Architecture = architecture;
            this.Variant = variant;
        }

        /// <summary>Gets the operating system, such as <c>linux</c>.</summary>
        public string Os
        {
            get;
        }

        /// <summary>Gets the architecture, such as <c>amd64</c>.</summary>
        public string Architecture
        {
            get;
        }

        /// <summary>Gets the architecture variant, such as <c>v7</c>, or null.</summary>
        public string? Variant
        {
            get;
        }

        /// <summary>Returns the OCI platform string, for example <c>linux/arm/v7</c>.</summary>
        /// <returns>The platform as the daemon expects it.</returns>
        public override string ToString()
            => this.Variant is null
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"{this.Os}/{this.Architecture}")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"{this.Os}/{this.Architecture}/{this.Variant}");

        /// <summary>Parses one <c>os/arch</c> or <c>os/arch/variant</c> value.</summary>
        /// <param name="value">The platform string.</param>
        /// <returns>The parsed platform.</returns>
        /// <exception cref="BuildKitConfigurationException">
        /// The value is not a platform the daemon can be asked for.
        /// </exception>
        public static BuildKitPlatform Parse(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);

            var parts = value.Split('/', StringSplitOptions.None);
            if (parts.Length is < 2 or > 3)
            {
                throw new BuildKitConfigurationException(
                    $"Platform '{value}' must be os/arch or os/arch/variant.");
            }

            var os = Validate(parts[0], value, "os");
            var architecture = Validate(parts[1], value, "architecture");
            string? variant = null;
            if (parts.Length == 3)
                variant = Validate(parts[2], value, "variant");

            return new BuildKitPlatform(os, architecture, variant);
        }

        /// <summary>Parses a comma-separated platform list the way Compose writes it.</summary>
        /// <param name="value">One or more comma-separated platform strings.</param>
        /// <returns>The parsed platforms, in the order given.</returns>
        public static IReadOnlyList<BuildKitPlatform> ParseList(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            return ParseList(value.Split(',', StringSplitOptions.TrimEntries));
        }

        /// <summary>Parses platform strings that are already split.</summary>
        /// <param name="values">One or more platform strings.</param>
        /// <returns>The parsed platforms, in the order given.</returns>
        public static IReadOnlyList<BuildKitPlatform> ParseList(IReadOnlyList<string> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            if (values.Count == 0)
                throw new BuildKitConfigurationException("A platform list cannot be empty.");

            var platforms = new List<BuildKitPlatform>(values.Count);
            foreach (var value in values)
                platforms.Add(Parse(value));

            return platforms;
        }

        private static string Validate(string part, string value, string name)
        {
            if (part.Length == 0
                || part.Contains(',', StringComparison.Ordinal)
                || part.Contains('/', StringComparison.Ordinal)
                || part.Contains(' ', StringComparison.Ordinal))
            {
                throw new BuildKitConfigurationException(
                    $"Platform '{value}' has an invalid {name} segment.");
            }

            return part.ToLowerInvariant();
        }
    }
}
