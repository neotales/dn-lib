using System.Text;
using System.Text.Json;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class DockerCliTextTests
    {
        [Fact]
        public void Ps_row_matches_the_docker_columns()
        {
            DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_790_208_372);
            ContainerListResponse container = new()
            {
                Id = "accb1c912456ffff",
                Image = "nginx:1.27-alpine",
                ImageId = "sha256:65645c7bb6a0",
                Command = "/docker-entrypoint.sh nginx -g 'daemon off;'",
                Created = now.ToUnixTimeSeconds() - 1,
                Status = "Up Less than a second",
                Names = ["/ndocker-ps-sample", "/other/link"],
                Ports =
                [
                    new ContainerListPort
                    {
                        Ip = "127.0.0.1",
                        PrivatePort = 80,
                        PublicPort = 32830,
                        Type = "tcp",
                    },
                    new ContainerListPort
                    {
                        PrivatePort = 443,
                        Type = "tcp",
                    },
                ],
            };

            string[] cells = DockerCliText.ContainerCells(container, now);

            Assert.Equal(
                [
                    "accb1c912456",
                    "nginx:1.27-alpine",
                    "\"/docker-entrypoint.…\"",
                    "1 second ago",
                    "Up Less than a second",
                    "443/tcp, 127.0.0.1:32830->80/tcp",
                    "ndocker-ps-sample",
                ],
                cells);
        }

        [Fact]
        public void Images_row_splits_repository_and_tag()
        {
            DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_790_208_372);
            ImagesListResponse image = new()
            {
                Id = "sha256:5e23090353324d887c48ad5e5c56d294eab81588",
                Created = now.ToUnixTimeSeconds() - 60,
                Size = 21778,
                RepositoryTags = ["hello-world:latest"],
            };

            string[] row = Assert.Single(DockerCliText.ImageRows(image, now));

            Assert.Equal("hello-world", row[0]);
            Assert.Equal("latest", row[1]);
            Assert.Equal("5e2309035332", row[2]);
            Assert.Equal("About a minute ago", row[3]);
            Assert.Equal("21.8kB", row[4]);
        }

        [Fact]
        public void Table_separates_columns_by_three_spaces()
        {
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);
            DockerCliText.WriteTable(
                console,
                ["CONTAINER ID", "IMAGE"],
                [["accb1c912456", "nginx"]]);

            Assert.Equal(
                "CONTAINER ID   IMAGE" + Environment.NewLine
                + "accb1c912456   nginx" + Environment.NewLine,
                output.ToString());
        }

        [Fact]
        public void Short_columns_use_docker_minimum_width()
        {
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);
            DockerCliText.WriteTable(
                console,
                ["DRIVER", "VOLUME NAME"],
                [["local", "data"]]);

            Assert.Equal(
                "DRIVER    VOLUME NAME" + Environment.NewLine
                + "local     data" + Environment.NewLine,
                output.ToString());
        }

        [Fact]
        public async Task Raw_inspect_streams_the_formatted_array()
        {
            using JsonDocument document = JsonDocument.Parse(
                """{"Name":"雪","State":{"Running":true}}""");
            using MemoryStream output = new();
            using StreamWriter writer = new(
                output,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                leaveOpen: true);
            CliConsole console = new(writer, new StringWriter(), interactive: false);

            await DockerCliText.WriteRawInspectAsync(
                console,
                document.RootElement,
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "[\n    {\n        \"Name\": \"\\u96EA\",\n        \"State\": {\n            \"Running\": true\n        }\n    }\n]\n",
                Encoding.UTF8.GetString(output.ToArray()));
        }

        [Fact]
        public async Task Raw_inspect_honors_cancellation_before_writing()
        {
            using JsonDocument document = JsonDocument.Parse("""{"Name":"api"}""");
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);
            using CancellationTokenSource cancellation = new();
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => DockerCliText.WriteRawInspectAsync(
                    console,
                    document.RootElement,
                    cancellation.Token));

            Assert.Equal(string.Empty, output.ToString());
        }

        [Fact]
        public void Event_line_matches_docker_events()
        {
            DockerEventResponse item = new()
            {
                Type = "container",
                Action = "start",
                TimeNanoseconds = 1_000_000_005,
                Actor = new DockerEventActor
                {
                    Id = "abc",
                    Attributes = new Dictionary<string, string>
                    {
                        ["name"] = "web",
                        ["image"] = "alpine",
                    },
                },
            };

            Assert.Equal(
                "1970-01-01T00:00:01.000000005Z container start abc (image=alpine, name=web)",
                DockerCliText.FormatEvent(item));
        }
    }
}
