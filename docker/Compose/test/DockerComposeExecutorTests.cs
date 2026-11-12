using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose.Tests
{

    public sealed partial class DockerComposeExecutorTests
    {
        [Fact]
        public async Task Watch_dispatch_syncs_then_restarts_only_the_changed_service()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var source = Path.Combine(root, "src");
                Directory.CreateDirectory(source);
                var changed = Path.Combine(source, "app.txt");
                await File.WriteAllTextAsync(changed, "new", TestContext.Current.CancellationToken);
                var project = Project(
                    $$"""
                    name: demo
                    services:
                      app:
                        image: alpine
                        develop:
                          watch:
                            - path: ./src
                              target: /app
                              action: sync+restart
                    """,
                    Path.Combine(root, "compose.yaml"));
                var engine = new RecordingEngine();
                var executor = new DockerComposeExecutor(engine);
                await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                var item = Assert.Single(ComposeWatchPlanner.CreatePlan(project, "app", new ComposeWatchPolicy { ApprovedRoots = [root] }));
                var events = new List<ComposeWatchEvent>();

                await ComposeWatchDispatcher.DispatchAsync(executor, project, new(item, changed, WatcherChangeTypes.Changed), progress: new CallbackProgress<ComposeWatchEvent>(events.Add), cancellationToken: TestContext.Current.CancellationToken);

                Assert.Contains("copy-to:demo-app-1:/app", engine.Calls);
                Assert.Contains("restart:demo-app-1", engine.Calls);
                Assert.Equal([ComposeWatchEventKind.SyncStarted, ComposeWatchEventKind.SyncCompleted, ComposeWatchEventKind.RestartStarted, ComposeWatchEventKind.RestartCompleted], events.Select(value => value.Kind));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Watch_dispatch_requires_an_explicit_handler_for_sync_deletions()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var item = new ComposeWatchPlanItem("app", "/source", "/app", ComposeWatchAction.Sync, [], false, new("compose.yaml", 1, 1, 1, 1));
            var change = new ComposeWatchChange(item, "/source/gone.txt", WatcherChangeTypes.Deleted);
            var invoked = false;

            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => ComposeWatchDispatcher.DispatchAsync(
                    new DockerComposeExecutor(new RecordingEngine()),
                    project,
                    change,
                    cancellationToken: TestContext.Current.CancellationToken));
            await ComposeWatchDispatcher.DispatchAsync(
                new DockerComposeExecutor(new RecordingEngine()),
                project,
                change,
                delete: (_, _) =>
                {
                    invoked = true;
                    return Task.CompletedTask;
                },
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(invoked);
        }

        [Fact]
        public async Task Recreate_replaces_only_an_existing_selected_owned_service()
        {
            var project = Project("""
                name: demo
                services:
                  app: { image: alpine }
                  worker: { image: busybox }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);

            await executor.RecreateAsync(project, new ComposeServiceSelection(["app"]), cancellationToken: TestContext.Current.CancellationToken);

            Assert.Contains("remove:demo-app-1", engine.Calls);
            Assert.Equal(2, engine.Creates.Count(create => create == "demo-app-1"));
            Assert.Single(engine.Creates, create => create == "demo-worker-1");
            await Assert.ThrowsAsync<DockerConfigurationException>(() => executor.RecreateAsync(project, new ComposeServiceSelection(["missing"]), cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_working_dir_user_restart_dns_and_healthcheck()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    working_dir: /work
                    user: "1000:1000"
                    restart: on-failure:3
                    dns: [1.1.1.1]
                    healthcheck:
                      test: ["CMD", "true"]
                      interval: 5s
                      timeout: 1s
                      retries: 2
                    privileged: true
                    devices: [/dev/null:/dev/null:rwm]
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions
                {
                    PullImages = false,
                    Policy = new ComposePlanPolicy
                    {
                        AllowPrivilegedServices = true,
                        AllowDevices = true,
                    },
                },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("/work", created.WorkingDirectory);
            Assert.Equal("1000:1000", created.User);
            Assert.Equal(["CMD", "true"], created.Healthcheck?.Test);
            Assert.Equal(5_000_000_000, created.Healthcheck?.Interval);
            Assert.Equal("on-failure", created.HostConfig?.RestartPolicy?.Name);
            Assert.Equal(3, created.HostConfig?.RestartPolicy?.MaximumRetryCount);
            Assert.Equal(["1.1.1.1"], created.HostConfig?.Dns);
            Assert.True(created.HostConfig?.Privileged);
            Assert.Equal("/dev/null", created.HostConfig?.Devices?.Single().PathOnHost);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_hostname_extra_hosts_expose_tty_and_stdin()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    hostname: app.host
                    extra_hosts:
                      - "db:198.51.100.2"
                    expose:
                      - "8080"
                    tty: true
                    stdin_open: true
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("app.host", created.Hostname);
            Assert.True(created.Tty);
            Assert.True(created.OpenStdin);
            Assert.Equal(["db:198.51.100.2"], created.HostConfig?.ExtraHosts);
            Assert.True(created.ExposedPorts?.ContainsKey("8080/tcp"));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_attach_stdin_independently_of_stdin_open()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    attach: true
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Null(created.OpenStdin);
            Assert.True(created.AttachStdin);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_cap_add_read_only_init_and_shm_size()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    cap_add: [NET_ADMIN]
                    cap_drop: [MKNOD]
                    read_only: true
                    init: true
                    shm_size: 64m
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions
                {
                    PullImages = false,
                    Policy = new ComposePlanPolicy { AllowPrivilegedServices = true },
                },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal(["NET_ADMIN"], created.HostConfig?.CapAdd);
            Assert.Equal(["MKNOD"], created.HostConfig?.CapDrop);
            Assert.True(created.HostConfig?.ReadonlyRootfs);
            Assert.True(created.HostConfig?.Init);
            Assert.Equal(67_108_864, created.HostConfig?.ShmSize);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_tmpfs_ulimits_and_stop_settings()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    stop_signal: SIGTERM
                    stop_grace_period: 10s
                    tmpfs:
                      - /run
                      - /tmp:size=64m
                    ulimits:
                      nofile:
                        soft: 1024
                        hard: 2048
                      nproc: 65535
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("SIGTERM", created.StopSignal);
            Assert.Equal(10, created.HostConfig?.StopTimeout);
            Assert.Equal(string.Empty, created.HostConfig?.Tmpfs?["/run"]);
            Assert.Equal("size=64m", created.HostConfig?.Tmpfs?["/tmp"]);
            Assert.Equal(1024, created.HostConfig?.Ulimits?.Single(limit => limit.Name == "nofile").Soft);
            Assert.Equal(65535, created.HostConfig?.Ulimits?.Single(limit => limit.Name == "nproc").Hard);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_group_add_sysctls_and_security_opt()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    group_add: ["1000", audio]
                    sysctls:
                      net.core.somaxconn: "1024"
                    security_opt:
                      - no-new-privileges:true
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal(["1000", "audio"], created.HostConfig?.GroupAdd);
            Assert.Equal("1024", created.HostConfig?.Sysctls?["net.core.somaxconn"]);
            Assert.Equal(["no-new-privileges:true"], created.HostConfig?.SecurityOpt);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_logging_platform_and_dns_search()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    platform: linux/amd64
                    dns_search: [example.test]
                    logging:
                      driver: json-file
                      options:
                        max-size: 10m
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("linux/amd64", created.Platform);
            Assert.Equal(["example.test"], created.HostConfig?.DnsSearch);
            Assert.Equal("json-file", created.HostConfig?.LogConfig?.Type);
            Assert.Equal("10m", created.HostConfig?.LogConfig?.Config?["max-size"]);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_namespace_modes()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    network_mode: none
                    ipc: shareable
                    pid: host
                    userns_mode: host
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions
                {
                    PullImages = false,
                    Policy = new ComposePlanPolicy { AllowPrivilegedServices = true },
                },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("none", created.HostConfig?.NetworkMode);
            Assert.Equal("shareable", created.HostConfig?.IpcMode);
            Assert.Equal("host", created.HostConfig?.PidMode);
            Assert.Equal("host", created.HostConfig?.UsernsMode);
            Assert.DoesNotContain(engine.Calls, call => call.StartsWith("connect:", StringComparison.Ordinal));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_maps_service_namespace_to_container_name()
        {
            var project = Project("""
                name: demo
                services:
                  database:
                    image: postgres
                  app:
                    image: alpine
                    network_mode: service:database
                    ipc: service:database
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var app = engine.Created.Single(item => item.Name == "demo-app-1");
            Assert.Equal("container:demo-database-1", app.HostConfig?.NetworkMode);
            Assert.Equal("container:demo-database-1", app.HostConfig?.IpcMode);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_cpus_mem_limit_and_pids_limit()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    cpus: "0.5"
                    mem_limit: 64m
                    pids_limit: 100
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal(500_000_000, created.HostConfig?.NanoCpus);
            Assert.Equal(67_108_864, created.HostConfig?.Memory);
            Assert.Equal(100, created.HostConfig?.PidsLimit);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_cpu_shares_period_quota_and_cpuset()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    cpu_shares: 1024
                    cpu_period: 100000
                    cpu_quota: 50000
                    cpuset: "0-1"
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal(1024, created.HostConfig?.CpuShares);
            Assert.Equal(100_000, created.HostConfig?.CpuPeriod);
            Assert.Equal(50_000, created.HostConfig?.CpuQuota);
            Assert.Equal("0-1", created.HostConfig?.CpusetCpus);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_volumes_from_mapped_to_container_names()
        {
            var project = Project("""
                name: demo
                services:
                  data:
                    image: alpine
                  app:
                    image: alpine
                    volumes_from:
                      - data:ro
                      - container:other:rw
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var app = engine.Created.Single(item => item.Name == "demo-app-1");
            Assert.Equal(["demo-data-1:ro", "other:rw"], app.HostConfig?.VolumesFrom);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_skips_pull_when_pull_policy_is_missing_and_image_exists()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    pull_policy: missing
                """);
            var engine = new RecordingEngine();
            engine.Images["alpine"] = new ImageInspectResponse { Id = "sha256:present" };
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(project, new ComposePlanOptions(), TestContext.Current.CancellationToken);

            Assert.DoesNotContain(engine.Calls, call => call.StartsWith("pull:", StringComparison.Ordinal));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_gpus_as_device_requests()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    gpus: all
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions
                {
                    PullImages = false,
                    Policy = new ComposePlanPolicy { AllowDevices = true },
                },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            var request = Assert.Single(created.HostConfig?.DeviceRequests ?? []);
            Assert.Equal("nvidia", request.Driver);
            Assert.Equal(-1, request.Count);
            Assert.Equal(["gpu"], request.Capabilities?.Single());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_annotations_mem_reservation_isolation_and_oom()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    annotations:
                      com.example.owner: team
                    mem_reservation: 32m
                    isolation: default
                    runtime: runc
                    oom_kill_disable: true
                    oom_score_adj: 200
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal("team", created.Labels?["com.example.owner"]);
            Assert.Equal(33_554_432, created.HostConfig?.MemoryReservation);
            Assert.Equal("default", created.HostConfig?.Isolation);
            Assert.Equal("runc", created.HostConfig?.Runtime);
            Assert.True(created.HostConfig?.OomKillDisable);
            Assert.Equal(200, created.HostConfig?.OomScoreAdj);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_mac_address_and_domainname()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    mac_address: "02:42:ac:11:00:02"
                    domainname: example.test
                """);
            var engine = new RecordingEngine();

            await new DockerComposeExecutor(engine).ApplyAsync(
                project,
                new ComposePlanOptions { PullImages = false },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Null(created.MacAddress);
            Assert.Equal("02:42:ac:11:00:02", created.NetworkingConfiguration!.Endpoints["bridge"].MacAddress);
            Assert.Equal("example.test", created.Domainname);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
        public async Task Apply_sends_dns_opt_and_uts()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    dns_opt: [ndots:2]
                    uts: host
                """);
            var engine = new RecordingEngine();

            await new DockerComposeExecutor(engine).ApplyAsync(
                project,
                new ComposePlanOptions
                {
                    PullImages = false,
                    Policy = new ComposePlanPolicy { AllowPrivilegedServices = true },
                },
                TestContext.Current.CancellationToken);

            var created = Assert.Single(engine.Created);
            Assert.Equal(["ndots:2"], created.HostConfig?.DnsOptions);
            Assert.Equal("host", created.HostConfig?.UTSMode);
        }

        [Fact]
        public async Task Apply_runs_post_start_and_pre_stop_hooks_through_exec()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    post_start:
                      - command: [echo, started]
                    pre_stop:
                      - command: [echo, stopping]
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(project, new ComposePlanOptions { PullImages = false }, TestContext.Current.CancellationToken);
            await executor.StopAsync(project, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Contains("exec-create:demo-app-1:echo started", engine.Calls);
            Assert.Contains("exec-create:demo-app-1:echo stopping", engine.Calls);
            Assert.Contains("exec-inspect:exec-id", engine.Calls);
        }

        [Fact]
        public async Task Lifecycle_creates_owned_resources_converges_and_never_adopts_lookalikes()
        {
            var project = Project("""
                name: demo
                services:
                  database: { image: postgres }
                  app:
                    image: alpine
                    depends_on: [database]
                    networks: [private]
                    volumes: [data:/data]
                networks: { private: {} }
                volumes: { data: {} }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;

            await executor.PullAsync(project, token);
            var pullProgress = new List<ComposeImageProgress>();
            await foreach (var frame in executor.PullWithProgressAsync(project, token))
                pullProgress.Add(frame);
            var push = new List<ComposeImageProgress>();
            await foreach (var frame in executor.PushAsync(project, cancellationToken: token))
                push.Add(frame);
            await executor.ApplyAsync(project, cancellationToken: token);
            await executor.ApplyAsync(project, cancellationToken: token);
            await executor.CommitAsync(project, "app", new ImageCommitParameters { Repository = "example/app" }, token);
            var ps = await executor.PsAsync(project, cancellationToken: token);
            await executor.StopAsync(project, cancellationToken: token);
            await executor.RestartAsync(project, cancellationToken: token);
            await executor.KillAsync(project, "SIGTERM", token);
            await executor.PauseAsync(project, token);
            await executor.UnpauseAsync(project, token);
            var waits = await executor.WaitAsync(project, cancellationToken: token);
            var top = await executor.TopAsync(project, cancellationToken: token);
            var ports = await executor.PortAsync(project, "app", 80, cancellationToken: token);
            var images = await executor.ImagesAsync(project, cancellationToken: token);
            var volumes = await executor.VolumesAsync(project, cancellationToken: token);
            var projects = await DockerComposeExecutor.LsAsync(engine, token);
            var exec = new List<ComposeExecFrame>();
            await foreach (var frame in executor.ExecAsync(project, "app", ["echo", "ok"], cancellationToken: token))
            {
                exec.Add(frame);
            }

            await using var attachment = await executor.AttachAsync(project, "app", cancellationToken: token);
            await using var archive = await executor.CopyFromAsync(project, "app", "/etc/hosts", token);
            await executor.CopyToAsync(project, "app", "/tmp", new MemoryStream([1, 2, 3]), cancellationToken: token);
            await using var export = await executor.ExportAsync(project, "app", token);
            var run = await executor.RunAsync(project, "app", new ComposeRunOptions { Command = ["echo", "run"] }, token);
            Assert.Contains(engine.Containers, container => container.Labels.TryGetValue("com.docker.compose.oneoff", out var oneoff) && oneoff == "True");
            await executor.RmAsync(project, new ComposeRmOptions { Force = true }, token);
            await executor.DownAsync(project, cancellationToken: token);

            Assert.Equal(3, engine.Creates.Count);
            Assert.Equal(["database", "app"], push.Select(frame => frame.Service));
            Assert.Equal(["database", "app"], pullProgress.Select(frame => frame.Service));
            Assert.Contains("commit:demo-app-1", engine.Calls);
            Assert.Equal(["pull:postgres", "pull:alpine", "pull:postgres", "pull:alpine", "pull:postgres", "pull:alpine", "pull:alpine"], engine.Calls.Where(call => call.StartsWith("pull", StringComparison.Ordinal)));
            Assert.Equal(2, ps.Count);
            Assert.Equal(["demo_private"], engine.NetworksCreated);
            Assert.Equal(["demo_data"], engine.VolumesCreated);
            Assert.Contains("connect:demo_private:demo-app-1", engine.Calls);
            Assert.Contains("kill:demo-app-1:SIGTERM", engine.Calls);
            Assert.Contains("pause:demo-app-1", engine.Calls);
            Assert.Contains("unpause:demo-app-1", engine.Calls);
            Assert.Equal(2, waits.Count);
            Assert.Equal(2, top.Count);
            Assert.Equal("8080", Assert.Single(ports).HostPort);
            Assert.Equal("app", top.Single(item => item.Service == "app").Service);
            Assert.Equal(["alpine", "postgres"], images);
            Assert.Single(volumes);
            Assert.Equal("demo", Assert.Single(projects).Name);
            Assert.Equal("app", Assert.Single(exec).Service);
            Assert.Contains("exec-create:demo-app-1:echo ok", engine.Calls);
            Assert.Equal("demo-app-1", attachment.Container);
            Assert.Contains("attach:demo-app-1", engine.Calls);
            Assert.Contains("copy-from:demo-app-1:/etc/hosts", engine.Calls);
            Assert.Contains("copy-to:demo-app-1:/tmp", engine.Calls);
            Assert.Contains("export:demo-app-1", engine.Calls);
            Assert.Equal("app", run.Service);
            Assert.Equal(0, run.ExitCode);
            Assert.Contains("remove:demo-app-1", engine.Calls);
            Assert.Contains("remove:demo-database-1", engine.Calls);
            Assert.Equal(["remove-network:demo_private", "remove-volume:demo_data"], engine.Calls.Where(call => call.StartsWith("remove-network", StringComparison.Ordinal) || call.StartsWith("remove-volume", StringComparison.Ordinal)));

            engine.Containers.Add(new ContainerListResponse { Names = ["/demo-app-1"], Labels = new Dictionary<string, string>() });
            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Apply_cancellation_removes_only_resources_created_by_that_apply()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                networks: { private: {} }
                volumes: { data: {} }
                """);
            var engine = new RecordingEngine();
            using var cancellation = new CancellationTokenSource();
            engine.CancelAfterNetwork = cancellation;

            await Assert.ThrowsAsync<OperationCanceledException>(() => new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: cancellation.Token));

            Assert.Empty(engine.Networks);
            Assert.Empty(engine.Volumes);
            Assert.Empty(engine.Containers);
            Assert.Equal(["remove-network:demo_private"], engine.Calls.Where(call => call.StartsWith("remove", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task Create_provisions_owned_resources_without_starting_services()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine();

            await new DockerComposeExecutor(engine).CreateAsync(project, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(["demo-app-1"], engine.Creates);
            Assert.DoesNotContain(engine.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Scale_reconciles_owned_replicas_and_rejects_unsafe_or_stale_containers()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);

            var up = Assert.Single(
                await executor.ScaleAsync(project, new Dictionary<string, int> { ["app"] = 3 }, token));
            var down = Assert.Single(
                await executor.ScaleAsync(project, new Dictionary<string, int> { ["app"] = 1 }, token));

            Assert.Equal(["demo-app-2", "demo-app-3"], up.Created);
            Assert.Equal(["demo-app-3", "demo-app-2"], down.Removed);
            Assert.Equal(["demo-app-1"], engine.Containers.Select(container => container.Names.Single().TrimStart('/')));

            var stale = new ContainerListResponse
            {
                Names = engine.Containers[0].Names,
                Image = engine.Containers[0].Image,
                State = engine.Containers[0].State,
                Labels = new Dictionary<string, string>(engine.Containers[0].Labels) { ["com.neotales.compose.config-digest"] = "stale" },
            };
            engine.Containers[0] = stale;
            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.ScaleAsync(
                    project,
                    new Dictionary<string, int> { ["app"] = 2 },
                    TestContext.Current.CancellationToken));

            var named = Project("""
                name: demo
                services: { app: { image: alpine, container_name: fixed } }
                """);
            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.ScaleAsync(
                    named,
                    new Dictionary<string, int> { ["app"] = 2 },
                    TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Rm_rejects_running_containers_without_force()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine();
            await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            engine.Containers[0] = new ContainerListResponse { Names = ["/demo-app-1"], Image = "alpine", Labels = engine.Containers[0].Labels, State = "running" };

            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => new DockerComposeExecutor(engine).RmAsync(project, cancellationToken: TestContext.Current.CancellationToken));
            Assert.DoesNotContain(engine.Calls, call => call.StartsWith("remove:", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Logs_preserve_service_container_and_stream_identity()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine();
            var token = TestContext.Current.CancellationToken;
            await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: token);

            var logs = new List<ComposeLogFrame>();
            await foreach (var frame in new DockerComposeExecutor(engine)
                .GetLogsAsync(project, cancellationToken: token))
            {
                logs.Add(frame);
            }

            var stats = new List<ComposeStatsFrame>();
            await foreach (var frame in new DockerComposeExecutor(engine)
                .GetStatsAsync(project, cancellationToken: token))
            {
                stats.Add(frame);
            }

            var events = new List<ComposeEvent>();
            await foreach (var value in new DockerComposeExecutor(engine)
                .GetEventsAsync(project, cancellationToken: token))
            {
                events.Add(value);
            }

            var log = Assert.Single(logs);
            Assert.Equal("app", log.Service);
            Assert.Equal("demo-app-1", log.Container);
            Assert.Equal(ContainerLogSource.StandardOutput, log.Frame.Stream);
            Assert.Equal("app", Assert.Single(stats).Service);
            Assert.Equal("app", Assert.Single(events).Service);
            Assert.Contains("com.docker.compose.project=demo", engine.EventParameters!.Filters!["label"]);
        }

        [Fact]
        public async Task Follow_logs_multiplex_services_and_cancel_blocked_streams()
        {
            var project = Project("""
                name: demo
                services:
                  blocked: { image: alpine }
                  worker: { image: busybox }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);
            var blockedStarted = NewSignal();
            var blockedCancelled = NewSignal();
            engine.LogStreams = (name, streamToken) => name.EndsWith(
                "blocked-1",
                StringComparison.Ordinal)
                    ? BlockedLogs(blockedStarted, blockedCancelled, streamToken)
                    : CompletedLogs(streamToken);

            await using var frames = executor.GetLogsAsync(
                project,
                selection: null,
                parameters: new ContainerLogsParameters
                {
                    Follow = true,
                    StandardOutput = true,
                    StandardError = true,
                },
                token).GetAsyncEnumerator(token);

            Assert.True(await frames.MoveNextAsync());
            Assert.Equal("worker", frames.Current.Service);
            Assert.Equal("demo-worker-1", frames.Current.Container);
            Assert.True(blockedStarted.Task.IsCompleted);
            await frames.DisposeAsync();
            Assert.True(blockedCancelled.Task.IsCompleted);
        }

        [Fact]
        public async Task Streaming_stats_multiplex_services_and_cancel_blocked_streams()
        {
            var project = Project("""
                name: demo
                services:
                  blocked: { image: alpine }
                  worker: { image: busybox }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);
            var blockedStarted = NewSignal();
            var blockedCancelled = NewSignal();
            engine.StatsStreams = (name, streamToken) => name.EndsWith(
                "blocked-1",
                StringComparison.Ordinal)
                    ? BlockedStats(blockedStarted, blockedCancelled, streamToken)
                    : CompletedStats(streamToken);

            await using var frames = executor.GetStatsAsync(
                project,
                selection: null,
                parameters: new ContainerStatsParameters { Stream = true },
                token).GetAsyncEnumerator(token);

            Assert.True(await frames.MoveNextAsync());
            Assert.Equal("worker", frames.Current.Service);
            Assert.Equal("demo-worker-1", frames.Current.Container);
            Assert.True(blockedStarted.Task.IsCompleted);
            await frames.DisposeAsync();
            Assert.True(blockedCancelled.Task.IsCompleted);
        }

        [Fact]
        public async Task Non_follow_logs_start_concurrently_but_emit_in_service_order()
        {
            var project = Project("""
                name: demo
                services:
                  first: { image: alpine }
                  second: { image: busybox }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);
            var secondStarted = NewSignal();
            engine.LogStreams = (name, streamToken) => name.EndsWith(
                "first-1",
                StringComparison.Ordinal)
                    ? LogsAfterSignal(secondStarted, streamToken)
                    : SignalingLogs(secondStarted, streamToken);
            var services = new List<string>();

            await foreach (var frame in executor.GetLogsAsync(
                project,
                selection: null,
                parameters: new ContainerLogsParameters
                {
                    StandardOutput = true,
                    StandardError = true,
                },
                token))
            {
                services.Add(frame.Service);
            }

            Assert.Equal(["first", "second"], services);
        }

        [Fact]
        public async Task One_shot_stats_start_concurrently_but_emit_in_service_order()
        {
            var project = Project("""
                name: demo
                services:
                  first: { image: alpine }
                  second: { image: busybox }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);
            var secondStarted = NewSignal();
            engine.StatsStreams = (name, streamToken) => name.EndsWith(
                "first-1",
                StringComparison.Ordinal)
                    ? StatsAfterSignal(secondStarted, streamToken)
                    : SignalingStats(secondStarted, streamToken);
            var services = new List<string>();

            await foreach (var frame in executor.GetStatsAsync(
                project,
                selection: null,
                parameters: new ContainerStatsParameters
                {
                    Stream = false,
                    OneShot = true,
                },
                token))
            {
                services.Add(frame.Service);
            }

            Assert.Equal(["first", "second"], services);
        }

        [Fact]
        public async Task Container_discovery_uses_compose_label_filters()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);

            await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            await DockerComposeExecutor.LsAsync(engine, TestContext.Current.CancellationToken);

            Assert.Contains(
                engine.ContainerListParameters,
                parameters => parameters.All == true
                    && parameters.Filters is { } filters
                    && filters.TryGetValue("label", out var label)
                    && label.SequenceEqual(["com.docker.compose.project=demo"]));
            Assert.Contains(
                engine.ContainerListParameters,
                parameters => parameters.All == true
                    && parameters.Filters is { } filters
                    && filters.TryGetValue("label", out var label)
                    && label.SequenceEqual(["com.docker.compose.project"]));
            Assert.Contains(
                engine.ContainerListParameters,
                parameters => parameters.All == true
                    && parameters.Filters is { } filters
                    && filters.TryGetValue("name", out var name)
                    && name.SequenceEqual(["demo-app-1"]));
        }

        [Fact]
        public async Task Service_selection_scopes_lifecycle_inventory_logs_stats_wait_and_images()
        {
            var project = Project("""
                name: demo
                services:
                  database: { image: postgres, volumes: [database-data:/var/lib/postgresql/data] }
                  app: { image: alpine, volumes: [app-data:/data] }
                volumes: { database-data: {}, app-data: {} }
                """);
            var engine = new RecordingEngine();
            var executor = new DockerComposeExecutor(engine);
            var token = TestContext.Current.CancellationToken;
            await executor.ApplyAsync(project, cancellationToken: token);
            var selection = new ComposeServiceSelection(["app"]);

            await executor.RestartAsync(project, selection, token);
            var ps = await executor.PsAsync(project, selection, token);
            var images = await executor.ImagesAsync(project, selection, token);
            var volumes = await executor.VolumesAsync(project, selection, token);
            var waits = await executor.WaitAsync(project, selection, token);
            var logs = new List<ComposeLogFrame>();
            await foreach (var frame in executor.GetLogsAsync(project, selection, cancellationToken: token))
            {
                logs.Add(frame);
            }

            var stats = new List<ComposeStatsFrame>();
            await foreach (var frame in executor.GetStatsAsync(project, selection, cancellationToken: token))
            {
                stats.Add(frame);
            }

            Assert.Equal("app", Assert.Single(ps).Labels["com.docker.compose.service"]);
            Assert.Equal(["alpine"], images);
            Assert.Equal(["demo_app-data"], volumes.Select(volume => volume.Name));
            Assert.Equal("app", Assert.Single(waits).Service);
            Assert.Equal("app", Assert.Single(logs).Service);
            Assert.Equal("app", Assert.Single(stats).Service);
            Assert.Contains("restart:demo-app-1", engine.Calls);
            Assert.DoesNotContain("restart:demo-database-1", engine.Calls);
            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.PsAsync(
                    project,
                    new ComposeServiceSelection(["missing"]),
                    TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Pull_progress_correlates_frames_redacts_errors_and_emits_only_failure_terminal_state()
        {
            var project = Project("""
                name: demo
                services: { app: { image: registry.example/app } }
                """);
            var engine = new RecordingEngine { PullError = "authorization=super-secret" };
            var updates = new List<DockerProgressUpdate>();

            await foreach (var update in new DockerComposeExecutor(engine).PullProgressAsync(project, TestContext.Current.CancellationToken))
                updates.Add(update);

            Assert.Equal([DockerProgressState.Running, DockerProgressState.Failed], updates.Select(update => update.State));
            Assert.Single(updates.Select(update => update.OperationId).Distinct(StringComparer.Ordinal));
            Assert.All(updates, update => Assert.Equal("registry.example/app", update.Resource));
            Assert.DoesNotContain("super-secret", updates.Single(update => update.Error is not null).Error, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Pull_progress_observes_cancellation_before_starting_an_operation()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await foreach (var _ in new DockerComposeExecutor(new RecordingEngine()).PullProgressAsync(project, cancellation.Token))
                {
                }
            });
        }

        [Fact]
        public async Task Pull_progress_disambiguates_services_that_share_an_image()
        {
            var project = Project("""
                name: demo
                services:
                  first: { image: alpine }
                  second: { image: alpine }
                """);
            var updates = new List<DockerProgressUpdate>();

            await foreach (var update in new DockerComposeExecutor(new RecordingEngine()).PullProgressAsync(project, TestContext.Current.CancellationToken))
                updates.Add(update);

            Assert.Equal(["first", "second"], updates.Where(update => update.State == DockerProgressState.Completed).Select(update => update.Scope));
            Assert.Equal(2, updates.Select(update => update.OperationId).Distinct(StringComparer.Ordinal).Count());
            Assert.All(updates, update => Assert.Equal("alpine", update.Resource));
        }

        [Fact]
        public async Task Apply_fails_before_dependent_start_when_health_is_unhealthy()
        {
            var project = Project("""
                name: demo
                services:
                  database: { image: postgres }
                  app:
                    image: alpine
                    depends_on: { database: { condition: service_healthy } }
                """);
            var engine = new RecordingEngine { HealthStatus = "unhealthy" };

            var error = await Assert.ThrowsAsync<DockerConfigurationException>(
                () => new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken));

            Assert.Contains("database", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("start:demo-app-1", engine.Calls);
        }

        [Fact]
        public async Task Apply_wait_mode_propagates_nonzero_exit_with_service_identity()
        {
            var project = Project("""
                name: demo
                services: { app: { image: alpine } }
                """);
            var engine = new RecordingEngine { ExitCode = 17 };
            var executor = new DockerComposeExecutor(engine) { ExecutionOptions = new ComposeExecutionOptions { WaitForExit = true } };

            var error = await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken));

            Assert.Contains("app", error.Message, StringComparison.Ordinal);
            Assert.Contains("17", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        public async Task Local_daemon_lifecycle_fixture_converges_and_tears_down_owned_resources()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_INTEGRATION_TESTS=1 to run the local Docker Compose lifecycle fixture.");
            var projectName = $"composeit{Guid.NewGuid():N}";
            var project = Project($$"""
                name: {{projectName}}
                services:
                  database: { image: alpine:3.22, command: [sleep, "30"] }
                  app:
                    image: alpine:3.22
                    command: [sleep, "30"]
                    depends_on: [database]
                """);
            using var client = new DockerClientBuilder().Build();
            var executor = new DockerComposeExecutor(client);
            try
            {
                await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                Assert.Equal(2, (await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Count);
                await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                Assert.Equal(2, (await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Count);
            }
            finally
            {
                await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            }

            Assert.Empty(await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        [Trait(ComposeTestTraits.Platform, ComposeTestTraits.Linux)]
        public async Task Watch_sync_and_restart_e2e_updates_an_nginx_service()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_E2E_TESTS=1 to run the Compose watch NGINX fixture.");
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var source = Path.Combine(root, "site");
                Directory.CreateDirectory(source);
                var changed = Path.Combine(source, "watched.txt");
                await File.WriteAllTextAsync(changed, "watch-e2e", TestContext.Current.CancellationToken);
                var project = Project(
                    $$"""
                    name: composewatch{{Guid.NewGuid():N}}
                    services:
                      nginx:
                        image: nginx:1.27-alpine
                        develop:
                          watch:
                            - path: ./site
                              target: /usr/share/nginx/html
                              action: sync+restart
                    """,
                    Path.Combine(root, "compose.yaml"));
                using var client = new DockerClientBuilder().Build();
                var executor = new DockerComposeExecutor(client);
                try
                {
                    await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                    var item = Assert.Single(ComposeWatchPlanner.CreatePlan(project, "nginx", new ComposeWatchPolicy { ApprovedRoots = [root] }));
                    await ComposeWatchDispatcher.DispatchAsync(executor, project, new(item, changed, WatcherChangeTypes.Changed), cancellationToken: TestContext.Current.CancellationToken);
                    var output = new List<ComposeExecFrame>();
                    await foreach (var frame in executor.ExecAsync(project, "nginx", ["cat", "/usr/share/nginx/html/watched.txt"], cancellationToken: TestContext.Current.CancellationToken))
                        output.Add(frame);
                    Assert.Contains(output, frame => System.Text.Encoding.UTF8.GetString(frame.Frame.Payload.Span).Contains("watch-e2e", StringComparison.Ordinal));
                }
                finally
                {
                    await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        public async Task Common_services_e2e_exercise_compose_command_surface()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_E2E_TESTS=1 to run the common-services Compose E2E fixture.");
            var project = Project($$"""
                name: composee2e{{Guid.NewGuid():N}}
                services:
                  postgres:
                    image: postgres:17-alpine
                    environment: [POSTGRES_PASSWORD=postgres]
                  mysql:
                    image: mysql:9
                    environment: [MYSQL_ROOT_PASSWORD=mysql]
                  redis:
                    image: redis:7-alpine
                  nginx:
                    image: nginx:1.27-alpine
                    ports: ["127.0.0.1:0:80"]
                  traefik:
                    image: traefik:v3.2
                """);
            using var client = new DockerClientBuilder().Build();
            var executor = new DockerComposeExecutor(client);
            var committedRepository = $"neotales-compose-e2e-{Guid.NewGuid():N}";
            var committedImage = false;
            try
            {
                await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                Assert.Equal(5, (await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Count);
                var redisSelection = new ComposeServiceSelection(["redis"]);
                var scaled = Assert.Single(await executor.ScaleAsync(project, new Dictionary<string, int> { ["redis"] = 2 }, TestContext.Current.CancellationToken));
                Assert.Equal([$"{project.Name}-redis-2"], scaled.Created);
                Assert.Equal(2, (await executor.PsAsync(project, redisSelection, TestContext.Current.CancellationToken)).Count);
                var selectedRedisLogs = new List<ComposeLogFrame>();
                await foreach (var frame in executor.GetLogsAsync(project, redisSelection, new ContainerLogsParameters { StandardOutput = true, StandardError = true, Tail = 10 }, TestContext.Current.CancellationToken))
                    selectedRedisLogs.Add(frame);
                Assert.NotEmpty(selectedRedisLogs);
                Assert.All(selectedRedisLogs, frame => Assert.Equal("redis", frame.Service));
                await executor.ScaleAsync(project, new Dictionary<string, int> { ["redis"] = 1 }, TestContext.Current.CancellationToken);
                Assert.Single(await executor.PsAsync(project, redisSelection, TestContext.Current.CancellationToken));
                Assert.Equal(5, (await executor.ImagesAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Count);
                Assert.Equal(project.Name, Assert.Single(await DockerComposeExecutor.LsAsync(new DockerComposeEngine(client), TestContext.Current.CancellationToken)).Name);
                Assert.Equal(5, (await executor.TopAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Count);
                Assert.NotEmpty(await executor.PortAsync(project, "nginx", 80, cancellationToken: TestContext.Current.CancellationToken));

                var stats = new List<ComposeStatsFrame>();
                await foreach (var sample in executor.GetStatsAsync(
                project,
                selection: null,
                parameters: new ContainerStatsParameters { Stream = false, OneShot = true }, TestContext.Current.CancellationToken))
                    stats.Add(sample);
                Assert.Equal(5, stats.Count);

                var eventStart = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
                var eventEnd = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
                var events = new List<ComposeEvent>();
                await foreach (var value in executor.GetEventsAsync(project, new DockerEventsParameters { Since = eventStart, Until = eventEnd }, TestContext.Current.CancellationToken))
                    events.Add(value);
                Assert.NotEmpty(events);
                Assert.All(events, value => Assert.Equal(project.Name, value.Event.Actor.Attributes["com.docker.compose.project"]));

                var exec = new List<ComposeExecFrame>();
                await foreach (var frame in executor.ExecAsync(project, "redis", ["redis-cli", "PING"], cancellationToken: TestContext.Current.CancellationToken))
                    exec.Add(frame);
                Assert.Contains(exec, frame => System.Text.Encoding.UTF8.GetString(frame.Frame.Payload.Span).Contains("PONG", StringComparison.Ordinal));

                var logs = new List<ComposeLogFrame>();
                await foreach (var frame in executor.GetLogsAsync(
                project,
                selection: null,
                parameters: new ContainerLogsParameters { StandardOutput = true, StandardError = true, Tail = 10 }, TestContext.Current.CancellationToken))
                    logs.Add(frame);
                Assert.NotEmpty(logs);
                await executor.RestartAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await executor.PauseAsync(project, TestContext.Current.CancellationToken);
                await executor.UnpauseAsync(project, TestContext.Current.CancellationToken);
                await executor.StopAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await executor.StartAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await executor.KillAsync(project, "SIGTERM", TestContext.Current.CancellationToken);
                await executor.StartAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await using (var archive = await executor.CopyFromAsync(project, "nginx", "/etc/alpine-release", TestContext.Current.CancellationToken))
                    Assert.Equal(1, await archive.Stream.ReadAsync(new byte[1], TestContext.Current.CancellationToken));
                await using (var export = await executor.ExportAsync(project, "nginx", TestContext.Current.CancellationToken))
                    Assert.Equal(1, await export.ReadAsync(new byte[1], TestContext.Current.CancellationToken));
                var run = await executor.RunAsync(project, "nginx", new ComposeRunOptions { Command = ["nginx", "-t"] }, TestContext.Current.CancellationToken);
                Assert.Equal(0, run.ExitCode);
                var committed = await executor.CommitAsync(project, "nginx", new ImageCommitParameters { Repository = committedRepository, Tag = "latest" }, TestContext.Current.CancellationToken);
                committedImage = true;
                Assert.NotEmpty(committed.Id);
                Assert.NotEmpty((await client.Images.InspectImageAsync($"{committedRepository}:latest", TestContext.Current.CancellationToken)).Id);
            }
            finally
            {
                await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                if (committedImage)
                    await client.Images.DeleteImageAsync($"{committedRepository}:latest", new ImageDeleteParameters { Force = true }, TestContext.Current.CancellationToken);
            }

            Assert.Empty(await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        public async Task Compose_attachment_e2e_streams_an_owned_service()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_E2E_TESTS=1 to run the Compose attachment E2E fixture.");
            var project = Project($$"""
                name: composeattach{{Guid.NewGuid():N}}
                services:
                  app:
                    image: alpine:3.22
                    command: [sh, -c, "printf compose-attach-ok; sleep 5"]
                """);
            using var client = new DockerClientBuilder().Build();
            var executor = new DockerComposeExecutor(client);
            try
            {
                await executor.CreateAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await using var attached = await executor.AttachAsync(project, "app", cancellationToken: TestContext.Current.CancellationToken);
                await executor.StartAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                var output = new byte[128];
                var read = await attached.Stream.ReadOutputAsync(output, TestContext.Current.CancellationToken);
                Assert.Contains("compose-attach-ok", System.Text.Encoding.UTF8.GetString(output, 0, read.Count), StringComparison.Ordinal);
            }
            finally
            {
                await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            }

            Assert.Empty(await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        public async Task Isolated_registry_e2e_exercises_compose_image_and_artifact_transport()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_E2E_TESTS=1 to run the isolated registry Compose image-progress fixture.");
            using var client = new DockerClientBuilder().Build();
            string? registryContainer = null;
            string? image = null;
            try
            {
                await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "registry", Tag = "3" }, TestContext.Current.CancellationToken))
                {
                }

                await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
                {
                }

                var created = await client.Containers.CreateContainerAsync(
                    new CreateContainerParameters
                    {
                        Image = "registry:3",
                        ExposedPorts = new Dictionary<string, object> { ["5000/tcp"] = new() },
                        HostConfig = new ContainerHostConfig { PortBindings = new Dictionary<string, IReadOnlyList<ContainerPortBinding>> { ["5000/tcp"] = [new ContainerPortBinding { HostIp = "127.0.0.1", HostPort = "0" }] } },
                    },
                    TestContext.Current.CancellationToken);
                registryContainer = created.Id;
                await client.Containers.StartContainerAsync(registryContainer, cancellationToken: TestContext.Current.CancellationToken);
                var registry = await client.Containers.InspectContainerAsync(registryContainer, cancellationToken: TestContext.Current.CancellationToken);
                var port = registry.NetworkSettings.Ports["5000/tcp"]!.Single().HostPort!;
                var address = $"127.0.0.1:{port}";
                await WaitForRegistryAsync(address, TestContext.Current.CancellationToken);

                var artifact = ComposeOciArtifactBuilder.Create(Project("""
                    name: registryartifact
                    services: { app: { image: alpine:3.22 } }
                    """));
                using (var distribution = new OciDistributionClient(new Uri($"http://{address}")))
                {
                    await ComposeOciArtifactRegistry.PublishAsync(distribution, "neotales/compose", "latest", artifact, TestContext.Current.CancellationToken);
                    var pulledArtifact = await ComposeOciArtifactRegistry.PullAsync(distribution, "neotales/compose", "latest", TestContext.Current.CancellationToken, progress: null);
                    Assert.Equal(artifact.ManifestDigest, pulledArtifact.ManifestDigest);
                    Assert.Equal(artifact.Config, pulledArtifact.Config);

                    var config = "{}"u8.ToArray();
                    var layer = "index-layer"u8.ToArray();
                    var configDigest = await distribution.UploadBlobAsync("neotales/index-source", config, cancellationToken: TestContext.Current.CancellationToken);
                    var layerDigest = await distribution.UploadBlobAsync("neotales/index-source", layer, cancellationToken: TestContext.Current.CancellationToken);
                    var sourceManifest = System.Text.Encoding.UTF8.GetBytes($"{{\"schemaVersion\":2,\"mediaType\":\"{OciImageIndexBuilder.ImageManifestMediaType}\",\"config\":{{\"mediaType\":\"application/vnd.oci.image.config.v1+json\",\"digest\":\"{configDigest}\",\"size\":{config.Length}}},\"layers\":[{{\"mediaType\":\"application/vnd.oci.image.layer.v1.tar\",\"digest\":\"{layerDigest}\",\"size\":{layer.Length}}}]}}");
                    await distribution.PutManifestAsync("neotales/index-source", "source", sourceManifest, OciImageIndexBuilder.ImageManifestMediaType, TestContext.Current.CancellationToken);
                    var source = await distribution.GetManifestAsync("neotales/index-source", "source", [OciImageIndexBuilder.ImageManifestMediaType], TestContext.Current.CancellationToken);
                    var index = OciImageIndexBuilder.Create([
                        new(source.mediaType, source.digest, source.content.Length, new("linux", "amd64")),
                        new(source.mediaType, source.digest, source.content.Length, new("linux", "arm64")),
                    ]);
                    await distribution.PutManifestAsync("neotales/index", "latest", index.Manifest, OciImageIndexBuilder.MediaType, TestContext.Current.CancellationToken);
                    var pulledIndex = await distribution.GetManifestAsync("neotales/index", "latest", [OciImageIndexBuilder.MediaType], TestContext.Current.CancellationToken);
                    Assert.Equal(index.Manifest, pulledIndex.content);
                }

                image = $"{address}/neotales/progress:latest";
                await client.Images.TagImageAsync("alpine:3.22", new ImageTagParameters { Repository = $"{address}/neotales/progress", Tag = "latest", Force = true }, TestContext.Current.CancellationToken);
                await foreach (var _ in client.Images.PushImageAsync(image, new ImagePushParameters { Tag = "latest" }, TestContext.Current.CancellationToken))
                {
                }

                var project = Project($$"""
                    name: registryprogress{{Guid.NewGuid():N}}
                    services:
                      app: { image: "{{image}}" }
                    """);
                var executor = new DockerComposeExecutor(client);
                var pulled = new List<DockerProgressUpdate>();
                await foreach (var update in executor.PullProgressAsync(project, TestContext.Current.CancellationToken))
                    pulled.Add(update);
                var pushed = new List<DockerProgressUpdate>();
                await foreach (var update in executor.PushProgressAsync(project, new ImagePushParameters { Tag = "latest" }, TestContext.Current.CancellationToken))
                    pushed.Add(update);

                Assert.Contains(pulled, update => update.State == DockerProgressState.Completed && update.Scope == "app");
                Assert.Contains(pushed, update => update.State == DockerProgressState.Completed && update.Scope == "app");
                Assert.DoesNotContain(pulled.Concat(pushed), update => update.Error is not null);
            }
            finally
            {
                if (image is not null)
                    await client.Images.DeleteImageAsync(image, new ImageDeleteParameters { Force = true }, TestContext.Current.CancellationToken);
                if (registryContainer is not null)
                    await client.Containers.RemoveContainerAsync(registryContainer, new ContainerRemoveParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        private static async Task WaitForRegistryAsync(string address, CancellationToken cancellationToken)
        {
            using var http = new HttpClient();
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    using var response = await http.GetAsync($"http://{address}/v2/", cancellationToken);
                    if (response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                        return;
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }

            throw new TimeoutException($"Isolated registry '{address}' did not become ready.");
        }

        private static TaskCompletionSource NewSignal()
        {
            return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private static async IAsyncEnumerable<ContainerLogFrame> BlockedLogs(
            TaskCompletionSource started,
            TaskCompletionSource cancelled,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled.TrySetResult();
                throw;
            }

            yield break;
        }

        private static async IAsyncEnumerable<ContainerLogFrame> CompletedLogs(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return new ContainerLogFrame
            {
                Stream = ContainerLogSource.StandardOutput,
                Payload = System.Text.Encoding.UTF8.GetBytes("ready\n"),
            };
        }

        private static async IAsyncEnumerable<ContainerLogFrame> LogsAfterSignal(
            TaskCompletionSource signal,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await signal.Task.WaitAsync(cancellationToken);
            yield return new ContainerLogFrame();
        }

        private static async IAsyncEnumerable<ContainerLogFrame> SignalingLogs(
            TaskCompletionSource signal,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            signal.TrySetResult();
            await Task.CompletedTask;
            yield return new ContainerLogFrame();
        }

        private static async IAsyncEnumerable<ContainerStatsResponse> BlockedStats(
            TaskCompletionSource started,
            TaskCompletionSource cancelled,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled.TrySetResult();
                throw;
            }

            yield break;
        }

        private static async IAsyncEnumerable<ContainerStatsResponse> CompletedStats(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return new ContainerStatsResponse();
        }

        private static async IAsyncEnumerable<ContainerStatsResponse> StatsAfterSignal(
            TaskCompletionSource signal,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await signal.Task.WaitAsync(cancellationToken);
            yield return new ContainerStatsResponse();
        }

        private static async IAsyncEnumerable<ContainerStatsResponse> SignalingStats(
            TaskCompletionSource signal,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            signal.TrySetResult();
            await Task.CompletedTask;
            yield return new ContainerStatsResponse();
        }

        private static ComposeProject Project(string yaml, string filePath = "compose.yaml")
            => ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(yaml, filePath)]));

        private sealed class CallbackProgress<T> : IProgress<T>
        {
            private readonly Action<T> callback;

            internal CallbackProgress(Action<T> callback)
            {
                this.callback = callback;
            }

            public void Report(T value)
                => this.callback(value);
        }

        private sealed class RecordingEngine : IComposeDockerEngine
        {
            public List<string> Calls { get; } = [];

            public List<string> Creates { get; } = [];

            public List<CreateContainerParameters> Created { get; } = [];

            public List<string> NetworksCreated { get; } = [];

            public List<string> VolumesCreated { get; } = [];

            public List<ContainerListResponse> Containers { get; } = [];

            public List<ContainersListParameters> ContainerListParameters { get; } = [];

            public List<NetworkResponse> Networks { get; } = [];

            public List<VolumeResponse> Volumes { get; } = [];

            public CancellationTokenSource? CancelAfterNetwork
            {
                get; set;
            }

            public string HealthStatus { get; init; } = "healthy";

            public long ExitCode
            {
                get; init;
            }

            public long ExecExitCode
            {
                get; init;
            }

            public string? PullError
            {
                get; init;
            }

            public DockerEventsParameters? EventParameters
            {
                get; private set;
            }

            public Dictionary<string, ImageInspectResponse> Images { get; } = new(StringComparer.Ordinal);

            public Func<string, CancellationToken, IAsyncEnumerable<ContainerLogFrame>>? LogStreams
            {
                get;
                set;
            }

            public Func<string, CancellationToken, IAsyncEnumerable<ContainerStatsResponse>>? StatsStreams
            {
                get;
                set;
            }

            public Task PullAsync(string image, CancellationToken token)
            {
                this.Calls.Add($"pull:{image}");
                return Task.CompletedTask;
            }

            public Task<ImageInspectResponse?> TryInspectImageAsync(string image, CancellationToken token)
                =>
                Task.FromResult(
                    this.Images.TryGetValue(image, out var inspect) ? inspect : null);

            public async IAsyncEnumerable<ImagePullResponse> PullWithProgressAsync(
                string image,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                await Task.CompletedTask;
                yield return new ImagePullResponse { Status = image };
                if (this.PullError is not null)
                    yield return new ImagePullResponse { Error = this.PullError };
            }

            public async IAsyncEnumerable<ImagePullResponse> PushAsync(
                string image,
                ImagePushParameters? parameters,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                await Task.CompletedTask;
                yield return new ImagePullResponse { Status = image };
            }

            public Task<ImageCommitResponse> CommitContainerAsync(ImageCommitParameters parameters, CancellationToken token)
            {
                this.Calls.Add($"commit:{parameters.Container}");
                return Task.FromResult(new ImageCommitResponse());
            }

            public Task<IList<ContainerListResponse>> ListContainersAsync(CancellationToken token)
                => Task.FromResult<IList<ContainerListResponse>>(this.Containers);

            public Task<IList<ContainerListResponse>> ListContainersAsync(
                ContainersListParameters parameters,
                CancellationToken token)
            {
                this.ContainerListParameters.Add(parameters);
                return Task.FromResult<IList<ContainerListResponse>>(this.Containers);
            }

            public Task<ContainerInspectResponse> InspectContainerAsync(string name, CancellationToken token)
                => Task.FromResult(new ContainerInspectResponse { State = new ContainerStateResponse { Running = true, Health = new ContainerHealthResponse { Status = this.HealthStatus } }, NetworkSettings = new ContainerNetworkSettingsResponse { Ports = new Dictionary<string, IReadOnlyList<ContainerPortBinding>?> { ["80/tcp"] = [new ContainerPortBinding { HostPort = "8080" }] } } });

            public Task<DockerAttachment> AttachContainerAsync(string name, ContainerAttachParameters parameters, CancellationToken token)
            {
                this.Calls.Add($"attach:{name}");
                return Task.FromResult(new DockerAttachment(Stream.Null, false));
            }

            public Task<ContainerProcessesResponse> ListProcessesAsync(string name, ContainerProcessesParameters? parameters, CancellationToken token)
                => Task.FromResult(new ContainerProcessesResponse { Titles = ["PID"], Processes = [["1"]] });

            public IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(
                string name,
                ContainerLogsParameters parameters,
                CancellationToken token)
                => this.LogStreams?.Invoke(name, token) ?? DefaultLogs(name, token);

            public IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(
                string name,
                ContainerStatsParameters? parameters,
                CancellationToken token)
                => this.StatsStreams?.Invoke(name, token) ?? DefaultStats(token);

            public async IAsyncEnumerable<DockerEventResponse> GetEventsAsync(
                DockerEventsParameters? parameters,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                this.EventParameters = parameters;
                await Task.CompletedTask;
                yield return new DockerEventResponse { Actor = new DockerEventActor { Attributes = new Dictionary<string, string> { ["com.docker.compose.project"] = "demo", ["com.docker.compose.service"] = "app" } } };
            }

            public Task<ContainerWaitResponse> WaitContainerAsync(string name, CancellationToken token)
                => Task.FromResult(new ContainerWaitResponse { StatusCode = this.ExitCode });

            public Task<IList<NetworkResponse>> ListNetworksAsync(CancellationToken token)
                => Task.FromResult<IList<NetworkResponse>>(this.Networks);

            public Task<VolumeListResponse> ListVolumesAsync(CancellationToken token)
                => Task.FromResult(new VolumeListResponse { Volumes = this.Volumes });

            public Task CreateNetworkAsync(NetworkCreateParameters value, CancellationToken token)
            {
                this.NetworksCreated.Add(value.Name);
                this.Networks.Add(new NetworkResponse { Name = value.Name, Labels = value.Labels });
                this.CancelAfterNetwork?.Cancel();
                return Task.CompletedTask;
            }

            public Task CreateVolumeAsync(VolumeCreateParameters value, CancellationToken token)
            {
                this.VolumesCreated.Add(value.Name!);
                this.Volumes.Add(new VolumeResponse { Name = value.Name!, Labels = value.Labels });
                return Task.CompletedTask;
            }

            public Task CreateContainerAsync(CreateContainerParameters value, CancellationToken token)
            {
                this.Creates.Add(value.Name!);
                this.Created.Add(value);
                this.Containers.Add(new ContainerListResponse
                {
                    Names = [$"/{value.Name}"],
                    Labels = value.Labels!,
                    Image = value.Image,
                });
                return Task.CompletedTask;
            }

            public Task ConnectNetworkAsync(string network, string container, IReadOnlyList<string> aliases, CancellationToken token)
            {
                this.Calls.Add($"connect:{network}:{container}");
                return Task.CompletedTask;
            }

            public Task StartContainerAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"start:{name}");
                return Task.CompletedTask;
            }

            public Task StopContainerAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"stop:{name}");
                return Task.CompletedTask;
            }

            public Task RestartContainerAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"restart:{name}");
                return Task.CompletedTask;
            }

            public Task KillContainerAsync(string name, string? signal, CancellationToken token)
            {
                this.Calls.Add($"kill:{name}:{signal}");
                return Task.CompletedTask;
            }

            public Task PauseContainerAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"pause:{name}");
                return Task.CompletedTask;
            }

            public Task UnpauseContainerAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"unpause:{name}");
                return Task.CompletedTask;
            }

            public Task<ExecCreateResponse> CreateExecAsync(string container, ExecCreateParameters value, CancellationToken token)
            {
                this.Calls.Add($"exec-create:{container}:{string.Join(' ', value.Command)}");
                return Task.FromResult(new ExecCreateResponse { Id = "exec-id" });
            }

            public Task<ExecInspectResponse> InspectExecAsync(string id, CancellationToken token)
            {
                this.Calls.Add($"exec-inspect:{id}");
                return Task.FromResult(new ExecInspectResponse { Id = id, ExitCode = this.ExecExitCode });
            }

            public async IAsyncEnumerable<ContainerLogFrame> StartExecAsync(
                string id,
                ExecStartParameters value,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                await Task.CompletedTask;
                yield return new ContainerLogFrame { Stream = ContainerLogSource.StandardOutput, Payload = System.Text.Encoding.UTF8.GetBytes("ok\n") };
            }

            public Task<ContainerArchiveResponse> GetArchiveAsync(string container, ContainerArchiveParameters value, CancellationToken token)
            {
                this.Calls.Add($"copy-from:{container}:{value.Path}");
                return Task.FromResult(new ContainerArchiveResponse { Stream = new MemoryStream([1, 2, 3]) });
            }

            public Task ExtractArchiveAsync(
                string container,
                ContainerArchiveExtractParameters value,
                Stream archive,
                CancellationToken token)
            {
                this.Calls.Add($"copy-to:{container}:{value.Path}");
                return Task.CompletedTask;
            }

            public Task<Stream> ExportContainerAsync(string container, CancellationToken token)
            {
                this.Calls.Add($"export:{container}");
                return Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
            }

            public Task RemoveContainerAsync(string name, ContainerRemoveParameters parameters, CancellationToken token)
            {
                this.Calls.Add($"remove:{name}");
                this.Containers.RemoveAll(value => value.Names.Contains($"/{name}"));
                return Task.CompletedTask;
            }

            public Task RemoveNetworkAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"remove-network:{name}");
                this.Networks.RemoveAll(value => value.Name == name);
                return Task.CompletedTask;
            }

            public Task RemoveVolumeAsync(string name, CancellationToken token)
            {
                this.Calls.Add($"remove-volume:{name}");
                this.Volumes.RemoveAll(value => value.Name == name);
                return Task.CompletedTask;
            }

            private static async IAsyncEnumerable<ContainerLogFrame> DefaultLogs(
                string name,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                await Task.CompletedTask;
                yield return new ContainerLogFrame
                {
                    Stream = ContainerLogSource.StandardOutput,
                    Payload = System.Text.Encoding.UTF8.GetBytes(name),
                };
            }

            private static async IAsyncEnumerable<ContainerStatsResponse> DefaultStats(
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                await Task.CompletedTask;
                yield return new ContainerStatsResponse();
            }
        }
    }
}
