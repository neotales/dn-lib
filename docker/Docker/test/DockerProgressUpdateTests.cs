namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerProgressUpdateTests
    {
        [Fact]
        public void Image_mapping_preserves_resource_correlation_and_redacts_secret_like_values()
        {
            var update = DockerProgressUpdate.FromImage(
                "operation-a",
                "pull",
                "registry.example/app",
                new ImagePullResponse
                {
                    Id = "layer-1",
                    Status = "pulling password=super-secret",
                    Progress = "authorization: Bearer token-value",
                    Error = "registrytoken=top-secret",
                });

            Assert.Equal("operation-a", update.OperationId);
            Assert.Equal("pull", update.Operation);
            Assert.Equal("registry.example/app", update.Resource);
            Assert.Equal(DockerProgressState.Failed, update.State);
            Assert.True(update.IsTerminal);
            Assert.DoesNotContain("super-secret", update.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("token-value", update.Detail, StringComparison.Ordinal);
            Assert.DoesNotContain("top-secret", update.Error, StringComparison.Ordinal);
        }

        [Fact]
        public void Completion_is_a_distinct_terminal_state_for_concurrent_operations()
        {
            var first = DockerProgressUpdate.Completed("operation-a", "pull", "image-a");
            var second = DockerProgressUpdate.Completed("operation-b", "pull", "image-b");

            Assert.True(first.IsTerminal);
            Assert.Equal(DockerProgressState.Completed, first.State);
            Assert.NotEqual(first.OperationId, second.OperationId);
            Assert.NotEqual(first.Resource, second.Resource);
        }
    }
}
