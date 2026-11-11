namespace Neotales.Docker.Tests
{

    public sealed class ContainerListParametersTests
    {
        [Fact]
        public async Task Container_list_serializes_project_and_service_filters()
        {
            using var handler = new RecordingHandler();
            using var client = new DockerClient(
                new DockerClientOptions
                {
                    Endpoint = new Uri("http://docker.example/"),
                    ApiVersion = new Version(1, 56),
                },
                handler);

            await client.Containers.ListContainersAsync(
                new ContainersListParameters
                {
                    All = true,
                    Filters = new Dictionary<string, IReadOnlyList<string>>
                    {
                        ["label"] = ["com.docker.compose.project=demo"],
                        ["service"] = ["api", "worker"],
                    },
                },
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "http://docker.example/v1.56/containers/json?all=true&filters=%7B%22label%22%3A%5B%22com.docker.compose.project%3Ddemo%22%5D%2C%22service%22%3A%5B%22api%22%2C%22worker%22%5D%7D",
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
