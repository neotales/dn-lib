namespace Neotales.Docker.Bake
{

    /// <summary>
    /// An immutable bake plan, with <c>inherits</c> already applied.
    /// </summary>
    /// <remarks>
    /// This type does not build anything. It holds what the document said, resolved,
    /// so a caller can decide which targets to build and hand the rest to whichever
    /// builder it already has.
    /// </remarks>
    public sealed class BakePlan
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BakePlan"/> class.
        /// </summary>
        /// <param name="groups">The groups the document declared, in file order.</param>
        /// <param name="targets">
        /// The targets the document declared, in file order, with <c>inherits</c> applied.
        /// </param>
        internal BakePlan(
            IReadOnlyList<BakeGroup> groups,
            IReadOnlyList<BakeTarget> targets)
        {
            ArgumentNullException.ThrowIfNull(groups);
            ArgumentNullException.ThrowIfNull(targets);
            this.Groups = [.. groups];
            this.Targets = [.. targets];
        }

        /// <summary>Gets groups in file order.</summary>
        public IReadOnlyList<BakeGroup> Groups
        {
            get;
        }

        /// <summary>Gets targets in file order, with <c>inherits</c> applied.</summary>
        public IReadOnlyList<BakeTarget> Targets
        {
            get;
        }
    }
}
