using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ComposeImagesTests
    {
        [Fact]
        public void Project_image_references_exclude_ids_and_duplicates()
        {
            IReadOnlyList<ContainerListResponse> containers =
            [
                new ContainerListResponse
                {
                    Image = "example/web:latest",
                    ImageId = "sha256:1111111111111111111111111111111111111111111111111111111111111111",
                },
                new ContainerListResponse
                {
                    Image = "example/web:latest",
                    ImageId = "sha256:1111111111111111111111111111111111111111111111111111111111111111",
                },
                new ContainerListResponse
                {
                    Image = "example/cache@sha256:2222222222222222222222222222222222222222222222222222222222222222",
                },
                new ContainerListResponse
                {
                    Image = "sha256:3333333333333333333333333333333333333333333333333333333333333333",
                    ImageId = "sha256:3333333333333333333333333333333333333333333333333333333333333333",
                },
                new ContainerListResponse
                {
                    Image = "333333333333",
                    ImageId = "sha256:3333333333333333333333333333333333333333333333333333333333333333",
                },
            ];

            IReadOnlyList<string> references =
                ComposeCommand.ProjectImageReferences(containers);

            Assert.Equal(
                [
                    "example/web:latest",
                    "example/cache@sha256:2222222222222222222222222222222222222222222222222222222222222222",
                ],
                references);
        }

        [Fact]
        public void Compose_images_keep_docker_columns_and_missing_metadata()
        {
            StringWriter output = new();
            CliConsole console = new(
                output,
                new StringWriter(),
                interactive: false);
            IReadOnlyList<ContainerListResponse> containers =
            [
                new ContainerListResponse
                {
                    Names = ["/demo-web-1"],
                    Image = "example/web:latest",
                    ImageId = "sha256:1111111111111111111111111111111111111111111111111111111111111111",
                },
                new ContainerListResponse
                {
                    Names = ["/demo-worker-1"],
                    Image = "example/worker:1",
                    ImageId = "sha256:missing",
                },
            ];
            IList<ImagesListResponse> images =
            [
                new ImagesListResponse
                {
                    Id = "sha256:9999999999999999999999999999999999999999999999999999999999999999",
                    RepositoryTags = ["example/web:latest"],
                    Size = 12_345,
                },
            ];

            ComposeCommand.WriteComposeImages(console, containers, images);

            string text = output.ToString();
            Assert.Contains("CONTAINER", text, StringComparison.Ordinal);
            Assert.Contains("REPOSITORY", text, StringComparison.Ordinal);
            Assert.Contains("IMAGE ID", text, StringComparison.Ordinal);
            Assert.Contains("demo-web-1", text, StringComparison.Ordinal);
            Assert.Contains("example/web", text, StringComparison.Ordinal);
            Assert.Contains("latest", text, StringComparison.Ordinal);
            Assert.Contains("111111111111", text, StringComparison.Ordinal);
            Assert.Contains("12.3kB", text, StringComparison.Ordinal);
            Assert.Contains("demo-worker-1", text, StringComparison.Ordinal);
            Assert.Contains("missing", text, StringComparison.Ordinal);
        }
    }
}
