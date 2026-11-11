namespace Neotales.Docker.BuildKit
{

    /// <summary>Version reported by BuildKit <c>Control.Info</c>.</summary>
    public sealed class BuildKitCapability
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitCapability"/> class.
        /// <para>
        /// the capability report a buildkitd returns for `Control.Info`.
        /// </para>
        /// </summary>
        /// <param name="package">The BuildKit package name the daemon reported.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="revision">The BuildKit revision the daemon reported, empty when it omits
        ///     one.</param>
        internal BuildKitCapability(string package, string version, string revision)
        {
            this.Package = package;
            this.Version = version;
            this.Revision = revision;
        }

        /// <summary>Gets the BuildKit package name.</summary>
        public string Package
        {
            get;
        }

        /// <summary>Gets the BuildKit version.</summary>
        public string Version
        {
            get;
        }

        /// <summary>Gets the BuildKit revision. Empty when the daemon omits it.</summary>
        public string Revision
        {
            get;
        }

        /// <inheritdoc />
        public override string ToString()
            => $"{this.Package} {this.Version} {this.Revision}";
    }
}
