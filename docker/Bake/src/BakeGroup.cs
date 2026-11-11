namespace Neotales.Docker.Bake
{

    /// <summary>A bake group and the target names it lists.</summary>
    public sealed class BakeGroup
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BakeGroup"/> class.
        /// </summary>
        /// <param name="name">The group name, which is the key it was written under.</param>
        /// <param name="targets">
        /// The target names the group lists, in file order. Every one of them is a
        /// target the same document defines.
        /// </param>
        internal BakeGroup(string name, IReadOnlyList<string> targets)
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(targets);
            this.Name = name;
            this.Targets = [.. targets];
        }

        /// <summary>Gets the group name.</summary>
        public string Name
        {
            get;
        }

        /// <summary>Gets target names in file order.</summary>
        public IReadOnlyList<string> Targets
        {
            get;
        }
    }
}
