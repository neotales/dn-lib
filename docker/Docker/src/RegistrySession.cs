namespace Neotales.Docker
{

    /// <summary>Obtains registry credentials from caller-owned secret storage.</summary>
    public interface IRegistryCredentialProvider
    {
        /// <summary>Gets credentials for the requested registry without requiring the Docker client to persist them.</summary>
        /// <param name="serverAddress">The registry server address, in the form the Docker
        ///     config file uses rather than a URI.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>What the provider holds for this registry, or null.</returns>
        ValueTask<RegistryAuthentication?> GetCredentialsAsync(string serverAddress, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Represents a disposable, non-persistent registry login session.
    /// Saved login credentials live in <see cref="DockerConfigCredentials"/>,
    /// which this session does not update.
    /// </summary>
    public sealed class DockerRegistrySession : IDisposable, IAsyncDisposable
    {
        private readonly DockerClient client;

        private readonly IRegistryCredentialProvider provider;

        private RegistryAuthentication? authentication;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerRegistrySession"/> class.
        /// <para>
        /// a session that holds registry credentials in memory only.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        /// <param name="serverAddress">The registry server address, in the form the Docker
        ///     config file uses rather than a URI.</param>
        /// <param name="provider">Supplies the credentials for a registry, so a caller can hold
        ///     them in memory rather than on disk.</param>
        internal DockerRegistrySession(DockerClient client, string serverAddress, IRegistryCredentialProvider provider)
        {
            this.client = client;
            this.ServerAddress = string.IsNullOrWhiteSpace(serverAddress) ? throw new ArgumentException("A registry server address is required.", nameof(serverAddress)) : serverAddress;
            this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        }

        /// <summary>Gets the registry address associated with this session.</summary>
        public string ServerAddress
        {
            get;
        }

        /// <summary>Gets a value indicating whether a successful login has retained credentials for subsequent requests.</summary>
        public bool IsLoggedIn
            => this.authentication is not null;

        /// <summary>Obtains caller-owned credentials and authenticates them with Docker Engine.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        public async Task<RegistryAuthenticationResponse> LoginAsync(CancellationToken cancellationToken = default)
        {
            var supplied = await this.provider.GetCredentialsAsync(this.ServerAddress, cancellationToken).ConfigureAwait(false)
                ?? throw new DockerConfigurationException($"Credential provider returned no credentials for registry '{this.ServerAddress}'.");
            if (supplied.ServerAddress is { Length: > 0 } value && !string.Equals(value, this.ServerAddress, StringComparison.OrdinalIgnoreCase))
                throw new DockerConfigurationException($"Credential provider returned credentials for '{value}', not '{this.ServerAddress}'.");

            var request = this.Copy(supplied);
            var response = await this.client.System.AuthenticateRegistryAsync(request, cancellationToken).ConfigureAwait(false);
            this.authentication = request;
            return response;
        }

        /// <summary>Creates authenticated pull parameters for this session's registry.</summary>
        /// <param name="image">The image reference, including any tag or digest.</param>
        /// <param name="tag">The registry tag, including its digest or the platform suffix when
        ///     the caller supplied one.</param>
        /// <param name="platform">The platform the caller wants, in the form BuildKit names
        ///     one.</param>
        /// <returns>Pull parameters carrying this session's authentication.</returns>
        public ImagePullParameters CreatePullParameters(string image, string? tag = null, string? platform = null)
            => new()
            {
                FromImage = image,
                Tag = tag,
                Platform = platform,
                Authentication = this.RequireAuthentication(),
            };

        /// <summary>Creates authenticated push parameters for this session's registry.</summary>
        /// <param name="tag">The registry tag, including its digest or the platform suffix when
        ///     the caller supplied one.</param>
        /// <returns>Push parameters carrying this session's authentication.</returns>
        public ImagePushParameters CreatePushParameters(string? tag = null)
            => new()
            {
                Tag = tag,
                Authentication = this.RequireAuthentication(),
            };

        /// <summary>
        /// Forgets the in-memory credentials. Docker Engine has no logout
        /// endpoint, and this session does not change
        /// <see cref="DockerConfigCredentials"/>.
        /// </summary>
        public void Logout()
            => this.authentication = null;

        /// <inheritdoc />
        public void Dispose()
            => this.Logout();

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            this.Logout();
            return ValueTask.CompletedTask;
        }

        /// <inheritdoc/>
        public override string ToString()
            => $"Docker registry session for '{this.ServerAddress}'";

        private RegistryAuthentication RequireAuthentication()
            => this.authentication is not null
            ? this.Copy(this.authentication)
            : throw new DockerConfigurationException($"Registry session for '{this.ServerAddress}' is not logged in.");

        private RegistryAuthentication Copy(RegistryAuthentication value)
            => new()
            {
                Username = value.Username,
                Password = value.Password,
                ServerAddress = this.ServerAddress,
                IdentityToken = value.IdentityToken,
                RegistryToken = value.RegistryToken,
            };
    }
}
