namespace Neotales.Docker.BuildKit.Tests
{

    /// <summary>
    /// The assertions the in-process key agent does not satisfy, kept in the tree
    /// so the day it comes back the day it is proven rather than the day somebody
    /// remembers.
    /// </summary>
    /// <remarks>
    /// The agent served a private key file over the ssh-agent wire protocol, so a
    /// Dockerfile <c>RUN --mount=type=ssh</c> could reach a private repository
    /// without an agent socket. It is not here: the key reader it is built on,
    /// <c>Neotales.Ssh.SshPrivateKey</c>, is internal to the ssh package and has
    /// no public surface, so nothing in this repository can hand it a key. The gap
    /// is item 1 of <c>.agents/findings-docker-rest.md</c> and carries a
    /// <c>Not supported</c> row in the compatibility table.
    /// <para>
    /// Each one skips with the reason it is skipped, and the expectation is a
    /// comment rather than an assertion, because the members the assertions named
    /// are not on the surface: a test that does not compile is not a skipped test.
    /// The relay itself, over an agent socket, is covered by
    /// <see cref="BuildKitSessionTests"/> and
    /// <see cref="BuildKitSshE2ETests"/>.
    /// </para>
    /// </remarks>
    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.Unit)]
    public sealed class BuildKitKeyAgentKnownDefectsTests
    {
        private const string Reason =
            "Known gap, recorded in .agents/findings-docker-rest.md item 1: the key reader this agent needs is internal to Neotales.Ssh.";

        [Fact]
        public void A_key_file_mount_parses_the_key_and_reports_no_socket()
        {
            // Expects: a mount built from a key file path reports that it serves
            // the key, carries the path so a caller can name it in an error, and
            // reports no agent socket at all.
            Assert.Skip(Reason);
        }

        [Fact]
        public void An_encrypted_key_without_a_passphrase_is_refused_rather_than_prompted()
        {
            // Expects: an encrypted key with no passphrase provider is refused by
            // name, and the message says to supply a provider rather than a
            // prompt. The mount never prompts: a build has no terminal.
            Assert.Skip(Reason);
        }

        [Fact]
        public void An_encrypted_key_with_the_wrong_passphrase_is_refused()
        {
            // Expects: a provider that returns the wrong passphrase is reported as
            // a rejected passphrase rather than a malformed key, so the two
            // failures stay distinguishable.
            Assert.Skip(Reason);
        }

        [Fact]
        public void An_encrypted_key_with_its_passphrase_is_accepted()
        {
            // Expects: a provider that returns the right passphrase produces a
            // mount that serves the key.
            Assert.Skip(Reason);
        }

        [Fact]
        public void A_missing_key_file_is_reported_as_a_configuration_problem()
        {
            // Expects: a key file that cannot be read is a configuration problem
            // naming the path, not an unhandled IO exception, because the path is
            // the only thing a caller can act on.
            Assert.Skip(Reason);
        }

        [Fact]
        public void The_agent_lists_the_key_it_serves()
        {
            // Expects: an SSH_AUTH_IDENTITIES_ANSWER over the relayed stream
            // carries exactly one key, the key the mount was built with, and the
            // comment the mount was given.
            Assert.Skip(Reason);
        }

        [Fact]
        public void The_agent_signs_with_the_key_it_lists()
        {
            // Expects: an SSH2_SIGN_REQUEST is answered with a signature the
            // daemon can verify against the key blob the agent listed, so
            // buildkitd's git fetch accepts it.
            Assert.Skip(Reason);
        }

        [Fact]
        public void The_agent_refuses_to_sign_with_a_key_it_does_not_hold()
        {
            // Expects: a sign request naming a key blob the agent does not hold is
            // refused with the failure code rather than answered, so the agent
            // cannot be used as an oracle for a key it never saw.
            Assert.Skip(Reason);
        }

        [Fact]
        public void The_agent_refuses_to_change_its_identities()
        {
            // Expects: the add, remove and remove-all request types are all
            // refused with the failure code. The agent is read-only: a build must
            // not change the key material the host handed it.
            Assert.Skip(Reason);
        }

        [Fact]
        public void A_malformed_sign_request_fails_the_request_not_the_agent()
        {
            // Expects: a sign request whose string fields run past the end of the
            // message fails that one request with the failure code, and the agent
            // is still serving afterwards.
            Assert.Skip(Reason);
        }
    }
}
