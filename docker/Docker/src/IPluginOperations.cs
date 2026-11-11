namespace Neotales.Docker
{

    /// <summary>Provides operations relating to Docker plugins.</summary>
    public interface IPluginOperations
    {
        /// <summary>Gets installed Docker plugins.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<PluginResponse>> ListPluginsAsync(PluginListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets an installed Docker plugin.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<PluginResponse> InspectPluginAsync(string name, CancellationToken cancellationToken = default);

        /// <summary>Enables a Docker plugin.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task EnablePluginAsync(
            string name,
            PluginEnableParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Disables a Docker plugin.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task DisablePluginAsync(
            string name,
            PluginDisableParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Removes a Docker plugin.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemovePluginAsync(
            string name,
            PluginRemoveParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Changes Docker plugin settings.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task ConfigurePluginAsync(
            string name,
            PluginConfigureParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Gets the privileges required to install a plugin.</summary>
        /// <param name="remote">The peer this side of the exchange is talking to.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<PluginPrivilege>> GetPrivilegesAsync(string remote, CancellationToken cancellationToken = default);

        /// <summary>Installs a plugin and streams progress responses.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One install frame per read, until the caller stops or it ends.</returns>
        IAsyncEnumerable<PluginProgressResponse> InstallPluginAsync(PluginInstallParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Upgrades a plugin.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UpgradePluginAsync(string name, PluginUpgradeParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Creates a plugin from a tar archive.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="archive">The archive bytes to send.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task CreatePluginAsync(string name, Stream archive, CancellationToken cancellationToken = default);

        /// <summary>Pushes a plugin to its registry.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task PushPluginAsync(string name, CancellationToken cancellationToken = default);
    }
}
