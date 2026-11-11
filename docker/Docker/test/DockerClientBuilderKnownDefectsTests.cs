namespace Neotales.Docker.Tests
{

    /// <summary>
    /// The assertions the managed SSH backend does not satisfy, kept in the tree
    /// so the day it comes back the day it is proven rather than the day somebody
    /// remembers.
    /// </summary>
    /// <remarks>
    /// The client reached an <c>ssh://</c> Engine endpoint over an in-process SSH
    /// client rather than an OpenSSH process, configured by
    /// <c>DockerClientOptions.ManagedSshClientConfig</c> and a password callback,
    /// and resolved the connection from an OpenSSH configuration document. It is
    /// not here: <c>Neotales.Ssh</c> as published in this repository carries the
    /// formats, the options and the agent protocol, and no client that opens a
    /// connection. The gap is item 1 of
    /// <c>.agents/findings-docker-rest.md</c> and carries a <c>Not supported</c>
    /// row in the compatibility table.
    /// <para>
    /// Each one skips with the reason it is skipped, and the expectation is a
    /// comment rather than an assertion, because the members the assertions named
    /// are not on the surface: a test that does not compile is not a skipped
    /// test, and a test that only skips records the gap where a reader will find
    /// it. The native OpenSSH backend, which is what an <c>ssh://</c> endpoint
    /// uses, is covered by the tests in
    /// <see cref="DockerClientBuilderTests"/>.
    /// </para>
    /// </remarks>
    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerClientBuilderKnownDefectsTests
    {
        private const string Reason =
            "Known gap, recorded in .agents/findings-docker-rest.md item 1: the managed SSH client is not part of the published Neotales.Ssh surface.";

        [Fact]
        public void Build_preserves_managed_ssh_transport_configuration()
        {
            // Expects: the builder keeps a managed SSH client configuration and a
            // password callback and hands both to the client, so an `ssh://`
            // endpoint is reached without an OpenSSH process and without a
            // password in the endpoint URI.
            Assert.Skip(Reason);
        }

        [Fact]
        public void Managed_ssh_transport_resolves_supported_openssh_configuration()
        {
            // Expects: the connection details come from the OpenSSH configuration
            // document, so a `Host` block's HostName, Port, User, IdentityFile
            // and IdentitiesOnly apply; that the URI's own user wins over the
            // document's; and that a configuration naming no host key file is
            // carried through rather than defaulted.
            Assert.Skip(Reason);
        }

        [Fact]
        public void Managed_ssh_transport_rejects_proxy_routes_and_password_uris()
        {
            // Expects: a configuration that routes through ProxyCommand or
            // ProxyJump is refused by name rather than silently ignoring the
            // route, and an `ssh://` URI carrying a password is refused, because
            // a password in a URI is a password in a log.
            Assert.Skip(Reason);
        }
    }
}
