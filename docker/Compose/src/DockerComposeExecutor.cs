using System.Text.Json;

namespace Neotales.Docker.Compose
{

    /// <summary>Minimal Engine surface used by the local Compose executor; suitable for recording tests.</summary>
    public interface IComposeDockerEngine
    {

        /// <summary>
        /// Pulls an image and completes when the transfer has finished.
        /// </summary>
        /// <param name="image">
        /// The image reference, including any tag or digest.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task PullAsync(string image, CancellationToken cancellationToken);

        /// <summary>
        /// Reads an image's metadata, or returns null when the daemon does not have it.
        /// </summary>
        /// <param name="image">
        /// The image reference, including any tag or digest.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ImageInspectResponse?> TryInspectImageAsync(string image, CancellationToken cancellationToken);

        /// <summary>
        /// Pulls an image, reporting each transfer frame as it arrives.
        /// </summary>
        /// <param name="image">
        /// The image reference, including any tag or digest.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ImagePullResponse> PullWithProgressAsync(string image, CancellationToken cancellationToken);

        /// <summary>
        /// Pushes an image, reporting each transfer frame as it arrives.
        /// </summary>
        /// <param name="image">
        /// The image reference, including any tag or digest.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ImagePullResponse> PushAsync(string image, ImagePushParameters? parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Commits a container's current filesystem to a new image.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ImageCommitResponse> CommitContainerAsync(ImageCommitParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Lists the containers the daemon knows about.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<ContainerListResponse>> ListContainersAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Lists the containers the daemon knows about.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<ContainerListResponse>> ListContainersAsync(
            ContainersListParameters parameters,
            CancellationToken cancellationToken)
            => this.ListContainersAsync(cancellationToken);

        /// <summary>
        /// Reads a container's full state.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ContainerInspectResponse> InspectContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Attaches to a container's streams and returns the duplex attachment.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<DockerAttachment> AttachContainerAsync(string name, ContainerAttachParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Lists the processes running inside a container.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ContainerProcessesResponse> ListProcessesAsync(string name, ContainerProcessesParameters? parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Streams a container's log output.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(string name, ContainerLogsParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Streams a container's resource samples.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(string name, ContainerStatsParameters? parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Streams Engine events matching the request.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<DockerEventResponse> GetEventsAsync(DockerEventsParameters? parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Waits for a container to stop and reports its exit code.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ContainerWaitResponse> WaitContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Lists the networks the daemon knows about.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<NetworkResponse>> ListNetworksAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Lists the volumes the daemon knows about.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<VolumeListResponse> ListVolumesAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Creates a network.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Creates a volume.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task CreateVolumeAsync(VolumeCreateParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Creates a container from a request, without starting it.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task CreateContainerAsync(CreateContainerParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Attaches a container to a network under the given aliases.
        /// </summary>
        /// <param name="network">
        /// The network to attach the container to.
        /// </param>
        /// <param name="container">
        /// The container name, as the Engine knows it.
        /// </param>
        /// <param name="aliases">
        /// The registry aliases the service name resolves through, tried in order.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task ConnectNetworkAsync(
            string network,
            string container,
            IReadOnlyList<string> aliases,
            CancellationToken cancellationToken);

        /// <summary>
        /// Starts a container.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task StartContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Stops a container, giving it the engine's grace period.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task StopContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Restarts a container.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task RestartContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Sends a signal to a container, killing it by default.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="signal">
        /// The signal to send, or null for the engine's default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task KillContainerAsync(string name, string? signal, CancellationToken cancellationToken);

        /// <summary>
        /// Pauses every process in a container.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task PauseContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Resumes a paused container.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task UnpauseContainerAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Creates an exec instance in a container without starting it.
        /// </summary>
        /// <param name="container">
        /// The container name, as the Engine knows it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ExecCreateResponse> CreateExecAsync(string container, ExecCreateParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Reads an exec instance's state. An engine surface that cannot answer throws rather than
        /// guessing.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ExecInspectResponse> InspectExecAsync(string id, CancellationToken cancellationToken)
            => throw new NotSupportedException("Exec inspection is required for lifecycle hooks.");

        /// <summary>
        /// Starts an exec instance and streams its output.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ContainerLogFrame> StartExecAsync(string id, ExecStartParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Reads a path out of a container's filesystem as a tar stream.
        /// </summary>
        /// <param name="container">
        /// The container name, as the Engine knows it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ContainerArchiveResponse> GetArchiveAsync(string container, ContainerArchiveParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Writes a tar stream into a container's filesystem.
        /// </summary>
        /// <param name="container">
        /// The container name, as the Engine knows it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="archive">
        /// The tar stream sent to or received from the container's archive endpoint.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task ExtractArchiveAsync(
            string container,
            ContainerArchiveExtractParameters parameters,
            Stream archive,
            CancellationToken cancellationToken);

        /// <summary>
        /// Exports a container's filesystem as a tar stream, without committing it to an image.
        /// </summary>
        /// <param name="container">
        /// The container name, as the Engine knows it.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<Stream> ExportContainerAsync(string container, CancellationToken cancellationToken);

        /// <summary>
        /// Removes a container, with or without its volumes.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task RemoveContainerAsync(string name, ContainerRemoveParameters parameters, CancellationToken cancellationToken);

        /// <summary>
        /// Removes a network.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task RemoveNetworkAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Removes a volume.
        /// </summary>
        /// <param name="name">
        /// The name of the resource, service or operation.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task RemoveVolumeAsync(string name, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Caller-owned settings for how a Compose run waits on its containers.
    /// </summary>
    public sealed record ComposeExecutionOptions
    {
        /// <summary>Gets explicit authority for local secret/config sources. Null permits file sources within the Compose file directory, but no environment sources.</summary>
        public ComposeMaterializationPolicy? MaterializationPolicy
        {
            get; init;
        }

        /// <summary>Gets persistent storage for env/content material mounts. Null uses the user's local application data directory. Files remain until DownAsync removes the project.</summary>
        public string? MaterialDirectory
        {
            get; init;
        }

        /// <summary>Gets an explicit daemon-side socket path for use_api_socket. Null derives it from a local Unix Engine endpoint, otherwise the request is refused.</summary>
        public string? ApiSocketPath
        {
            get; init;
        }

        /// <summary>
        /// Gets how long a create waits for a dependency before giving up, so a broken dependency is a
        /// failure rather than a hang.
        /// </summary>
        public TimeSpan DependencyTimeout { get; init; } = TimeSpan.FromMinutes(2);

        /// <summary>
        /// Gets how often a dependency's state is re-read while waiting.
        /// </summary>
        public TimeSpan DependencyPollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

        /// <summary>
        /// Gets a value indicating whether a create waits for each container to exit and fails when one
        /// exits non-zero.
        /// </summary>
        public bool WaitForExit
        {
            get; init;
        }
    }

    /// <summary>
    /// One line of container log output, tagged with the service and container it came from.
    /// </summary>
    /// <param name="Service">
    /// The service the frame came from.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="Frame">
    /// The log frame the value carries.
    /// </param>
    public sealed record ComposeLogFrame(string Service, string Container, ContainerLogFrame Frame);

    /// <summary>
    /// One line of image transfer progress, tagged with the service that asked for the image.
    /// </summary>
    /// <param name="Service">
    /// The service that asked for the image.
    /// </param>
    /// <param name="Image">
    /// The image reference, including any tag or digest.
    /// </param>
    /// <param name="Progress">
    /// The transfer frame the progress reports.
    /// </param>
    public sealed record ComposeImageProgress(string Service, string Image, ImagePullResponse Progress)
    {
        /// <summary>Gets the stable correlation identifier for this service image operation.</summary>
        public string OperationId { get; init; } = string.Empty;

        /// <summary>
        /// Maps a pull or push frame to a progress update the caller can render.
        /// </summary>
        /// <param name="operation">
        /// The plan operation being evaluated.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public DockerProgressUpdate ToProgressUpdate(string operation)
            => DockerProgressUpdate.FromImage(this.OperationId, operation, this.Image, this.Progress) with
            {
                Scope = this.Service,
            };
    }

    /// <summary>
    /// One container resource sample, tagged with the service and container it came from.
    /// </summary>
    /// <param name="Service">
    /// The service the frame came from.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="Stats">
    /// The resource sample the value carries.
    /// </param>
    public sealed record ComposeStatsFrame(string Service, string Container, ContainerStatsResponse Stats);

    /// <summary>
    /// One Engine event, tagged with the Compose service it belongs to when the event names one.
    /// </summary>
    /// <param name="Service">
    /// The service the event belongs to, or null when the event names none.
    /// </param>
    /// <param name="Event">
    /// The Engine event.
    /// </param>
    public sealed record ComposeEvent(string? Service, DockerEventResponse Event);

    /// <summary>
    /// One Compose project's name, its services and how many containers it currently owns.
    /// </summary>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="Services">
    /// The services the project declares, by name.
    /// </param>
    /// <param name="ContainerCount">
    /// How many containers the project currently owns.
    /// </param>
    public sealed record ComposeProjectSummary(string Name, IReadOnlyList<string> Services, int ContainerCount);

    /// <summary>
    /// The exit code one Compose container reported when it stopped.
    /// </summary>
    /// <param name="Service">
    /// The service the container belongs to.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="ExitCode">
    /// The exit code the container reported.
    /// </param>
    public sealed record ComposeWaitResult(string Service, string Container, long ExitCode);

    /// <summary>
    /// The processes running inside one Compose container.
    /// </summary>
    /// <param name="Service">
    /// The service the container belongs to.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="Processes">
    /// The processes running inside the container.
    /// </param>
    public sealed record ComposeTopResult(string Service, string Container, ContainerProcessesResponse Processes);

    /// <summary>
    /// One published port on a running container, as the Engine reported it.
    /// </summary>
    /// <param name="Service">
    /// The service the container belongs to.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="PrivatePort">
    /// The container port the mapping targets.
    /// </param>
    /// <param name="HostIp">
    /// The host address the port is published on, or null for every address.
    /// </param>
    /// <param name="HostPort">
    /// The host port, or null when the document did not publish one.
    /// </param>
    public sealed record ComposePortBinding(string Service, string Container, string PrivatePort, string? HostIp, string HostPort);

    /// <summary>
    /// Caller-owned settings for one `exec` inside a Compose container.
    /// </summary>
    public sealed record ComposeExecOptions
    {

        /// <summary>
        /// Gets the directory the command starts in.
        /// </summary>
        public string? WorkingDirectory
        {
            get; init;
        }

        /// <summary>
        /// Gets the `user[:group]` the command runs as.
        /// </summary>
        public string? User
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether a pseudo-terminal is allocated, which is what an interactive
        /// command needs.
        /// </summary>
        public bool Tty
        {
            get; init;
        }
    }

    /// <summary>
    /// One line of output from an exec, tagged with the service and container it came from.
    /// </summary>
    /// <param name="Service">
    /// The service the container belongs to.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="Frame">
    /// The log frame the value carries.
    /// </param>
    public sealed record ComposeExecFrame(string Service, string Container, ContainerLogFrame Frame);

    /// <summary>
    /// A duplex stream over an exec instance, bound to the service and container it came from.
    /// Disposing it detaches the stream and releases the socket.
    /// </summary>
    public sealed class ComposeAttachedStream : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ComposeAttachedStream"/> class.
        /// </summary>
        /// <param name="service">The service the operation addresses, by its name in the
        ///     document.</param>
        /// <param name="container">The container the operation addresses, as the Engine named
        ///     it.</param>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership of
        ///     it.</param>
        public ComposeAttachedStream(string service, string container, DockerAttachment stream)
        {
            this.Service = service;
            this.Container = container;
            this.Stream = stream;
        }

        /// <summary>
        /// Gets the service the attached exec belongs to.
        /// </summary>
        public string Service
        {
            get;
        }

        /// <summary>
        /// Gets the container the attached exec belongs to.
        /// </summary>
        public string Container
        {
            get;
        }

        /// <summary>
        /// Gets the duplex stream. Disposing it detaches the exec.
        /// </summary>
        public DockerAttachment Stream
        {
            get;
        }

        /// <inheritdoc/>
        public void Dispose()
            => this.Stream.Dispose();

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
            => this.Stream.DisposeAsync();
    }

    /// <summary>
    /// Caller-owned settings for one `compose run`.
    /// </summary>
    public sealed record ComposeRunOptions
    {
        /// <summary>Gets overrides the service command for this one-off container.</summary>
        public IReadOnlyList<string>? Command
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether leaves the one-off container running and returns immediately.</summary>
        public bool Detach
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether publishes the service's declared ports. Docker Compose does not do this by default for run.</summary>
        public bool PublishServicePorts
        {
            get; init;
        }
    }

    /// <summary>
    /// The outcome of `compose run`: which container ran, and what it exited with when it was
    /// waited on.
    /// </summary>
    /// <param name="Service">
    /// The service the one-off container was created for.
    /// </param>
    /// <param name="Container">
    /// The container the value came from.
    /// </param>
    /// <param name="ExitCode">
    /// The exit code, or null when the container was detached and nothing was waited on.
    /// </param>
    public sealed record ComposeRunResult(string Service, string Container, long? ExitCode);

    /// <summary>
    /// Caller-owned settings for removing Compose containers.
    /// </summary>
    public sealed record ComposeRmOptions
    {

        /// <summary>
        /// Gets a value indicating whether a running container is killed before it is removed.
        /// </summary>
        public bool Force
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether volumes the container created are removed with it.
        /// </summary>
        public bool RemoveAnonymousVolumes
        {
            get; init;
        }
    }

    /// <summary>
    /// What scaling one service changed: the replica count it was left at, and the containers
    /// created and removed to get there.
    /// </summary>
    /// <param name="Service">
    /// The service that was scaled.
    /// </param>
    /// <param name="DesiredReplicas">
    /// The replica count the service was left at.
    /// </param>
    /// <param name="Created">
    /// The containers created to reach the requested replica count.
    /// </param>
    /// <param name="Removed">
    /// The containers removed to reach the requested replica count.
    /// </param>
    public sealed record ComposeScaleResult(string Service, int DesiredReplicas, IReadOnlyList<string> Created, IReadOnlyList<string> Removed);

    /// <summary>Explicitly selects Compose services for operations that otherwise target the whole project.</summary>
    /// <param name="Services">
    /// The service names the selection names. A name the project does not declare is an error
    /// rather than a no-op.
    /// </param>
    public sealed record ComposeServiceSelection(IReadOnlyCollection<string> Services);

    /// <summary>Executes the supported local Compose lifecycle against Docker Engine.</summary>
    public sealed class DockerComposeExecutor
    {
        private readonly IComposeDockerEngine engine;

        private readonly string? apiSocketPath;

        /// <summary>
        /// Gets how the executor waits on dependencies and on exit codes.
        /// </summary>
        public ComposeExecutionOptions ExecutionOptions { get; init; } = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeExecutor"/> class.
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public DockerComposeExecutor(DockerClient client)
            : this(new DockerComposeEngine(client))
        {
            this.apiSocketPath = client.Options.Endpoint.Scheme == "unix" ? client.Options.Endpoint.LocalPath : null;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeExecutor"/> class.
        /// </summary>
        /// <param name="engine">The engine the operation runs against, which may be a different one
        ///     from the client's.</param>
        public DockerComposeExecutor(IComposeDockerEngine engine)
            => this.engine = engine ?? throw new ArgumentNullException(nameof(engine));

        /// <summary>
        /// Lists the Compose projects this daemon knows about, by the labels their containers carry.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static async Task<IReadOnlyList<ComposeProjectSummary>> LsAsync(IComposeDockerEngine engine, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(engine);
            return (await engine.ListContainersAsync(AllComposeContainers(), cancellationToken).ConfigureAwait(false))
                .Where(container => container.Labels is not null && container.Labels.TryGetValue("com.docker.compose.project", out _))
                .GroupBy(container => container.Labels!["com.docker.compose.project"], StringComparer.Ordinal)
                .Select(group => new ComposeProjectSummary(group.Key, group.Select(container => Service(container.Labels!)).Distinct(StringComparer.Ordinal).OrderBy(service => service, StringComparer.Ordinal).ToArray(), group.Count()))
                .OrderBy(project => project.Name, StringComparer.Ordinal).ToArray();
        }

        private static ContainerHealthConfig? HealthConfig(ComposeHealthcheck? healthcheck)
        {
            if (healthcheck is null)
                return null;

            return new ContainerHealthConfig
            {
                Test = healthcheck.Test,
                Interval = healthcheck.IntervalNanoseconds,
                Timeout = healthcheck.TimeoutNanoseconds,
                StartPeriod = healthcheck.StartPeriodNanoseconds,
                StartInterval = healthcheck.StartIntervalNanoseconds,
                Retries = healthcheck.Retries,
            };
        }

        private static ComposeService FindService(ComposeProject project, string container)
            => project.Services.Values.First(service =>
            {
                var generatedName = ComposePlanner.ContainerName(
                    project.Name,
                    service.Name,
                    1,
                    service.ContainerName);
                var generatedPrefix = $"{project.Name}-{service.Name}-";
                return container == generatedName
                    || (!string.IsNullOrEmpty(service.ContainerName)
                        && container == service.ContainerName)
                    || container.StartsWith(generatedPrefix, StringComparison.Ordinal);
            });

#pragma warning disable SA1202, SA1204
        private static ContainersListParameters AllComposeContainers()
            => ComposeContainers("label", "com.docker.compose.project");

        private static ContainersListParameters ProjectContainers(string project)
            => ComposeContainers("label", $"com.docker.compose.project={project}");

        private static ContainersListParameters NamedContainers(string name)
            => ComposeContainers("name", name);

        private static ContainersListParameters ComposeContainers(string filter, string value)
        {
            return new ContainersListParameters
            {
                All = true,
                Filters = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [filter] = [value],
                },
            };
        }

        /// <summary>
        /// Creates everything the project declares, in dependency order, without starting it.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task ApplyAsync(
            ComposeProject project,
            ComposePlanOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var plan = ComposePlanner.Create(project, options);
            var created = new List<ComposePlanOperation>();
            try
            {
                foreach (var operation in plan.Operations.Where(operation => !operation.IsDestructive))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    switch (operation.Kind)
                    {
                        case ComposePlanOperationKind.PullImage:
                            await this.PullImageAsync(operation, cancellationToken).ConfigureAwait(false);
                            break;
                        case ComposePlanOperationKind.CreateNetwork:
                            if (await this.CreateNetworkAsync(operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.CreateVolume:
                            if (await this.CreateVolumeAsync(operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.CreateContainer:
                            if (await this.CreateContainerAsync(project, plan, operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.StartContainer:
                            await this.StartOwnedAsync(project, operation, cancellationToken).ConfigureAwait(false);
                            break;
                    }
                }

                if (this.ExecutionOptions.WaitForExit)
                    await this.WaitForExitAsync(project, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                foreach (var operation in created.AsEnumerable().Reverse())
                    await this.RemoveCreatedAsync(operation, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

#pragma warning restore SA1202, SA1204

        /// <summary>
        /// Replaces existing, explicitly selected project-owned service containers. This is
        /// intentionally separate from <see cref="ApplyAsync"/>: callers opt in to the destructive
        /// replacement after, for example, a watch-driven image rebuild. Networks and volumes are
        /// retained, and services with no existing owned container are rejected rather than implicitly
        /// created.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public async Task RecreateAsync(
            ComposeProject project,
            ComposeServiceSelection selection,
            ComposePlanOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(selection);
            var selected = ValidateSelection(project, selection);
            var existing = await this.SelectedContainersAsync(project, selection, cancellationToken).ConfigureAwait(false);
            var absent = selected.Except(existing.Select(container => Service(container.Labels)), StringComparer.Ordinal).FirstOrDefault();
            if (absent is not null)
                throw new DockerConfigurationException($"Refusing to recreate service '{absent}' because it has no owned container.");

            foreach (var container in existing)
                await this.engine.RemoveContainerAsync(container.Names[0].TrimStart('/'), new ContainerRemoveParameters { Force = true }, cancellationToken).ConfigureAwait(false);

            var plan = ComposePlanner.Create(project, options);
            var created = new List<ComposePlanOperation>();
            try
            {
                foreach (var operation in plan.Operations.Where(operation => !operation.IsDestructive && operation.Labels.TryGetValue("com.docker.compose.service", out var service) && selected.Contains(service)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    switch (operation.Kind)
                    {
                        case ComposePlanOperationKind.PullImage:
                            await this.PullImageAsync(operation, cancellationToken).ConfigureAwait(false);
                            break;
                        case ComposePlanOperationKind.CreateContainer:
                            if (await this.CreateContainerAsync(project, plan, operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.StartContainer:
                            await this.StartOwnedAsync(project, operation, cancellationToken).ConfigureAwait(false);
                            break;
                    }
                }
            }
            catch
            {
                foreach (var operation in created.AsEnumerable().Reverse())
                    await this.RemoveCreatedAsync(operation, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Creates every network, volume and container the project declares, in dependency order.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task CreateAsync(
            ComposeProject project,
            ComposePlanOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var plan = ComposePlanner.Create(project, options);
            var created = new List<ComposePlanOperation>();
            try
            {
                foreach (var operation in plan.Operations.Where(operation => !operation.IsDestructive && operation.Kind != ComposePlanOperationKind.StartContainer))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    switch (operation.Kind)
                    {
                        case ComposePlanOperationKind.PullImage:
                            await this.PullImageAsync(operation, cancellationToken).ConfigureAwait(false);
                            break;
                        case ComposePlanOperationKind.CreateNetwork:
                            if (await this.CreateNetworkAsync(operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.CreateVolume:
                            if (await this.CreateVolumeAsync(operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                        case ComposePlanOperationKind.CreateContainer:
                            if (await this.CreateContainerAsync(project, plan, operation, cancellationToken).ConfigureAwait(false))
                                created.Add(operation);
                            break;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                foreach (var operation in created.AsEnumerable().Reverse())
                    await this.RemoveCreatedAsync(operation, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Removes every container, network and volume the project owns.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task DownAsync(
            ComposeProject project,
            ComposePlanOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var plan = ComposePlanner.Create(
                project,
                (options ?? new ComposePlanOptions()) with
                {
                    IncludeDownOperations = true,
                });
            foreach (var operation in plan.Operations.Where(operation => operation.IsDestructive))
                await this.RemoveOwnedAsync(operation, cancellationToken).ConfigureAwait(false);
            foreach (var container in (await this.ProjectContainersAsync(project.Name, cancellationToken).ConfigureAwait(false)).Where(container => Owned(container.Labels, project.Name) && project.Services.ContainsKey(Service(container.Labels)) && container.Labels.TryGetValue("com.neotales.compose.config-digest", out var digest) && digest == plan.ConfigurationDigest))
                await this.engine.RemoveContainerAsync(container.Names[0].TrimStart('/'), new ContainerRemoveParameters { Force = true }, cancellationToken).ConfigureAwait(false);
            if ((await this.ProjectContainersAsync(project.Name, cancellationToken).ConfigureAwait(false)).Count == 0)
                ComposeLocalMaterials.Cleanup(project, this.ExecutionOptions);
        }

        /// <summary>
        /// Starts the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task StartAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, (name, token) => this.StartServiceAsync(project, name, token), selection, cancellationToken);

        /// <summary>
        /// Pulls every image the project's services name.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task PullAsync(ComposeProject project, CancellationToken cancellationToken = default)
        {
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                if (!ComposeProject.PlansImagePull(service))
                    continue;
                await this.PullImageAsync(service.Image!, service.PullPolicy, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Pulls every image the project names, reporting transfer progress.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeImageProgress> PullWithProgressAsync(
            ComposeProject project,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (service.Image is not { Length: > 0 } image)
                    continue;
                var operationId = Guid.NewGuid().ToString("N");
                await foreach (var progress in this.engine.PullWithProgressAsync(image, cancellationToken).ConfigureAwait(false))
                    yield return new ComposeImageProgress(service.Name, image, progress) { OperationId = operationId };
            }
        }

        /// <summary>
        /// Pulls every image the project names, reporting Engine progress updates.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<DockerProgressUpdate> PullProgressAsync(
            ComposeProject project,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (service.Image is not { Length: > 0 } image)
                    continue;
                var operationId = Guid.NewGuid().ToString("N");
                var failed = false;
                await foreach (var response in this.engine.PullWithProgressAsync(image, cancellationToken).ConfigureAwait(false))
                {
                    var update = DockerProgressUpdate.FromImage(operationId, "pull", image, response) with
                    {
                        Scope = service.Name,
                    };
                    failed |= update.State == DockerProgressState.Failed;
                    yield return update;
                }

                if (!failed)
                {
                    yield return DockerProgressUpdate.Completed(operationId, "pull", image) with
                    {
                        Scope = service.Name,
                    };
                }
            }
        }

        /// <summary>
        /// Pushes every image the project names, reporting transfer progress.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeImageProgress> PushAsync(
            ComposeProject project,
            ImagePushParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (service.Image is not { Length: > 0 } image)
                    continue;
                var operationId = Guid.NewGuid().ToString("N");
                await foreach (var progress in this.engine.PushAsync(image, parameters, cancellationToken).ConfigureAwait(false))
                    yield return new ComposeImageProgress(service.Name, image, progress) { OperationId = operationId };
            }
        }

        /// <summary>
        /// Pushes every image the project names, reporting Engine progress updates.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<DockerProgressUpdate> PushProgressAsync(
            ComposeProject project,
            ImagePushParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var service in project.DependencyOrder.Select(name => project.Services[name]))
            {
                if (service.Image is not { Length: > 0 } image)
                    continue;
                var operationId = Guid.NewGuid().ToString("N");
                var failed = false;
                await foreach (var response in this.engine.PushAsync(image, parameters, cancellationToken).ConfigureAwait(false))
                {
                    var update = DockerProgressUpdate.FromImage(operationId, "push", image, response) with
                    {
                        Scope = service.Name,
                    };
                    failed |= update.State == DockerProgressState.Failed;
                    yield return update;
                }

                if (!failed)
                {
                    yield return DockerProgressUpdate.Completed(operationId, "push", image) with
                    {
                        Scope = service.Name,
                    };
                }
            }
        }

        /// <summary>
        /// Commits a Compose container's current filesystem to a new image.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<ImageCommitResponse> CommitAsync(
            ComposeProject project,
            string service,
            ImageCommitParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            return await this.engine.CommitContainerAsync(
                new ImageCommitParameters
                {
                    Container = container,
                    Repository = parameters.Repository,
                    Tag = parameters.Tag,
                    Pause = parameters.Pause,
                    Configuration = parameters.Configuration,
                },
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Stops the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task StopAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, (name, token) => this.StopServiceAsync(project, name, token), selection, cancellationToken);

        /// <summary>
        /// Restarts the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task RestartAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, this.engine.RestartContainerAsync, selection, cancellationToken);

        /// <summary>
        /// Sends a signal to the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="signal">
        /// The signal to send, or null for the engine's default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task KillAsync(ComposeProject project, string? signal = null, CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, (name, token) => this.engine.KillContainerAsync(name, signal, token), cancellationToken);

        /// <summary>
        /// Pauses the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task PauseAsync(ComposeProject project, CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, this.engine.PauseContainerAsync, cancellationToken);

        /// <summary>
        /// Resumes the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public Task UnpauseAsync(ComposeProject project, CancellationToken cancellationToken = default)
            => this.ChangeServicesAsync(project, this.engine.UnpauseContainerAsync, cancellationToken);

        /// <summary>
        /// Scales each named service to a replica count, creating and removing containers to match.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="replicas">
        /// The replica count the service should be left at.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<ComposeScaleResult>> ScaleAsync(
            ComposeProject project,
            IReadOnlyDictionary<string, int> replicas,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(replicas);
            var requested = new Dictionary<string, int>(replicas, StringComparer.Ordinal);
            foreach (var (serviceName, count) in requested)
            {
                if (!project.Services.TryGetValue(serviceName, out var service))
                    throw new DockerConfigurationException($"Compose service '{serviceName}' does not exist.");
                if (count < 0)
                    throw new ArgumentOutOfRangeException(nameof(replicas), $"Scale for '{serviceName}' must be non-negative.");
                if (count > 1 && service.ContainerName is not null)
                    throw new DockerConfigurationException($"Compose service '{serviceName}' cannot scale above one replica because it declares container_name.");
            }

            var plan = ComposePlanner.Create(project);
            var existing = await this.engine.ListContainersAsync(cancellationToken).ConfigureAwait(false);
            var results = new List<ComposeScaleResult>();
            foreach (var serviceName in project.DependencyOrder.Where(requested.ContainsKey))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var service = project.Services[serviceName];
                var desired = requested[serviceName];
                var labels = ScaleLabels(project, service, plan.ConfigurationDigest);
                var owned = existing.Where(container => Owned(container.Labels, project.Name) && string.Equals(Service(container.Labels), serviceName, StringComparison.Ordinal) && !IsOneOff(container.Labels)).ToArray();
                foreach (var container in owned)
                    RequireScaleOwnership(container, labels);

                var created = new List<string>();
                var removed = new List<string>();
                for (var replica = 1; replica <= desired; replica++)
                {
                    var name = ComposePlanner.ContainerName(project.Name, serviceName, replica, service.ContainerName);
                    var current = existing.SingleOrDefault(container => container.Names.Any(value => string.Equals(value.TrimStart('/'), name, StringComparison.Ordinal)));
                    if (current is not null)
                    {
                        RequireScaleOwnership(current, labels);
                        continue;
                    }

                    await this.CreateServiceContainerAsync(project, service, name, labels, true, null, cancellationToken).ConfigureAwait(false);
                    await this.WaitForDependenciesAsync(project, serviceName, cancellationToken).ConfigureAwait(false);
                    await this.engine.StartContainerAsync(name, cancellationToken).ConfigureAwait(false);
                    created.Add(name);
                }

                foreach (var container in owned.Where(container => ReplicaNumber(container.Names[0].TrimStart('/'), project.Name, serviceName, service.ContainerName) > desired).OrderByDescending(container => ReplicaNumber(container.Names[0].TrimStart('/'), project.Name, serviceName, service.ContainerName)))
                {
                    var name = container.Names[0].TrimStart('/');
                    await this.engine.RemoveContainerAsync(name, new ContainerRemoveParameters { Force = true }, cancellationToken).ConfigureAwait(false);
                    removed.Add(name);
                }

                results.Add(new ComposeScaleResult(serviceName, desired, created, removed));
            }

            return results;
        }

        /// <summary>
        /// Removes the project's stopped containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task RmAsync(
            ComposeProject project,
            ComposeRmOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            options ??= new ComposeRmOptions();
            var containers = await this.PsAsync(project, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!options.Force && containers.Any(container => string.Equals(container.State, "running", StringComparison.OrdinalIgnoreCase)))
                throw new DockerConfigurationException("Refusing to remove running Compose containers without ComposeRmOptions.Force.");
            foreach (var container in containers)
                await this.engine.RemoveContainerAsync(container.Names[0].TrimStart('/'), new ContainerRemoveParameters { Force = options.Force, RemoveVolumes = options.RemoveAnonymousVolumes }, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Waits for the selected containers to stop and reports their exit codes.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<ComposeWaitResult>> WaitAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new List<ComposeWaitResult>();
            foreach (var container in await this.SelectedContainersAsync(project, selection, cancellationToken).ConfigureAwait(false))
            {
                var name = container.Names[0].TrimStart('/');
                var wait = await this.engine.WaitContainerAsync(name, cancellationToken).ConfigureAwait(false);
                result.Add(new ComposeWaitResult(Service(container.Labels), name, wait.StatusCode));
            }

            return result;
        }

        /// <summary>
        /// Lists the processes running in each selected container.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<ComposeTopResult>> TopAsync(
            ComposeProject project,
            ContainerProcessesParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var result = new List<ComposeTopResult>();
            foreach (var container in await this.PsAsync(project, cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                var name = container.Names[0].TrimStart('/');
                result.Add(new ComposeTopResult(Service(container.Labels), name, await this.engine.ListProcessesAsync(name, parameters, cancellationToken).ConfigureAwait(false)));
            }

            return result;
        }

        /// <summary>
        /// Reports the published ports of one service's containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="privatePort">
        /// The container port to report the published port for.
        /// </param>
        /// <param name="protocol">
        /// The transport protocol, `tcp` unless the caller says otherwise.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<ComposePortBinding>> PortAsync(
            ComposeProject project,
            string service,
            int privatePort,
            string protocol = "tcp",
            CancellationToken cancellationToken = default)
        {
            if (privatePort is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(privatePort));
            ArgumentException.ThrowIfNullOrWhiteSpace(protocol);
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            var inspected = await this.engine.InspectContainerAsync(container, cancellationToken).ConfigureAwait(false);
            var key = $"{privatePort}/{protocol}";
            return inspected.NetworkSettings.Ports.TryGetValue(key, out var bindings) && bindings is not null
                ? bindings.Where(binding => !string.IsNullOrWhiteSpace(binding.HostPort)).Select(binding => new ComposePortBinding(service, container, key, binding.HostIp, binding.HostPort!)).ToArray()
                : [];
        }

        /// <summary>
        /// Lists the images the selected containers are running.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<string>> ImagesAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => (await this.SelectedContainersAsync(project, selection, cancellationToken).ConfigureAwait(false)).Select(container => container.Image).Where(image => !string.IsNullOrWhiteSpace(image)).Distinct(StringComparer.Ordinal).OrderBy(image => image, StringComparer.Ordinal).ToArray();

        /// <summary>
        /// Lists the volumes the project owns, or the ones the selected services mount.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<VolumeResponse>> VolumesAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
        {
            HashSet<string>? names = null;
            if (selection is not null)
            {
                var selected = ValidateSelection(project, selection);
                names = project.Services.Values.Where(service => selected.Contains(service.Name))
                    .SelectMany(service => service.Mounts)
                    .Where(mount => mount.Type == ComposeMountType.Volume && mount.Source is not null)
                    .Select(mount => project.Volumes.TryGetValue(mount.Source!, out var volume) ? volume.Name == volume.Key ? $"{project.Name}_{volume.Key}" : volume.Name : mount.Source!)
                    .ToHashSet(StringComparer.Ordinal);
            }

            return (await this.engine.ListVolumesAsync(cancellationToken).ConfigureAwait(false)).Volumes.Where(volume => Owned(volume.Labels, project.Name) && (names is null || names.Contains(volume.Name))).OrderBy(volume => volume.Name, StringComparer.Ordinal).ToArray();
        }

        /// <summary>
        /// Lists the containers the project owns.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public Task<IReadOnlyList<ContainerListResponse>> PsAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            CancellationToken cancellationToken = default)
            => this.SelectedContainersAsync(project, selection, cancellationToken);

        /// <summary>
        /// Streams the merged logs of the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeLogFrame> GetLogsAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            ContainerLogsParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            parameters ??= new ContainerLogsParameters { StandardOutput = true, StandardError = true };
            var containers = await this.SelectedContainersAsync(project, selection, cancellationToken).ConfigureAwait(false);
            var streams = containers
                .Select(container => (Func<CancellationToken, IAsyncEnumerable<ComposeLogFrame>>)(
                    token => this.GetContainerLogsAsync(container, parameters, token)))
                .ToArray();
            await foreach (var frame in ComposeStreams.MergeAsync(
                streams,
                parameters.Follow is not true,
                cancellationToken).ConfigureAwait(false))
            {
                yield return frame;
            }
        }

        /// <summary>
        /// Streams resource samples for the selected containers.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="selection">
        /// Which services the operation addresses. Omitting it addresses every service in the project.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeStatsFrame> GetStatsAsync(
            ComposeProject project,
            ComposeServiceSelection? selection = null,
            ContainerStatsParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var containers = await this.SelectedContainersAsync(project, selection, cancellationToken).ConfigureAwait(false);
            var streams = containers
                .Select(container => (Func<CancellationToken, IAsyncEnumerable<ComposeStatsFrame>>)(
                    token => this.GetContainerStatsAsync(container, parameters, token)))
                .ToArray();
            await foreach (var frame in ComposeStreams.MergeAsync(
                streams,
                parameters?.Stream is not true,
                cancellationToken).ConfigureAwait(false))
            {
                yield return frame;
            }
        }

        /// <summary>
        /// Streams Engine events, narrowed to the ones this project caused.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeEvent> GetEventsAsync(
            ComposeProject project,
            DockerEventsParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var filters = parameters?.Filters?.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) ?? new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            var labels = filters.TryGetValue("label", out var current) ? current.ToList() : [];
            labels.Add($"com.docker.compose.project={project.Name}");
            filters["label"] = labels.Distinct(StringComparer.Ordinal).ToArray();
            var request = new DockerEventsParameters { Since = parameters?.Since, Until = parameters?.Until, Filters = filters };
            await foreach (var value in this.engine.GetEventsAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (value.Actor.Attributes.TryGetValue("com.docker.compose.project", out var name) && string.Equals(name, project.Name, StringComparison.Ordinal))
                    yield return new ComposeEvent(value.Actor.Attributes.TryGetValue("com.docker.compose.service", out var service) ? service : null, value);
            }
        }

        /// <summary>
        /// Runs a command in a running Compose container and streams its output.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="command">
        /// The command the hook runs, as the document spelled it.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeExecFrame> ExecAsync(
            ComposeProject project,
            string service,
            IReadOnlyList<string> command,
            ComposeExecOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            ArgumentNullException.ThrowIfNull(command);
            if (command.Count == 0)
                throw new ArgumentException("An exec command is required.", nameof(command));
            options ??= new ComposeExecOptions();
            var container = (await this.PsAsync(project, cancellationToken: cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => string.Equals(Service(item.Labels), service, StringComparison.Ordinal));
            if (container is null)
                throw new DockerConfigurationException($"Compose service '{service}' has no owned container.");
            var name = container.Names[0].TrimStart('/');
            var exec = await this.engine.CreateExecAsync(name, new ExecCreateParameters { Command = command, AttachStandardOutput = true, AttachStandardError = true, Tty = options.Tty, WorkingDirectory = options.WorkingDirectory, User = options.User }, cancellationToken).ConfigureAwait(false);
            await foreach (var frame in this.engine.StartExecAsync(exec.Id, new ExecStartParameters { Tty = options.Tty }, cancellationToken).ConfigureAwait(false))
                yield return new ComposeExecFrame(service, name, frame);
        }

        /// <summary>
        /// Attaches to a running Compose container's streams.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<ComposeAttachedStream> AttachAsync(
            ComposeProject project,
            string service,
            ContainerAttachParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            parameters ??= new ContainerAttachParameters { Stream = true, StandardInput = true, StandardOutput = true, StandardError = true };
            return new ComposeAttachedStream(service, container, await this.engine.AttachContainerAsync(container, parameters, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>
        /// Reads a path out of a running Compose container as a tar stream.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<ContainerArchiveResponse> CopyFromAsync(
            ComposeProject project,
            string service,
            string path,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            return await this.engine.GetArchiveAsync(container, new ContainerArchiveParameters { Path = path }, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Writes a tar stream into a running Compose container.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <param name="archive">
        /// The tar stream sent to or received from the container's archive endpoint.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task CopyToAsync(
            ComposeProject project,
            string service,
            string path,
            Stream archive,
            ContainerArchiveExtractParameters? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            ArgumentNullException.ThrowIfNull(archive);
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            await this.engine.ExtractArchiveAsync(
                container,
                new ContainerArchiveExtractParameters
                {
                    Path = path,
                    AllowOverwriteDirectoryWithFile = options?.AllowOverwriteDirectoryWithFile,
                    CopyUserAndGroup = options?.CopyUserAndGroup,
                },
                archive,
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Exports a Compose container's filesystem as a tar stream, without committing it to an image.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<Stream> ExportAsync(ComposeProject project, string service, CancellationToken cancellationToken = default)
        {
            var container = await this.ServiceContainerAsync(project, service, cancellationToken).ConfigureAwait(false);
            return await this.engine.ExportContainerAsync(container, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Runs a one-off container for a service, as `compose run` does.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="serviceName">
        /// The Swarm service name, which carries the stack namespace prefix.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<ComposeRunResult> RunAsync(
            ComposeProject project,
            string serviceName,
            ComposeRunOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
            if (!project.Services.TryGetValue(serviceName, out var service))
                throw new DockerConfigurationException($"Compose service '{serviceName}' does not exist.");
            options ??= new ComposeRunOptions();
            var plan = ComposePlanner.Create(project);
            foreach (var operation in plan.Operations.Where(operation => operation.Kind is ComposePlanOperationKind.CreateNetwork or ComposePlanOperationKind.CreateVolume))
            {
                if (operation.Kind == ComposePlanOperationKind.CreateNetwork)
                    await this.CreateNetworkAsync(operation, cancellationToken).ConfigureAwait(false);
                else
                    await this.CreateVolumeAsync(operation, cancellationToken).ConfigureAwait(false);
            }

            if (service.Image is { Length: > 0 }
                && ComposeProject.PlansImagePull(service))
            {
                await this.PullImageAsync(service.Image, service.PullPolicy, cancellationToken).ConfigureAwait(false);
            }

            var regular = plan.Operations.Single(operation => operation.Kind == ComposePlanOperationKind.CreateContainer && operation.Labels["com.docker.compose.service"] == serviceName);
            var labels = new Dictionary<string, string>(regular.Labels, StringComparer.Ordinal) { ["com.docker.compose.oneoff"] = "True" };
            var name = $"{project.Name}-{serviceName}-run-{Guid.NewGuid():N}";
            await this.CreateServiceContainerAsync(project, service, name, labels, options.PublishServicePorts, options.Command, cancellationToken).ConfigureAwait(false);
            await this.engine.StartContainerAsync(name, cancellationToken).ConfigureAwait(false);
            if (options.Detach)
                return new ComposeRunResult(serviceName, name, null);
            var wait = await this.engine.WaitContainerAsync(name, cancellationToken).ConfigureAwait(false);
            return new ComposeRunResult(serviceName, name, wait.StatusCode);
        }

        private static ContainerNetworkingConfiguration? MacNetworking(ComposeProject project, ComposeService service)
        {
            if (service.MacAddress is null && service.Networks.All(network => network.MacAddress is null))
                return null;
            if (service.NetworkMode is { Length: > 0 } mode && mode != "bridge")
                throw new DockerConfigurationException("MAC addresses require a network endpoint, not host, none, or shared-container networking.");
            var endpoints = new Dictionary<string, NetworkEndpointConfiguration>(StringComparer.Ordinal);
            var preferred = service.Networks.OrderByDescending(network => network.Priority).FirstOrDefault();
            foreach (var network in service.Networks)
            {
                var resource = project.Networks[network.Name];
                var name = resource.Name == resource.Key ? $"{project.Name}_{resource.Key}" : resource.Name;
                endpoints[name] = new NetworkEndpointConfiguration
                {
                    MacAddress = network.MacAddress ?? (network == preferred ? service.MacAddress : null),
                    Aliases = network.Aliases.Count == 0 ? null : network.Aliases,
                };
            }

            if (endpoints.Count == 0)
            {
                var name = project.Networks.TryGetValue("default", out var resource)
                    ? resource.Name == resource.Key ? $"{project.Name}_{resource.Key}" : resource.Name : "bridge";
                endpoints[name] = new NetworkEndpointConfiguration { MacAddress = service.MacAddress };
            }

            return new ContainerNetworkingConfiguration { Endpoints = endpoints };
        }

        private static ContainerHostConfig? HostConfig(
            ComposeProject project,
            ComposeService service,
            IReadOnlyList<string> mounts,
            IReadOnlyDictionary<string, IReadOnlyList<ContainerPortBinding>> bindings,
            ContainerNetworkingConfiguration? networking)
        {
            var devices = service.Devices.Select(MapDevice).ToArray();
            var networkMode = EngineNamespaceMode(project, service.NetworkMode) ?? networking?.Endpoints.Keys.FirstOrDefault();
            var ipcMode = EngineNamespaceMode(project, service.Ipc);
            var pidMode = EngineNamespaceMode(project, service.Pid);
            if (mounts.Count == 0
                && bindings.Count == 0
                && !service.Privileged
                && service.Dns.Count == 0
                && service.Restart is null
                && devices.Length == 0
                && service.ExtraHosts.Count == 0
                && service.CapAdd.Count == 0
                && service.CapDrop.Count == 0
                && !service.ReadOnly
                && !service.Init
                && service.ShmSize is null
                && service.StopGracePeriodNanoseconds is null
                && service.Tmpfs.Count == 0
                && service.Ulimits.Count == 0
                && service.GroupAdd.Count == 0
                && service.Sysctls.Count == 0
                && service.SecurityOpt.Count == 0
                && service.DnsSearch.Count == 0
                && service.Logging is null
                && networkMode is null
                && ipcMode is null
                && pidMode is null
                && service.UsernsMode is null
                && service.Cpus is null
                && service.MemoryLimit is null
                && service.MemoryReservation is null
                && service.PidsLimit is null
                && service.CpuShares is null
                && service.CpuPeriod is null
                && service.CpuQuota is null
                && service.CpuSet is null
                && service.DnsOpt.Count == 0
                && service.Uts is null
                && service.VolumesFrom.Count == 0
                && service.Gpus.Count == 0
                && service.Isolation is null
                && service.Runtime is null
                && !service.OomKillDisable
                && service.OomScoreAdj is null
                && service.Resources is null)
            {
                return null;
            }

            return new ContainerHostConfig
            {
                Binds = mounts.Count == 0 ? null : mounts,
                PortBindings = bindings.Count == 0 ? null : bindings,
                Privileged = service.Privileged ? true : null,
                Dns = service.Dns.Count == 0 ? null : service.Dns,
                RestartPolicy = service.Restart is null
                    ? null
                    : new ContainerRestartPolicy
                    {
                        Name = service.Restart.Name,
                        MaximumRetryCount = service.Restart.MaximumRetryCount,
                    },
                Devices = devices.Length == 0 ? null : devices,
                ExtraHosts = service.ExtraHosts.Count == 0 ? null : service.ExtraHosts,
                CapAdd = service.CapAdd.Count == 0 ? null : service.CapAdd,
                CapDrop = service.CapDrop.Count == 0 ? null : service.CapDrop,
                ReadonlyRootfs = service.ReadOnly ? true : null,
                Init = service.Init ? true : null,
                ShmSize = service.ShmSize,
                StopTimeout = service.StopGracePeriodNanoseconds is { } grace
                    ? (int)Math.Clamp(grace / 1_000_000_000L, 0, int.MaxValue)
                    : null,
                Tmpfs = service.Tmpfs.Count == 0 ? null : service.Tmpfs,
                Ulimits = service.Ulimits.Count == 0
                    ? null
                    : service.Ulimits
                        .Select(limit => new ContainerUlimit
                        {
                            Name = limit.Name,
                            Soft = limit.Soft,
                            Hard = limit.Hard,
                        })
                        .ToArray(),
                GroupAdd = service.GroupAdd.Count == 0 ? null : service.GroupAdd,
                Sysctls = service.Sysctls.Count == 0 ? null : service.Sysctls,
                SecurityOpt = service.SecurityOpt.Count == 0 ? null : service.SecurityOpt,
                DnsSearch = service.DnsSearch.Count == 0 ? null : service.DnsSearch,
                LogConfig = service.Logging is null
                    ? null
                    : new ContainerLogConfig
                    {
                        Type = service.Logging.Driver,
                        Config = service.Logging.Options.Count == 0
                            ? null
                            : service.Logging.Options,
                    },
                NetworkMode = networkMode,
                IpcMode = ipcMode,
                PidMode = pidMode,
                UsernsMode = service.UsernsMode,
                NanoCpus = service.Cpus is { } cpus
                    ? (long)decimal.Round(cpus * 1_000_000_000m, 0)
                    : null,
                Memory = service.MemoryLimit,
                MemoryReservation = service.MemoryReservation,
                PidsLimit = service.PidsLimit,
                CpuShares = service.CpuShares,
                CpuPeriod = service.CpuPeriod,
                CpuQuota = service.CpuQuota,
                CpusetCpus = service.CpuSet,
                DnsOptions = service.DnsOpt.Count == 0 ? null : service.DnsOpt,
                UTSMode = service.Uts,
                VolumesFrom = service.VolumesFrom.Count == 0
                    ? null
                    : service.VolumesFrom
                        .Select(entry => EngineVolumesFrom(project, entry))
                        .ToArray(),
                DeviceRequests = service.Gpus.Count == 0
                    ? null
                    : service.Gpus.Select(EngineDeviceRequest).ToArray(),
                Isolation = service.Isolation,
                Runtime = service.Runtime,
                OomKillDisable = service.OomKillDisable ? true : null,
                OomScoreAdj = service.OomScoreAdj,
                CgroupParent = service.Resources?.Cgroup,
                StorageOpt = service.Resources is null || service.Resources.StorageOptions.Count == 0 ? null : service.Resources.StorageOptions,
                DeviceCgroupRules = service.Resources is null || service.Resources.DeviceCgroupRules.Count == 0 ? null : service.Resources.DeviceCgroupRules,
                BlkioWeight = service.Resources?.BlockIO?.Weight,
                BlkioWeightDevice = service.Resources?.BlockIO?.WeightDevices.Count == 0 ? null : service.Resources?.BlockIO?.WeightDevices.Select(device => new ContainerWeightDevice { Path = device.Path, Weight = device.Weight }).ToArray(),
                BlkioDeviceReadBps = service.Resources?.BlockIO?.DeviceReadBps.Count == 0 ? null : service.Resources?.BlockIO?.DeviceReadBps.Select(device => new ContainerThrottleDevice { Path = device.Path, Rate = device.Rate }).ToArray(),
                BlkioDeviceWriteBps = service.Resources?.BlockIO?.DeviceWriteBps.Count == 0 ? null : service.Resources?.BlockIO?.DeviceWriteBps.Select(device => new ContainerThrottleDevice { Path = device.Path, Rate = device.Rate }).ToArray(),
                BlkioDeviceReadIOps = service.Resources?.BlockIO?.DeviceReadIOps.Count == 0 ? null : service.Resources?.BlockIO?.DeviceReadIOps.Select(device => new ContainerThrottleDevice { Path = device.Path, Rate = device.Rate }).ToArray(),
                BlkioDeviceWriteIOps = service.Resources?.BlockIO?.DeviceWriteIOps.Count == 0 ? null : service.Resources?.BlockIO?.DeviceWriteIOps.Select(device => new ContainerThrottleDevice { Path = device.Path, Rate = device.Rate }).ToArray(),
                CpuCount = service.Resources?.CpuCount,
                CpuPercent = service.Resources?.CpuPercent,
                CpuRtPeriod = service.Resources?.CpuRealTimePeriod,
                CpuRtRuntime = service.Resources?.CpuRealTimeRuntime,
                MemorySwap = service.Resources?.MemorySwapLimit,
                MemorySwappiness = service.Resources?.MemorySwappiness,
                CredentialSpec = service.Resources?.CredentialSpec is null ? null : new ContainerCredentialSpec
                {
                    Config = service.Resources.CredentialSpec.Config,
                    File = service.Resources.CredentialSpec.File,
                    Registry = service.Resources.CredentialSpec.Registry,
                },
            };
        }

        private static ContainerDeviceRequest EngineDeviceRequest(ComposeGpuRequest gpu)
        {
            return new ContainerDeviceRequest
            {
                Driver = gpu.Driver,
                Count = gpu.Count,
                DeviceIds = gpu.DeviceIds.Count == 0 ? null : gpu.DeviceIds,
                Capabilities = [gpu.Capabilities],
                Options = gpu.Options.Count == 0 ? null : gpu.Options,
            };
        }

        private static string EngineVolumesFrom(ComposeProject project, string entry)
        {
            ComposeProject.SplitVolumesFrom(entry, out var source, out var access);
            var mapped = source.StartsWith("container:", StringComparison.Ordinal)
                ? source["container:".Length..]
                : ComposePlanner.ContainerName(project.Name, source, 1, project.Services[source].ContainerName);
            return access is null ? mapped : mapped + ":" + access;
        }

        private static string? EngineNamespaceMode(ComposeProject project, string? mode)
        {
            if (mode is not { Length: > 0 })
                return null;

            var target = ComposeProject.NamespaceServiceName(mode);
            if (target is null)
                return mode;

            var service = project.Services[target];
            return "container:" + ComposePlanner.ContainerName(project.Name, target, 1, service.ContainerName);
        }

        private static ContainerDeviceMapping MapDevice(string device)
        {
            var pieces = device.Split(':');
            return new ContainerDeviceMapping
            {
                PathOnHost = pieces[0],
                PathInContainer = pieces.Length > 1 ? pieces[1] : pieces[0],
                CgroupPermissions = pieces.Length > 2 ? pieces[2] : "rwm",
            };
        }

        private static bool Satisfies(ContainerStateResponse? state, string condition)
            => condition switch
            {
                "service_started" => state?.Running == true,
                "service_healthy" => state?.Health?.Status == "healthy",
                "service_completed_successfully" => state is { Running: false, ExitCode: 0 },
                _ => false,
            };

        private static bool Failed(ContainerStateResponse? state, string condition)
            => condition == "service_healthy" ? state?.Health?.Status == "unhealthy" : condition == "service_completed_successfully" && state is { Running: false, ExitCode: not 0 };

        private static HashSet<string> ValidateSelection(ComposeProject project, ComposeServiceSelection selection)
        {
            ArgumentNullException.ThrowIfNull(selection.Services);
            var selected = new HashSet<string>(selection.Services, StringComparer.Ordinal);
            var unknown = selected.FirstOrDefault(service => !project.Services.ContainsKey(service));
            if (unknown is not null)
                throw new DockerConfigurationException($"Compose service '{unknown}' does not exist.");
            return selected;
        }

        private static bool Owned(IReadOnlyDictionary<string, string>? labels, string project)
            => labels is not null && labels.TryGetValue("com.docker.compose.project", out var value) && value == project;

        private static IReadOnlyDictionary<string, string> ScaleLabels(ComposeProject project, ComposeService service, string digest)
        {
            var labels = new SortedDictionary<string, string>(
                service.Labels.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                StringComparer.Ordinal)
            {
                ["com.docker.compose.project"] = project.Name,
                ["com.docker.compose.service"] = service.Name,
                ["com.docker.compose.version"] = "neotales",
                ["com.neotales.compose.config-digest"] = digest,
            };
            foreach (var pair in service.Annotations)
                labels.TryAdd(pair.Key, pair.Value);
            return labels;
        }

        private static IReadOnlyDictionary<string, string> MergeContainerLabels(IReadOnlyDictionary<string, string> labels, IReadOnlyDictionary<string, string> annotations)
        {
            var merged = new SortedDictionary<string, string>(
                labels.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                StringComparer.Ordinal);
            foreach (var pair in annotations)
                merged.TryAdd(pair.Key, pair.Value);
            return merged;
        }

        private static bool IsOneOff(IReadOnlyDictionary<string, string>? labels)
            => labels is not null && labels.TryGetValue("com.docker.compose.oneoff", out var value) && string.Equals(value, "True", StringComparison.OrdinalIgnoreCase);

        private static int ReplicaNumber(string name, string project, string service, string? explicitName)
        {
            if (explicitName is not null)
                return string.Equals(name, explicitName, StringComparison.Ordinal) ? 1 : int.MaxValue;
            var prefix = $"{project}-{service}-";
            return name.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(name[prefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var replica) ? replica : int.MaxValue;
        }

        private static void RequireScaleOwnership(ContainerListResponse container, IReadOnlyDictionary<string, string> expected)
        {
            if (container.Labels is null || !Owned(container.Labels, expected["com.docker.compose.project"]) || !container.Labels.TryGetValue("com.neotales.compose.config-digest", out var digest) || digest != expected["com.neotales.compose.config-digest"])
                throw new DockerConfigurationException($"Refusing to scale through unowned or stale Compose container '{Name(container)}'.");
        }

        /// <summary>The container's own name, which is the only name the Engine addresses it by.</summary>
        /// <param name="container">The container to name.</param>
        /// <returns>The name without the Engine's leading slash.</returns>
        private static string Name(ContainerListResponse container)
            => container.Names[0].TrimStart('/');

        private static string Service(IReadOnlyDictionary<string, string> labels)
            => labels.TryGetValue("com.docker.compose.service", out var value) ? value : string.Empty;

        private static void RequireOwned(IReadOnlyDictionary<string, string>? labels, ComposePlanOperation operation)
        {
            if (!Owned(labels, operation.Labels["com.docker.compose.project"])
                || !labels!.TryGetValue("com.neotales.compose.config-digest", out var digest)
                || digest != operation.Labels["com.neotales.compose.config-digest"])
            {
                throw new DockerConfigurationException(
                    $"Refusing to adopt or remove unowned Docker resource '{operation.ResourceName}'.");
            }
        }

        private async IAsyncEnumerable<ComposeLogFrame> GetContainerLogsAsync(
            ContainerListResponse container,
            ContainerLogsParameters parameters,
            [System.Runtime.CompilerServices.EnumeratorCancellation]
            CancellationToken cancellationToken)
        {
            var name = container.Names[0].TrimStart('/');
            await foreach (var frame in this.engine.GetLogsAsync(
                name,
                parameters,
                cancellationToken).ConfigureAwait(false))
            {
                yield return new ComposeLogFrame(Service(container.Labels), name, frame);
            }
        }

        private async IAsyncEnumerable<ComposeStatsFrame> GetContainerStatsAsync(
            ContainerListResponse container,
            ContainerStatsParameters? parameters,
            [System.Runtime.CompilerServices.EnumeratorCancellation]
            CancellationToken cancellationToken)
        {
            var name = container.Names[0].TrimStart('/');
            await foreach (var stats in this.engine.GetStatsAsync(
                name,
                parameters,
                cancellationToken).ConfigureAwait(false))
            {
                yield return new ComposeStatsFrame(Service(container.Labels), name, stats);
            }
        }

        private async Task<bool> CreateNetworkAsync(ComposePlanOperation operation, CancellationToken token)
        {
            var existing = (await this.engine.ListNetworksAsync(token).ConfigureAwait(false)).SingleOrDefault(network => network.Name == operation.ResourceName);
            if (existing is null)
            {
                await this.engine.CreateNetworkAsync(
                    new NetworkCreateParameters
                    {
                        Name = operation.ResourceName,
                        Driver = operation.Intent.GetValueOrDefault("driver"),
                        Options = operation.Intent.ContainsKey("driverOptions")
                            ? JsonSerializer.Deserialize<Dictionary<string, string>>(operation.Intent["driverOptions"])
                            : null,
                        Internal = operation.Intent.TryGetValue("internal", out var internalMode) ? bool.Parse(internalMode) : null,
                        Attachable = operation.Intent.TryGetValue("attachable", out var attachable) ? bool.Parse(attachable) : null,
                        EnableIPv4 = operation.Intent.TryGetValue("enableIPv4", out var enableIPv4) ? bool.Parse(enableIPv4) : null,
                        EnableIPv6 = operation.Intent.TryGetValue("enableIPv6", out var enableIPv6) ? bool.Parse(enableIPv6) : null,
                        Ipam = operation.Intent.ContainsKey("ipam")
                            ? JsonSerializer.Deserialize<NetworkIpam>(operation.Intent["ipam"])
                            : null,
                        Labels = operation.Labels,
                    },
                    token).ConfigureAwait(false);
                return true;
            }

            RequireOwned(existing.Labels, operation);
            return false;
        }

        private async Task<string> ServiceContainerAsync(ComposeProject project, string service, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            var container = (await this.PsAsync(project, cancellationToken: token).ConfigureAwait(false)).FirstOrDefault(item => string.Equals(Service(item.Labels), service, StringComparison.Ordinal));
            if (container is null)
                throw new DockerConfigurationException($"Compose service '{service}' has no owned container.");
            return container.Names[0].TrimStart('/');
        }

        private async Task<bool> CreateVolumeAsync(ComposePlanOperation operation, CancellationToken token)
        {
            var existing = (await this.engine.ListVolumesAsync(token).ConfigureAwait(false)).Volumes.SingleOrDefault(volume => volume.Name == operation.ResourceName);
            if (existing is null)
            {
                await this.engine.CreateVolumeAsync(
                    new VolumeCreateParameters
                    {
                        Name = operation.ResourceName,
                        Driver = operation.Intent.GetValueOrDefault("driver"),
                        DriverOptions = operation.Intent.ContainsKey("driverOptions")
                            ? JsonSerializer.Deserialize<Dictionary<string, string>>(operation.Intent["driverOptions"])
                            : null,
                        Labels = operation.Labels,
                    },
                    token).ConfigureAwait(false);
                return true;
            }

            RequireOwned(existing.Labels, operation);
            return false;
        }

        private async Task<bool> CreateContainerAsync(
            ComposeProject project,
            ComposePlan plan,
            ComposePlanOperation operation,
            CancellationToken token)
        {
            var existing = (await this.NamedContainersAsync(operation.ResourceName, token).ConfigureAwait(false)).SingleOrDefault(container => container.Names.Any(name => name.TrimStart('/') == operation.ResourceName));
            if (existing is not null)
            {
                RequireOwned(existing.Labels, operation);
                return false;
            }

            var service = project.Services[operation.Labels["com.docker.compose.service"]];
            await this.CreateServiceContainerAsync(project, service, operation.ResourceName, operation.Labels, true, null, token).ConfigureAwait(false);
            return true;
        }

        private async Task CreateServiceContainerAsync(
            ComposeProject project,
            ComposeService service,
            string name,
            IReadOnlyDictionary<string, string> labels,
            bool publishServicePorts,
            IReadOnlyList<string>? command,
            CancellationToken token)
        {
            var ports = new Dictionary<string, object>(StringComparer.Ordinal);
            if (publishServicePorts)
            {
                foreach (var port in service.Ports)
                {
                    ports[$"{port.Target}/{port.Protocol}"] = new
                    {
                    };
                }
            }

            foreach (var expose in service.Expose)
            {
                var slash = expose.LastIndexOf('/');
                var target = slash < 0 ? expose : expose[..slash];
                var protocol = slash < 0 ? "tcp" : expose[(slash + 1)..];
                ports[$"{target}/{protocol}"] = new
                {
                };
            }

            var bindings = publishServicePorts
                ? service.Ports
                    .Where(port => port.Published is not null)
                    .GroupBy(port => $"{port.Target}/{port.Protocol}", StringComparer.Ordinal)
                    .ToDictionary(
                        group => group.Key,
                        group => (IReadOnlyList<ContainerPortBinding>)group
                            .Select(port => new ContainerPortBinding
                            {
                                HostIp = port.HostIp,
                                HostPort = port.Published!.Value.ToString(
                                    System.Globalization.CultureInfo.InvariantCulture),
                            })
                            .ToArray(),
                        StringComparer.Ordinal)
                : new Dictionary<string, IReadOnlyList<ContainerPortBinding>>(
                    StringComparer.Ordinal);
            var mounts = service.Mounts
                .Select(mount => $"{mount.Source}:{mount.Target}{(mount.ReadOnly ? ":ro" : string.Empty)}")
                .ToList();
            mounts.AddRange(await ComposeLocalMaterials.PrepareAsync(project, service, this.ExecutionOptions, token).ConfigureAwait(false));
            if (service.UseApiSocket)
            {
                var source = this.ExecutionOptions.ApiSocketPath ?? this.apiSocketPath
                    ?? throw new DockerConfigurationException("use_api_socket requires a local Unix Engine endpoint or an explicit daemon-side socket path.");
                mounts.Add($"{source}:/var/run/docker.sock:rw");
            }

            var networking = MacNetworking(project, service);
            await this.engine.CreateContainerAsync(
                new CreateContainerParameters
                {
                    Name = name,
                    Image = service.Image ?? string.Empty,
                    Command = command ?? service.Command,
                    Entrypoint = service.Entrypoint,
                    Environment = service.Environment
                        .Select(pair => pair.Value is null ? pair.Key : $"{pair.Key}={pair.Value}")
                        .ToArray(),
                    WorkingDirectory = service.WorkingDirectory,
                    User = service.User,
                    Hostname = service.Hostname,
                    Domainname = service.Domainname,
                    Tty = service.Tty ? true : null,
                    OpenStdin = service.StdinOpen ? true : null,
                    AttachStdin = service.Attach ? true : null,
                    StopSignal = service.StopSignal,
                    Platform = service.Platform,
                    Labels = MergeContainerLabels(labels, service.Annotations),
                    ExposedPorts = ports.Count == 0 ? null : ports,
                    Healthcheck = HealthConfig(service.Healthcheck),
                    HostConfig = HostConfig(project, service, mounts, bindings, networking),
                    NetworkingConfiguration = networking,
                },
                token).ConfigureAwait(false);
            if (service.NetworkMode is { Length: > 0 } || networking is not null)
                return;

            foreach (var network in service.Networks)
            {
                var resource = project.Networks[network.Name];
                var networkName = resource.Name == resource.Key
                    ? $"{project.Name}_{resource.Key}"
                    : resource.Name;
                await this.engine.ConnectNetworkAsync(networkName, name, network.Aliases, token).ConfigureAwait(false);
            }
        }

        private Task PullImageAsync(ComposePlanOperation operation, CancellationToken token)
        {
            operation.Intent.TryGetValue("pull_policy", out var policy);
            return this.PullImageAsync(operation.ResourceName, policy, token);
        }

        private async Task PullImageAsync(string image, string? pullPolicy, CancellationToken token)
        {
            if (pullPolicy is "missing" or "if_not_present")
            {
                if (await this.engine.TryInspectImageAsync(image, token).ConfigureAwait(false)
                    is not null)
                {
                    return;
                }
            }
            else if (pullPolicy is "daily")
            {
                var inspect = await this.engine.TryInspectImageAsync(image, token)
                    .ConfigureAwait(false);
                if (inspect?.Created is { } created
                    && DateTimeOffset.UtcNow - created < TimeSpan.FromDays(1))
                {
                    return;
                }
            }

            await this.engine.PullAsync(image, token).ConfigureAwait(false);
        }

        private async Task StartOwnedAsync(ComposeProject project, ComposePlanOperation operation, CancellationToken token)
        {
            var item = (await this.NamedContainersAsync(operation.ResourceName, token).ConfigureAwait(false)).SingleOrDefault(container => container.Names.Any(name => name.TrimStart('/') == operation.ResourceName));
            if (item is null)
                throw new DockerConfigurationException($"Compose container '{operation.ResourceName}' was not created.");
            RequireOwned(item.Labels, operation);
            await this.WaitForDependenciesAsync(project, operation.Labels["com.docker.compose.service"], token).ConfigureAwait(false);
            await this.engine.StartContainerAsync(operation.ResourceName, token).ConfigureAwait(false);
            var service = project.Services[operation.Labels["com.docker.compose.service"]];
            await this.RunHooksAsync(operation.ResourceName, service.Lifecycle.PostStart, token).ConfigureAwait(false);
        }

        private async Task StartServiceAsync(
            ComposeProject project,
            string container,
            CancellationToken token)
        {
            var service = FindService(project, container);
            await this.engine.StartContainerAsync(container, token).ConfigureAwait(false);
            await this.RunHooksAsync(container, service.Lifecycle.PostStart, token).ConfigureAwait(false);
        }

        private async Task StopServiceAsync(
            ComposeProject project,
            string container,
            CancellationToken token)
        {
            var service = FindService(project, container);
            await this.RunHooksAsync(container, service.Lifecycle.PreStop, token).ConfigureAwait(false);
            await this.engine.StopContainerAsync(container, token).ConfigureAwait(false);
        }

        private async Task RunHooksAsync(
            string container,
            IReadOnlyList<ComposeLifecycleHook> hooks,
            CancellationToken token)
        {
            foreach (var hook in hooks)
            {
                var exec = await this.engine.CreateExecAsync(
                    container,
                    new ExecCreateParameters
                    {
                        Command = hook.Command,
                        AttachStandardOutput = false,
                        AttachStandardError = false,
                        WorkingDirectory = hook.WorkingDirectory,
                        User = hook.User,
                    },
                    token).ConfigureAwait(false);
                await foreach (var _ in this.engine.StartExecAsync(
                    exec.Id,
                    new ExecStartParameters(),
                    token).ConfigureAwait(false))
                {
                }

                var inspect = await this.engine.InspectExecAsync(exec.Id, token).ConfigureAwait(false);
                if (inspect.ExitCode != 0)
                {
                    throw new DockerConfigurationException(
                        $"Compose lifecycle hook for '{container}' exited with code {inspect.ExitCode}.");
                }
            }
        }

        private async Task WaitForDependenciesAsync(ComposeProject project, string serviceName, CancellationToken token)
        {
            foreach (var dependency in project.Services[serviceName].DependsOn.Where(dependency => dependency.Required))
            {
                var deadline = DateTimeOffset.UtcNow + this.ExecutionOptions.DependencyTimeout;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var containers = (await this.ProjectContainersAsync(project.Name, token).ConfigureAwait(false)).Where(container => Owned(container.Labels, project.Name) && Service(container.Labels) == dependency.Service).ToArray();
                    var states = await Task.WhenAll(containers.Select(async container => (await this.engine.InspectContainerAsync(container.Names[0].TrimStart('/'), token).ConfigureAwait(false)).State)).ConfigureAwait(false);
                    if (states.Length > 0 && states.All(state => Satisfies(state, dependency.Condition)))
                        break;
                    if (states.Any(state => Failed(state, dependency.Condition)))
                        throw new DockerConfigurationException($"Dependency '{dependency.Service}' for service '{serviceName}' failed '{dependency.Condition}'.");
                    if (DateTimeOffset.UtcNow >= deadline)
                        throw new DockerConfigurationException($"Dependency '{dependency.Service}' for service '{serviceName}' timed out waiting for '{dependency.Condition}'.");
                    await Task.Delay(this.ExecutionOptions.DependencyPollInterval, token).ConfigureAwait(false);
                }
            }
        }

        private async Task WaitForExitAsync(ComposeProject project, CancellationToken token)
        {
            foreach (var container in await this.PsAsync(project, cancellationToken: token).ConfigureAwait(false))
            {
                var name = container.Names[0].TrimStart('/');
                var result = await this.engine.WaitContainerAsync(name, token).ConfigureAwait(false);
                if (result.StatusCode != 0)
                    throw new DockerConfigurationException($"Service '{Service(container.Labels)}' container '{name}' exited with code {result.StatusCode}.");
            }
        }

        private async Task RemoveOwnedAsync(ComposePlanOperation operation, CancellationToken token)
        {
            switch (operation.Kind)
            {
                case ComposePlanOperationKind.RemoveContainer:
                    var container = (await this.NamedContainersAsync(operation.ResourceName, token).ConfigureAwait(false)).SingleOrDefault(value => value.Names.Any(name => name.TrimStart('/') == operation.ResourceName));
                    if (container is not null)
                    {
                        RequireOwned(container.Labels, operation);
                        await this.engine.RemoveContainerAsync(operation.ResourceName, new ContainerRemoveParameters { Force = true }, token).ConfigureAwait(false);
                    }

                    break;
                case ComposePlanOperationKind.RemoveNetwork:
                    var network = (await this.engine.ListNetworksAsync(token).ConfigureAwait(false)).SingleOrDefault(value => value.Name == operation.ResourceName);
                    if (network is not null)
                    {
                        RequireOwned(network.Labels, operation);
                        await this.engine.RemoveNetworkAsync(operation.ResourceName, token).ConfigureAwait(false);
                    }

                    break;
                case ComposePlanOperationKind.RemoveVolume:
                    var volume = (await this.engine.ListVolumesAsync(token).ConfigureAwait(false)).Volumes.SingleOrDefault(value => value.Name == operation.ResourceName);
                    if (volume is not null)
                    {
                        RequireOwned(volume.Labels, operation);
                        await this.engine.RemoveVolumeAsync(operation.ResourceName, token).ConfigureAwait(false);
                    }

                    break;
            }
        }

        private Task RemoveCreatedAsync(ComposePlanOperation operation, CancellationToken token)
            => operation.Kind switch
            {
                ComposePlanOperationKind.CreateContainer => this.RemoveOwnedAsync(operation with { Kind = ComposePlanOperationKind.RemoveContainer }, token),
                ComposePlanOperationKind.CreateNetwork => this.RemoveOwnedAsync(operation with { Kind = ComposePlanOperationKind.RemoveNetwork }, token),
                ComposePlanOperationKind.CreateVolume => this.RemoveOwnedAsync(operation with { Kind = ComposePlanOperationKind.RemoveVolume }, token),
                _ => Task.CompletedTask,
            };

        private Task ChangeServicesAsync(ComposeProject project, Func<string, CancellationToken, Task> action, CancellationToken token)
            => this.ChangeServicesAsync(project, action, null, token);

        private async Task ChangeServicesAsync(
            ComposeProject project,
            Func<string, CancellationToken, Task> action,
            ComposeServiceSelection? selection,
            CancellationToken token)
        {
            var containers = await this.SelectedContainersAsync(project, selection, token).ConfigureAwait(false);
            foreach (var service in project.DependencyOrder)
            {
                foreach (var item in containers.Where(item => Service(item.Labels) == service).OrderBy(Name, StringComparer.Ordinal))
                    await action(Name(item), token).ConfigureAwait(false);
            }
        }

        private async Task<IReadOnlyList<ContainerListResponse>> SelectedContainersAsync(ComposeProject project, ComposeServiceSelection? selection, CancellationToken token)
        {
            var selected = selection is null ? null : ValidateSelection(project, selection);
            return (await this.ProjectContainersAsync(project.Name, token).ConfigureAwait(false)).Where(container => Owned(container.Labels, project.Name) && project.Services.ContainsKey(Service(container.Labels)) && (selected is null || selected.Contains(Service(container.Labels)))).OrderBy(container => Service(container.Labels), StringComparer.Ordinal).ToArray();
        }

        private Task<IList<ContainerListResponse>> NamedContainersAsync(
            string name,
            CancellationToken token)
            => this.engine.ListContainersAsync(NamedContainers(name), token);

        private Task<IList<ContainerListResponse>> ProjectContainersAsync(
            string project,
            CancellationToken token)
            => this.engine.ListContainersAsync(ProjectContainers(project), token);
    }

    /// <summary>
    /// The `IComposeDockerEngine` the local executor runs against when the caller supplies a real
    /// Docker client.
    /// </summary>
    internal sealed class DockerComposeEngine : IComposeDockerEngine
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeEngine"/> class. Creates the
        /// Engine surface the local executor runs against.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        internal DockerComposeEngine(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task PullAsync(string image, CancellationToken token)
        {
            await foreach (var _ in this.client.Images.PullImageAsync(new ImagePullParameters { FromImage = image }, token).ConfigureAwait(false))
            {
            }
        }

        /// <inheritdoc/>
        public Task<ImageInspectResponse?> TryInspectImageAsync(string image, CancellationToken token)
            => this.client.Images.TryInspectImageAsync(image, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<ImagePullResponse> PullWithProgressAsync(string image, CancellationToken token)
            => this.client.Images.PullImageAsync(new ImagePullParameters { FromImage = image }, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<ImagePullResponse> PushAsync(string image, ImagePushParameters? parameters, CancellationToken token)
            => this.client.Images.PushImageAsync(image, parameters, token);

        /// <inheritdoc/>
        public Task<ImageCommitResponse> CommitContainerAsync(ImageCommitParameters parameters, CancellationToken token)
            => this.client.Images.CommitContainerChangesAsync(parameters, token);

        /// <inheritdoc/>
        public Task<IList<ContainerListResponse>> ListContainersAsync(
            CancellationToken token)
            => this.client.Containers.ListContainersAsync(new ContainersListParameters { All = true }, token);

        /// <inheritdoc/>
        public Task<IList<ContainerListResponse>> ListContainersAsync(
            ContainersListParameters parameters,
            CancellationToken token)
            => this.client.Containers.ListContainersAsync(parameters, token);

        /// <inheritdoc/>
        public Task<ContainerInspectResponse> InspectContainerAsync(string name, CancellationToken token)
            => this.client.Containers.InspectContainerAsync(name, cancellationToken: token);

        /// <inheritdoc/>
        public Task<DockerAttachment> AttachContainerAsync(string name, ContainerAttachParameters parameters, CancellationToken token)
            => this.client.Containers.AttachContainerAsync(name, parameters, token);

        /// <inheritdoc/>
        public Task<ContainerProcessesResponse> ListProcessesAsync(string name, ContainerProcessesParameters? parameters, CancellationToken token)
            => this.client.Containers.ListProcessesAsync(name, parameters, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(string name, ContainerLogsParameters parameters, CancellationToken token)
            => this.client.Containers.GetLogsAsync(name, parameters, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(string name, ContainerStatsParameters? parameters, CancellationToken token)
            => this.client.Containers.GetStatsAsync(name, parameters, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<DockerEventResponse> GetEventsAsync(DockerEventsParameters? parameters, CancellationToken token)
            => this.client.System.GetEventsAsync(parameters, token);

        /// <inheritdoc/>
        public Task<ContainerWaitResponse> WaitContainerAsync(string name, CancellationToken token)
            => this.client.Containers.WaitContainerAsync(name, cancellationToken: token);

        /// <inheritdoc/>
        public Task<IList<NetworkResponse>> ListNetworksAsync(CancellationToken token)
            => this.client.Networks.ListNetworksAsync(cancellationToken: token);

        /// <inheritdoc/>
        public Task<VolumeListResponse> ListVolumesAsync(CancellationToken token)
            => this.client.Volumes.ListVolumesAsync(cancellationToken: token);

        /// <inheritdoc/>
        public async Task CreateNetworkAsync(NetworkCreateParameters value, CancellationToken token)
            => _ = await this.client.Networks.CreateNetworkAsync(value, token).ConfigureAwait(false);

        /// <inheritdoc/>
        public async Task CreateVolumeAsync(VolumeCreateParameters value, CancellationToken token)
            => _ = await this.client.Volumes.CreateVolumeAsync(value, token).ConfigureAwait(false);

        /// <inheritdoc/>
        public async Task CreateContainerAsync(CreateContainerParameters value, CancellationToken token)
            => _ = await this.client.Containers.CreateContainerAsync(value, token).ConfigureAwait(false);

        /// <inheritdoc/>
        public Task ConnectNetworkAsync(string network, string container, IReadOnlyList<string> aliases, CancellationToken token)
            => this.client.Networks.ConnectNetworkAsync(
                network,
                new NetworkConnectParameters
                {
                    Container = container,
                    EndpointConfiguration = aliases.Count == 0
                        ? null
                        : new NetworkEndpointConfiguration { Aliases = aliases },
                },
                token);

        /// <inheritdoc/>
        public async Task StartContainerAsync(string name, CancellationToken token)
            => _ = await this.client.Containers.StartContainerAsync(name, cancellationToken: token).ConfigureAwait(false);

        /// <inheritdoc/>
        public async Task StopContainerAsync(string name, CancellationToken token)
            => _ = await this.client.Containers.StopContainerAsync(name, new ContainerStopParameters(), token).ConfigureAwait(false);

        /// <inheritdoc/>
        public async Task RestartContainerAsync(string name, CancellationToken token)
            => _ = await this.client.Containers.RestartContainerAsync(name, cancellationToken: token).ConfigureAwait(false);

        /// <inheritdoc/>
        public Task KillContainerAsync(string name, string? signal, CancellationToken token)
        {
            ContainerKillParameters? parameters = signal is null
                ? null
                : new ContainerKillParameters { Signal = signal };
            return this.client.Containers.KillContainerAsync(name, parameters, token);
        }

        /// <inheritdoc/>
        public async Task PauseContainerAsync(string name, CancellationToken token)
            => _ = await this.client.Containers.PauseContainerAsync(name, token).ConfigureAwait(false);

        /// <inheritdoc/>
        public async Task UnpauseContainerAsync(string name, CancellationToken token)
            => _ = await this.client.Containers.UnpauseContainerAsync(name, token).ConfigureAwait(false);

        /// <inheritdoc/>
        public Task<ExecCreateResponse> CreateExecAsync(string container, ExecCreateParameters parameters, CancellationToken token)
            => this.client.Exec.CreateExecAsync(container, parameters, token);

        /// <inheritdoc/>
        public Task<ExecInspectResponse> InspectExecAsync(string id, CancellationToken token)
            => this.client.Exec.InspectExecAsync(id, token);

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> StartExecAsync(string id, ExecStartParameters parameters, CancellationToken token)
            => this.client.Exec.StartExecAsync(id, parameters, token);

        /// <inheritdoc/>
        public Task<ContainerArchiveResponse> GetArchiveAsync(string container, ContainerArchiveParameters parameters, CancellationToken token)
            => this.client.Containers.GetArchiveAsync(container, parameters, token);

        /// <inheritdoc/>
        public Task ExtractArchiveAsync(
            string container,
            ContainerArchiveExtractParameters parameters,
            Stream archive,
            CancellationToken token)
            => this.client.Containers.ExtractArchiveAsync(container, parameters, archive, token);

        /// <inheritdoc/>
        public Task<Stream> ExportContainerAsync(string container, CancellationToken token)
            => this.client.Containers.ExportContainerAsync(container, token);

        /// <inheritdoc/>
        public Task RemoveContainerAsync(string name, ContainerRemoveParameters parameters, CancellationToken token)
            => this.client.Containers.RemoveContainerAsync(name, parameters, token);

        /// <inheritdoc/>
        public Task RemoveNetworkAsync(string name, CancellationToken token)
            => this.client.Networks.RemoveNetworkAsync(name, token);

        /// <inheritdoc/>
        public Task RemoveVolumeAsync(string name, CancellationToken token)
            => this.client.Volumes.RemoveVolumeAsync(name, cancellationToken: token);
    }
}
