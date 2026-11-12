using System.CommandLine;
using System.Net;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class CliFailureTests
    {
        [Fact]
        public void Daemon_json_message_matches_the_docker_cli()
        {
            string body =
                "{\"message\":\"pull access denied for helloworld, "
                + "repository does not exist or may require "
                + "'docker login': denied: requested access to the "
                + "resource is denied\"}\n";

            string text = CliFailures.DescribeDaemon(
                HttpStatusCode.NotFound,
                body);

            Assert.Equal(
                "Error response from daemon: pull access denied for "
                + "helloworld, repository does not exist or may require "
                + "'docker login': denied: requested access to the "
                + "resource is denied",
                text);
        }

        [Fact]
        public void Plain_daemon_body_is_still_prefixed()
        {
            string text = CliFailures.DescribeDaemon(
                HttpStatusCode.InternalServerError,
                "no such container");

            Assert.Equal(
                "Error response from daemon: no such container",
                text);
        }

        [Fact]
        public void Raw_error_returns_the_engine_body()
        {
            CliFailures.UseRawErrors(true);
            try
            {
                string body = "{\"message\":\"No such container: missing\"}\n";
                string text = CliFailures.Present(HttpStatusCode.NotFound, body);
                Assert.Equal(body.Trim(), text);
            }
            finally
            {
                CliFailures.UseRawErrors(false);
            }
        }
    }

    public sealed class RawErrorOptionTests
    {
        [Fact]
        public void Raw_error_is_accepted_on_and_before_a_command()
        {
            ParseResult before = Program.CreateRoot().Parse(
                ["--raw-error", "ps"]);
            ParseResult after = Program.CreateRoot().Parse(
                ["start", "--raw-error", "web"]);

            Assert.Empty(before.Errors);
            Assert.Empty(after.Errors);
            Assert.True(before.GetValue<bool>("--raw-error"));
            Assert.True(after.GetValue<bool>("--raw-error"));
        }

        [Fact]
        public void Raw_error_is_accepted_on_a_nested_command()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
                ["compose", "config", "--raw-error"]);

            Assert.Empty(parsed.Errors);
            Assert.True(parsed.GetValue<bool>("--raw-error"));
        }
    }

    public sealed class ImageNameTests
    {
        [Fact]
        public void Untagged_name_defaults_to_latest()
        {
            PreparedImage prepared = ImageNames.PreparePull("hello-world");

            Assert.Equal("hello-world", prepared.FromImage);
            Assert.Equal("latest", prepared.Tag);
            Assert.True(prepared.UsedDefaultTag);
        }

        [Fact]
        public void Explicit_tag_and_registry_port_stay_intact()
        {
            PreparedImage tagged = ImageNames.PreparePull("hello-world:linux");
            PreparedImage registry = ImageNames.PreparePull(
                "localhost:5000/hello-world");
            PreparedImage digest = ImageNames.PreparePull(
                "hello-world@sha256:abc");

            Assert.Equal("hello-world", tagged.FromImage);
            Assert.Equal("linux", tagged.Tag);
            Assert.False(tagged.UsedDefaultTag);
            Assert.Equal("localhost:5000/hello-world", registry.FromImage);
            Assert.Equal("latest", registry.Tag);
            Assert.True(registry.UsedDefaultTag);
            Assert.Equal("hello-world@sha256:abc", digest.FromImage);
            Assert.Null(digest.Tag);
            Assert.False(digest.UsedDefaultTag);
        }
    }
}
