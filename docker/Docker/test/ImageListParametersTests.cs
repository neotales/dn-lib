namespace Neotales.Docker.Tests
{

    public sealed class ImageListParametersTests
    {
        [Fact]
        public async Task Image_list_serializes_reference_filters()
        {
            using RecordingHandler handler = new();
            using DockerClient client = new(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            await client.Images.ListImagesAsync(
                new ImagesListParameters
                {
                    Filters = new Dictionary<string, IReadOnlyList<string>>
                    {
                        ["reference"] = ["example/web:latest", "example/worker:1"],
                    },
                },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "http://docker.example/v1.56/images/json?filters=%7B%22reference%22%3A%5B%22example%2Fweb%3Alatest%22%2C%22example%2Fworker%3A1%22%5D%7D",
                handler.RequestUri);
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public string? RequestUri
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                this.RequestUri = request.RequestUri?.AbsoluteUri;
                return Task.FromResult(
                    new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]"),
                    });
            }
        }
    }
}
