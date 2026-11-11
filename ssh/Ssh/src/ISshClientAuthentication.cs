namespace Neotales.Ssh
{

    /// <summary>Provides an application-owned public-key signer for client authentication.</summary>
    public interface ISshClientKeySigner
    {
        /// <summary>Gets the SSH public-key algorithm name advertised for this identity.</summary>
        string Algorithm
        {
            get;
        }

        /// <summary>Gets the SSH public-key blob for this identity.</summary>
        ReadOnlyMemory<byte> PublicKeyBlob
        {
            get;
        }

        /// <summary>Signs an SSH userauth payload without exporting private-key material.</summary>
        /// <param name="data">The bytes to sign, which are the userauth request blob.</param>
        /// <param name="cancellationToken">Cancels the signing.</param>
        /// <returns>The signature over the supplied data.</returns>
        ValueTask<byte[]> SignAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
    }

    /// <summary>Provides application-owned GSSAPI user authentication payloads.</summary>
    public interface ISshClientGssApiPolicy
    {
        /// <summary>
        /// Builds the GSSAPI userauth method payload after the method name, or null to skip GSSAPI.
        /// </summary>
        /// <param name="request">The user, service and method the exchange is for.</param>
        /// <param name="cancellationToken">Cancels the exchange.</param>
        /// <returns>The initial GSSAPI payload, or null when the exchange produced none.</returns>
        ValueTask<byte[]?> CreateInitialPayloadAsync(SshClientGssApiRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>Describes a client GSSAPI user authentication attempt.</summary>
    public sealed record SshClientGssApiRequest(string Username, string Service, string Method);
}
