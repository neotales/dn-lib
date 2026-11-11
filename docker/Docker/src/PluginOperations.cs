namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class PluginOperations : IPluginOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="PluginOperations"/> class.
        /// <para>
        /// the operations for the Engine's plugin endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public PluginOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<PluginResponse>> ListPluginsAsync(PluginListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var plugins = await this.client.SendAsync<PluginResponse[]>(HttpMethod.Get, "plugins", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return plugins;
        }

        /// <inheritdoc/>
        public Task<PluginResponse> InspectPluginAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync<PluginResponse>(HttpMethod.Get, $"plugins/{Uri.EscapeDataString(name)}/json", cancellationToken);
        }

        /// <inheritdoc/>
        public Task EnablePluginAsync(
            string name,
            PluginEnableParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync(HttpMethod.Post, $"plugins/{Uri.EscapeDataString(name)}/enable", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task DisablePluginAsync(
            string name,
            PluginDisableParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync(HttpMethod.Post, $"plugins/{Uri.EscapeDataString(name)}/disable", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemovePluginAsync(
            string name,
            PluginRemoveParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync(HttpMethod.Delete, $"plugins/{Uri.EscapeDataString(name)}", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task ConfigurePluginAsync(
            string name,
            PluginConfigureParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync(HttpMethod.Post, $"plugins/{Uri.EscapeDataString(name)}/set", null, parameters.Arguments, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<PluginPrivilege>> GetPrivilegesAsync(string remote, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(remote);
            var privileges = await this.client.SendAsync<PluginPrivilege[]>(HttpMethod.Get, "plugins/privileges", new Dictionary<string, string?> { ["remote"] = remote }, cancellationToken).ConfigureAwait(false);
            return privileges;
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<PluginProgressResponse> InstallPluginAsync(PluginInstallParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Remote);
            ArgumentNullException.ThrowIfNull(parameters.Privileges);
            return this.client.SendStreamAsync<PluginProgressResponse>(HttpMethod.Post, "plugins/pull", parameters.ToQuery(), null, JsonContent.Create(parameters.Privileges), cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpgradePluginAsync(string name, PluginUpgradeParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Remote);
            ArgumentNullException.ThrowIfNull(parameters.Privileges);
            return this.client.SendAsync(HttpMethod.Post, $"plugins/{Uri.EscapeDataString(name)}/upgrade", parameters.ToQuery(), parameters.Privileges, cancellationToken);
        }

        /// <inheritdoc/>
        public Task CreatePluginAsync(string name, Stream archive, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(archive);
            if (!archive.CanRead)
                throw new ArgumentException("The plugin archive stream must be readable.", nameof(archive));

            var content = new DockerStreamContent(archive);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-tar");
            return this.client.SendAsync(HttpMethod.Post, "plugins/create", new Dictionary<string, string?> { ["name"] = name }, content, cancellationToken);
        }

        /// <inheritdoc/>
        public Task PushPluginAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync(HttpMethod.Post, $"plugins/{Uri.EscapeDataString(name)}/push", cancellationToken);
        }
    }
}
