using System.Text.Json;

namespace Neotales.Docker.Bake
{

    /// <summary>
    /// One bake target after <c>inherits</c> has been applied.
    /// </summary>
    /// <remarks>
    /// Core fields are modelled directly and remaining JSON fields are retained in
    /// Options. BakeExecutor validates execution fields before building. This type
    /// itself is the resolved document, not an execution.
    /// </remarks>
    public sealed class BakeTarget
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BakeTarget"/> class.
        /// </summary>
        /// <param name="name">The target name, which is the key it was written under.</param>
        /// <param name="context">The build context, or <see langword="null"/> when the document omits it.</param>
        /// <param name="dockerfile">The Dockerfile path, or <see langword="null"/> when the document omits it.</param>
        /// <param name="tags">The image tags, empty when the document omits them.</param>
        /// <param name="args">The build args after inheritance.</param>
        /// <param name="platforms">The platforms, empty when the document omits them.</param>
        /// <param name="stage">The Dockerfile stage, or <see langword="null"/>.</param>
        /// <param name="noCache">Whether the build skips the cache, or <see langword="null"/>.</param>
        /// <param name="pull">Whether the build pulls first, or <see langword="null"/>.</param>
        /// <param name="options">Additional JSON build fields after inheritance.</param>
        internal BakeTarget(
            string name,
            string? context,
            string? dockerfile,
            IReadOnlyList<string> tags,
            IReadOnlyDictionary<string, string> args,
            IReadOnlyList<string> platforms,
            string? stage,
            bool? noCache,
            bool? pull,
            IReadOnlyDictionary<string, JsonElement> options)
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(tags);
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(platforms);
            this.Name = name;
            this.Context = context;
            this.Dockerfile = dockerfile;
            this.Tags = [.. tags];
            this.Args = new Dictionary<string, string>(args, StringComparer.Ordinal);
            this.Platforms = [.. platforms];
            this.Stage = stage;
            this.NoCache = noCache;
            this.Pull = pull;
            this.Options = new System.Collections.ObjectModel.ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(options, StringComparer.Ordinal));
        }

        /// <summary>Gets additional JSON fields after inheritance. The executor validates these before reading inputs or building; unknown execution fields are refused.</summary>
        public IReadOnlyDictionary<string, JsonElement> Options
        {
            get;
        }

        /// <summary>Gets the bake target name.</summary>
        public string Name
        {
            get;
        }

        /// <summary>Gets the build context. <see langword="null"/> when the file omits it.</summary>
        public string? Context
        {
            get;
        }

        /// <summary>Gets the Dockerfile path. <see langword="null"/> when the file omits it.</summary>
        public string? Dockerfile
        {
            get;
        }

        /// <summary>Gets image tags. Empty when the file omits them.</summary>
        public IReadOnlyList<string> Tags
        {
            get;
        }

        /// <summary>
        /// Gets build args after inheritance.
        /// </summary>
        /// <remarks>
        /// A child key replaces that parent key, and a JSON null removes the key
        /// rather than setting it to an empty value.
        /// </remarks>
        public IReadOnlyDictionary<string, string> Args
        {
            get;
        }

        /// <summary>Gets platforms. Empty when the file omits them.</summary>
        public IReadOnlyList<string> Platforms
        {
            get;
        }

        /// <summary>
        /// Gets the Dockerfile stage from the bake <c>target</c> field.
        /// </summary>
        /// <remarks>
        /// The bake field is named <c>target</c> and the stage it selects is named
        /// <c>target</c> in a Dockerfile too, so the value here is a stage name and
        /// not another bake target.
        /// </remarks>
        public string? Stage
        {
            get;
        }

        /// <summary>Gets <c>no-cache</c>. <see langword="null"/> when the file omits it.</summary>
        public bool? NoCache
        {
            get;
        }

        /// <summary>Gets <c>pull</c>. <see langword="null"/> when the file omits it.</summary>
        public bool? Pull
        {
            get;
        }
    }
}
