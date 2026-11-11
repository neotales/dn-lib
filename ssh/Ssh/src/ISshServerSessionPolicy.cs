namespace Neotales.Ssh
{

    /// <summary>Authorizes requests made on SSH session channels.</summary>
    public interface ISshServerSessionPolicy
    {
        /// <summary>Decides whether a session request may start.</summary>
        /// <param name="request">What was asked for, before anything has been started.</param>
        /// <param name="cancellationToken">Cancels the decision.</param>
        /// <returns>
        /// <see langword="true"/> to start the requested session, <see langword="false"/>
        /// to fail it. The server denies by default, so a policy that is not
        /// configured refuses everything.
        /// </returns>
        ValueTask<bool> AuthorizeAsync(SshServerSessionRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>Describes an SSH session request before it is started.</summary>
    /// <param name="Username">The authenticated user the request was made for.</param>
    /// <param name="RequestType">The request keyword: <c>exec</c>, <c>shell</c>, <c>subsystem</c> or <c>pty-req</c>.</param>
    /// <param name="Command">The command, for an <c>exec</c> request.</param>
    /// <param name="Subsystem">The subsystem name, for a <c>subsystem</c> request.</param>
    /// <param name="Environment">The environment the peer asked to set, already filtered by the server's own rules.</param>
    /// <param name="Terminal">The terminal the peer asked for, for a <c>pty-req</c> request.</param>
    public sealed record SshServerSessionRequest(
        string Username,
        string RequestType,
        string? Command,
        string? Subsystem,
        IReadOnlyDictionary<string, string> Environment,
        SshTerminalOptions? Terminal);

    /// <summary>A session policy that allows every request.</summary>
    /// <remarks>
    /// This is what a server that has been explicitly configured to delegate its
    /// session decisions uses, and it is a singleton because it holds no state. It
    /// is not the default: a server with no policy denies every request.
    /// </remarks>
    internal sealed class AllowSessionPolicy : ISshServerSessionPolicy
    {
        /// <summary>The single instance, because the policy holds no state.</summary>
        public static readonly AllowSessionPolicy Instance = new();

        /// <summary>Allows the request.</summary>
        /// <param name="request">The request, which this policy does not inspect.</param>
        /// <param name="cancellationToken">Cancels the decision.</param>
        /// <returns><see langword="true"/>.</returns>
        public ValueTask<bool> AuthorizeAsync(SshServerSessionRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(true);
        }
    }

    /// <summary>A session policy that denies every request.</summary>
    /// <remarks>
    /// This is the default for a managed server, because a server that has not been
    /// told what a request means should not run it. It is a singleton because it
    /// holds no state.
    /// </remarks>
    internal sealed class DenySessionPolicy : ISshServerSessionPolicy
    {
        /// <summary>The single instance, because the policy holds no state.</summary>
        public static readonly DenySessionPolicy Instance = new();

        /// <summary>Denies the request.</summary>
        /// <param name="request">The request, which this policy does not inspect.</param>
        /// <param name="cancellationToken">Cancels the decision.</param>
        /// <returns><see langword="false"/>.</returns>
        public ValueTask<bool> AuthorizeAsync(SshServerSessionRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(false);
        }
    }
}
