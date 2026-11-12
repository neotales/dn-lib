using System.Diagnostics;
using System.Formats.Tar;
using System.Text.Json;
using System.Threading.Channels;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeProjectTests
    {
        [Fact]
        public void Resolve_normalizes_supported_develop_watch_rules()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  app:
                    image: example/app
                    develop:
                      watch:
                        - path: ./src
                          target: /app/src
                          action: sync+restart
                          ignore: [bin, obj]
                          initial_sync: true
                        - path: ./Dockerfile
                          action: rebuild
                        - path: ./settings.json
                          action: restart
                """)]));

            var rules = project.Services["app"].DevelopWatch;
            Assert.Empty(project.Diagnostics);
            Assert.Collection(
                rules,
                rule =>
                {
                    Assert.Equal("./src", rule.Path);
                    Assert.Equal("/app/src", rule.Target);
                    Assert.Equal(ComposeWatchAction.SyncAndRestart, rule.Action);
                    Assert.Equal(["bin", "obj"], rule.Ignore);
                    Assert.True(rule.InitialSync);
                },
                rule => Assert.Equal(ComposeWatchAction.Rebuild, rule.Action),
                rule => Assert.Equal(ComposeWatchAction.Restart, rule.Action));
        }

        [Fact]
        public void Resolve_reports_invalid_develop_watch_rules_with_source_diagnostics()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(
                """
                services:
                  app:
                    image: example/app
                    develop:
                      watch:
                        - path: ./src
                          action: sync
                        - path: ./src
                          action: unsupported
                """,
                "watch.yaml")]));

            Assert.Equal(["CP3032", "CP3031"], project.Diagnostics.Select(diagnostic => diagnostic.Code));
            Assert.All(project.Diagnostics, diagnostic => Assert.Equal("watch.yaml", diagnostic.Span.FilePath));
        }

        [Fact]
        public void Watch_plan_requires_an_approved_non_symlink_source_and_safe_target()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var source = Path.Combine(root, "src");
                Directory.CreateDirectory(source);
                var compose = Path.Combine(root, "compose.yaml");
                var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(
                    """
                    services:
                      app:
                        image: example/app
                        develop:
                          watch:
                            - path: ./src
                              target: /app/src
                              action: sync
                              ignore: [bin, obj]
                    """,
                    compose)]));

                var plan = ComposeWatchPlanner.CreatePlan(project, "app", new ComposeWatchPolicy { ApprovedRoots = [root] });

                var item = Assert.Single(plan);
                Assert.Equal(Path.GetFullPath(source), item.SourcePath);
                Assert.Equal("/app/src", item.TargetPath);
                Assert.Throws<DockerConfigurationException>(() => ComposeWatchPlanner.CreatePlan(project, "app", new ComposeWatchPolicy()));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Watch_session_emits_source_changes_and_stops_when_disposed()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var source = Path.Combine(root, "src");
                Directory.CreateDirectory(source);
                var compose = Path.Combine(root, "compose.yaml");
                var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(
                    """
                    services:
                      app:
                        image: example/app
                        develop:
                          watch:
                            - path: ./src
                              target: /app/src
                              action: sync
                    """,
                    compose)]));
                var plan = ComposeWatchPlanner.CreatePlan(project, "app", new ComposeWatchPolicy { ApprovedRoots = [root] });
                await using var session = ComposeWatchSession.Start(plan);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await using var enumerator = session
                    .GetChangesAsync(timeout.Token)
                    .GetAsyncEnumerator(timeout.Token);

                await File.WriteAllTextAsync(Path.Combine(source, "changed.txt"), "changed", timeout.Token);

                Assert.True(await enumerator.MoveNextAsync());
                Assert.Equal("app", enumerator.Current.Item.Service);
                Assert.EndsWith("changed.txt", enumerator.Current.FullPath, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Watch_debouncer_coalesces_save_bursts_by_service_and_path()
        {
            var item = new ComposeWatchPlanItem("app", "/src", "/app", ComposeWatchAction.Sync, [], false, new("compose.yaml", 1, 1, 1, 1));
            var source = Channel.CreateUnbounded<ComposeWatchChange>();
            var token = TestContext.Current.CancellationToken;
            await source.Writer.WriteAsync(new(item, "/src/app.cs", WatcherChangeTypes.Changed), token);
            await source.Writer.WriteAsync(new(item, "/src/app.cs", WatcherChangeTypes.Created), token);
            await source.Writer.WriteAsync(new(item, "/src/other.cs", WatcherChangeTypes.Changed), token);
            source.Writer.Complete();
            var batches = new List<IReadOnlyList<ComposeWatchChange>>();

            await foreach (var batch in ComposeWatchDebouncer.CoalesceAsync(source.Reader.ReadAllAsync(token), TimeSpan.FromMilliseconds(25), token))
            {
                batches.Add(batch);
            }

            var result = Assert.Single(batches);
            Assert.Equal(2, result.Count);
            Assert.Equal(WatcherChangeTypes.Created, result.Single(change => change.FullPath.EndsWith("app.cs", StringComparison.Ordinal)).ChangeType);
        }

        [Fact]
        public async Task Watch_sync_archive_contains_only_the_changed_relative_file()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            var source = Path.Combine(root, "src");
            Directory.CreateDirectory(Path.Combine(source, "nested"));
            try
            {
                var changed = Path.Combine(source, "nested", "app.txt");
                await File.WriteAllTextAsync(changed, "watch-content", TestContext.Current.CancellationToken);
                var item = new ComposeWatchPlanItem("app", source, "/app", ComposeWatchAction.Sync, [], false, new("compose.yaml", 1, 1, 1, 1));
                using var archive = ComposeWatchArchive.CreateSyncArchive(new(item, changed, WatcherChangeTypes.Changed));
                using var reader = new TarReader(archive);
                var entry = reader.GetNextEntry();

                Assert.NotNull(entry);
                Assert.Equal("nested/app.txt", entry.Name);
                using var content = new StreamReader(entry.DataStream!);
                Assert.Equal("watch-content", await content.ReadToEndAsync(TestContext.Current.CancellationToken));
                Assert.Null(reader.GetNextEntry());
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Watch_sync_archive_rejects_a_file_below_a_nested_symlink()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var source = Path.Combine(root, "src");
                var outside = Path.Combine(root, "outside");
                Directory.CreateDirectory(source);
                Directory.CreateDirectory(outside);
                var file = Path.Combine(outside, "outside.txt");
                await File.WriteAllTextAsync(file, "outside", TestContext.Current.CancellationToken);
                Directory.CreateSymbolicLink(Path.Combine(source, "linked"), outside);
                var item = new ComposeWatchPlanItem("app", source, "/app", ComposeWatchAction.Sync, [], false, new("compose.yaml", 1, 1, 1, 1));

                Assert.Throws<DockerConfigurationException>(() => ComposeWatchArchive.CreateSyncArchive(new(item, Path.Combine(source, "linked", "outside.txt"), WatcherChangeTypes.Changed)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void Resolve_normalizes_forms_selects_profiles_and_orders_dependencies()
        {
            var document = ComposeDocument.Parse("""
                version: "3.9"
                name: sample
                x-team: platform
                services:
                  api:
                    image: example/api
                    environment: [LOG_LEVEL=info, EMPTY]
                    ports: ["127.0.0.1:8080:80/tcp", { target: 443, published: "8443" }]
                    volumes: [data:/var/lib/api:ro, ./config:/etc/api]
                    depends_on:
                      database:
                        condition: service_healthy
                    networks:
                      backend:
                        aliases: [api.internal]
                    configs: [app-config]
                    secrets:
                      - source: password
                        target: /run/password
                  database:
                    image: postgres
                  debug:
                    image: busybox
                    profiles: [debug]
                networks:
                  backend: {}
                volumes:
                  data: {}
                configs:
                  app-config: {}
                secrets:
                  password: {}
                """);

            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document]));
            var api = project.Services["api"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal("sample", project.Name);
            Assert.True(project.Extensions.ContainsKey("x-team"));
            Assert.DoesNotContain("debug", project.Services.Keys);
            Assert.Equal(["database", "api"], project.DependencyOrder);
            Assert.Equal("info", api.Environment["LOG_LEVEL"]);
            Assert.Null(api.Environment["EMPTY"]);
            Assert.Collection(
                api.Ports,
                port =>
                {
                    Assert.Equal(80, port.Target);
                    Assert.Equal(8080, port.Published);
                    Assert.Equal("127.0.0.1", port.HostIp);
                },
                port =>
                {
                    Assert.Equal(443, port.Target);
                    Assert.Equal(8443, port.Published);
                });
            Assert.Collection(
                api.Mounts,
                mount =>
                {
                    Assert.Equal(ComposeMountType.Volume, mount.Type);
                    Assert.True(mount.ReadOnly);
                },
                mount => Assert.Equal(ComposeMountType.Bind, mount.Type));
            Assert.Equal("service_healthy", api.DependsOn.Single().Condition);
            Assert.Equal("api.internal", api.Networks.Single().Aliases.Single());
        }

        [Theory]
        [InlineData(ComposeValidationMode.Default, ComposeDiagnosticSeverity.Warning, 2)]
        [InlineData(ComposeValidationMode.Strict, ComposeDiagnosticSeverity.Error, 2)]
        [InlineData(ComposeValidationMode.Loose, ComposeDiagnosticSeverity.Warning, 1)]
        public void Resolve_applies_validation_mode_to_unknown_and_unsupported_attributes(ComposeValidationMode mode, ComposeDiagnosticSeverity severity, int count)
        {
            var document = ComposeDocument.Parse("""
                version: "2"
                ignored: value
                services:
                  app:
                    image: alpine
                    provider:
                      type: external
                """);

            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document]), new ComposeResolveOptions { ValidationMode = mode });

            Assert.Equal(count, project.Diagnostics.Count);
            Assert.All(project.Diagnostics, diagnostic => Assert.Equal(severity, diagnostic.Severity));
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Path == "$.version");
        }

        [Fact]
        public void Resolve_preserves_strict_unknown_top_level_diagnostics_by_default_and_when_selected()
        {
            const string source = """
                custom: value
                services:
                  app:
                    image: alpine
                """;

            var defaultProject = Resolve(source);
            var strictProject = Resolve(
                source,
                new ComposeResolveOptions { ParseMode = ComposeParseMode.Strict });

            foreach (var project in new[] { defaultProject, strictProject })
            {
                var diagnostic = Assert.Single(project.Diagnostics);
                Assert.Equal("CP3023", diagnostic.Code);
                Assert.Equal(ComposeDiagnosticSeverity.Warning, diagnostic.Severity);
                Assert.Equal("$.custom", diagnostic.Path);
            }
        }

        [Fact]
        public void Resolve_ignore_preserves_nested_diagnostics_and_unsupported_known_keys()
        {
            var options = new ComposeResolveOptions { ParseMode = ComposeParseMode.Ignore };
            var resolved = ComposeResolver.Resolve(
                [ComposeDocument.Parse("""
                    x-owner: platform
                    custom: value
                    services:
                      app:
                        image: alpine
                        custom_nested: value
                        build:
                          context: .
                          additional_contexts:
                            source: example
                    """)],
                options);

            var project = ComposeProject.Resolve(resolved, options);
            var service = project.Services["app"];
            var rootKeys = resolved.Root.Entries.Select(entry => entry.Key.Value).ToArray();

            Assert.DoesNotContain("custom", rootKeys);
            Assert.Contains("x-owner", rootKeys);
            Assert.True(project.Extensions.ContainsKey("x-owner"));
            Assert.Equal("alpine", service.Image);
            Assert.Contains(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3023"
                    && diagnostic.Path == "$.services.app.custom_nested");
            Assert.DoesNotContain(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Path == "$.services.app.build.additional_contexts");
            Assert.DoesNotContain(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3023"
                    && diagnostic.Path == "$.custom");
        }

        [Fact]
        public void Resolve_sanitizes_a_project_name_derived_from_the_directory()
        {
            // A directory such as a temp folder can produce a name the spec rejects.
            var document = ComposeDocument.Parse(
                """
                services:
                  app:
                    image: alpine
                """,
                "ndocker-compose-ab12.tmp.yaml");

            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document]));

            Assert.Equal("ndocker-compose-ab12tmp", project.Name);
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Code == "CP3001");
        }

        [Fact]
        public void Resolve_reports_reference_and_project_name_errors_with_source_spans()
        {
            var document = ComposeDocument.Parse(
                """
                name: Bad.Name
                services:
                  app:
                    image: alpine
                    depends_on: [missing]
                    volumes: [missing:/data]
                """,
                "fixture.yaml");

            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document]));

            Assert.Equal(["CP3001", "CP3018", "CP3020"], project.Diagnostics.Select(diagnostic => diagnostic.Code));
            Assert.All(project.Diagnostics, diagnostic => Assert.Equal("fixture.yaml", diagnostic.Span.FilePath));
        }

        [Fact]
        public void Resolve_rejects_container_name_when_scale_requires_replicas()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  app:
                    image: alpine
                    container_name: fixed
                    scale: 2
                """)]));

            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3026");
        }

        [Fact]
        public void Resolve_keeps_deploy_diagnostic_for_local_mode_and_accepts_it_only_for_explicit_swarm_mode()
        {
            var document = ComposeDocument.Parse("""
                services:
                  app:
                    image: alpine
                    deploy: { replicas: 2, endpoint_mode: dnsrr }
                """);

            var local = ComposeProject.Resolve(ComposeResolver.Resolve([document]));
            var swarmOptions = new ComposeResolveOptions { EnableSwarmDeploy = true, ValidationMode = ComposeValidationMode.Strict };
            var swarm = ComposeProject.Resolve(ComposeResolver.Resolve([document], swarmOptions), swarmOptions);

            Assert.Contains(local.Diagnostics, diagnostic => diagnostic.Code == "CP3024" && diagnostic.Path.EndsWith("deploy", StringComparison.Ordinal));
            Assert.Empty(swarm.Diagnostics);
            Assert.Equal(2, swarm.Services["app"].Deploy!.Replicas);
            Assert.Equal("dnsrr", swarm.Services["app"].Deploy!.EndpointMode);
        }

        [Fact]
        public void Resolve_maps_vetted_update_policy_and_rejects_invalid_durations()
        {
            var valid = ComposeDocument.Parse("""
                services:
                  app:
                    image: alpine
                    deploy:
                      update_config: { delay: 1m30s, failure_action: continue }
                """);
            var invalid = ComposeDocument.Parse("""
                services:
                  app:
                    image: alpine
                    deploy:
                      update_config: { delay: tomorrow, failure_action: explode }
                """);
            var options = new ComposeResolveOptions
            {
                EnableSwarmDeploy = true,
                ValidationMode = ComposeValidationMode.Strict,
            };

            var mapped = ComposeProject.Resolve(ComposeResolver.Resolve([valid], options), options);
            var rejected = ComposeProject.Resolve(ComposeResolver.Resolve([invalid], options), options);

            Assert.Empty(mapped.Diagnostics);
            Assert.Equal(90_000_000_000, mapped.Services["app"].Deploy!.UpdateConfig!.DelayNanoseconds);
            Assert.Equal("continue", mapped.Services["app"].Deploy!.UpdateConfig!.FailureAction);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == "CP3042");
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == "CP3044");
        }

        [Fact]
        public void Resolve_loads_env_file_then_lets_environment_win()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-env-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                var env = Path.Combine(root, "app.env");
                var envText = """
                    # comment
                    FROM_FILE=file
                    SHARED=file
                    export EXPORTED=yes
                    """;
                File.WriteAllText(env, envText);
                var project = ComposeProject.Resolve(ComposeResolver.Resolve(
                    [ComposeDocument.Parse(
                        """
                        services:
                          app:
                            image: alpine
                            env_file: app.env
                            environment:
                              SHARED: compose
                        """,
                        Path.Combine(root, "compose.yaml"))]));

                Assert.Empty(project.Diagnostics);
                Assert.Equal(["app.env"], project.Services["app"].EnvFiles);
                Assert.Equal("file", project.Services["app"].Environment["FROM_FILE"]);
                Assert.Equal("yes", project.Services["app"].Environment["EXPORTED"]);
                Assert.Equal("compose", project.Services["app"].Environment["SHARED"]);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void Resolve_diagnoses_a_missing_required_env_file()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve(
                [ComposeDocument.Parse(
                    """
                    services:
                      app:
                        image: alpine
                        env_file: missing.env
                    """,
                    "compose.yaml")]));

            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3054");
        }

        [Fact]
        public void Resolve_skips_a_missing_optional_env_file()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve(
                [ComposeDocument.Parse(
                    """
                    services:
                      app:
                        image: alpine
                        env_file:
                          - path: missing.env
                            required: false
                    """,
                    "compose.yaml")]));

            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Code == "CP3054");
            Assert.Equal(["missing.env"], project.Services["app"].EnvFiles);
        }

        [Fact]
        public void Resolve_rejects_invalid_restart_and_healthcheck()
        {
            var restart = ComposeProject.Resolve(ComposeResolver.Resolve(
                [ComposeDocument.Parse("""
                    services:
                      app:
                        image: alpine
                        restart: sometimes
                    """)]));
            var health = ComposeProject.Resolve(ComposeResolver.Resolve(
                [ComposeDocument.Parse("""
                    services:
                      app:
                        image: alpine
                        healthcheck: true
                    """)]));

            Assert.Contains(restart.Diagnostics, diagnostic => diagnostic.Code == "CP3047");
            Assert.Contains(health.Diagnostics, diagnostic => diagnostic.Code == "CP3048");
        }

        [Fact]
        public void Parity_fixture_matches_cli_profile_and_dependency_selection()
        {
            var project = ResolveFixture(
                Path.Combine("parity", "compose.yaml"),
                new ComposeResolveOptions
                {
                    Profiles = new HashSet<string>(["test"], StringComparer.Ordinal),
                });

            Assert.Empty(project.Diagnostics);
            Assert.Equal("parityfixture", project.Name);
            Assert.Equal(["database", "app"], project.DependencyOrder);
            Assert.Equal("info", project.Services["app"].Environment["LOG_LEVEL"]);
            Assert.Equal("service_started", project.Services["app"].DependsOn.Single().Condition);
        }

        [Fact]
        public void Parity_ports_fixture_matches_checked_in_cli_config_subset()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "ports.yaml");
            var goldenPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "ports.cli.json");
            var project = ResolveFixture(Path.Combine("parity", "ports.yaml"));
            using var cli = JsonDocument.Parse(File.ReadAllText(goldenPath));
            var web = cli.RootElement.GetProperty("services").GetProperty("web");

            Assert.Empty(project.Diagnostics);
            AssertCliConfigSubset(project, cli.RootElement);
            Assert.Equal(
                project.Services["web"].Environment["LOG_LEVEL"],
                web.GetProperty("environment").GetProperty("LOG_LEVEL").GetString());
            Assert.Equal(
                project.Services["web"].Environment["TOKEN"],
                web.GetProperty("environment").GetProperty("TOKEN").GetString());
            Assert.Equal("$5", project.Services["web"].Environment["PRICE"]);
            Assert.Equal("$$5", web.GetProperty("environment").GetProperty("PRICE").GetString());
            Assert.Equal("data", project.Volumes["data"].Name);
            Assert.Equal(
                "parityports_data",
                cli.RootElement.GetProperty("volumes").GetProperty("data")
                    .GetProperty("name")
                    .GetString());
            Assert.Equal(file, project.Services["web"].Span.FilePath);
        }

        [Fact]
        public void Conformance_fixture_normalizes_the_supported_compose_surface()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "conformance", "compose.yaml");
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(File.ReadAllText(file), file)]));
            var app = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal("conformancefixture", project.Name);
            Assert.True(project.Extensions.ContainsKey("x-owner"));
            Assert.Equal(["database", "app"], project.DependencyOrder);
            Assert.Equal(["serve", "--port", "8080"], app.Command);
            Assert.Equal(string.Empty, app.Environment["EMPTY"]);
            Assert.Equal("127.0.0.1", app.Ports[0].HostIp);
            Assert.True(app.Mounts.Single().ReadOnly);
            Assert.Equal("service_healthy", app.DependsOn.Single().Condition);
            Assert.Equal("app.example", app.Networks.Single().Aliases.Single());
            Assert.Equal("/etc/app/config.yaml", app.Configs.Single().Target);
            Assert.Equal("/run/secrets/application", app.Secrets.Single().Target);
            Assert.Equal("app", app.Labels["org.example.component"]);
            Assert.Equal("conformance-backend", project.Networks["backend"].Name);
            Assert.Equal("conformance-data", project.Volumes["data"].Name);
        }

        [Fact]
        public void Resolve_explicit_service_target_includes_required_dependency_closure()
        {
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  database: { image: postgres }
                  app:
                    image: alpine
                    depends_on: [database]
                  worker: { image: alpine }
                """)]),
                new ComposeResolveOptions { Services = new HashSet<string>(["app"], StringComparer.Ordinal) });

            Assert.Equal(["database", "app"], project.DependencyOrder);
            Assert.DoesNotContain("worker", project.Services.Keys);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_matches_the_profile_fixture_subset()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "compose.yaml", ["--profile", "test"]);
            var project = ResolveFixture(
                Path.Combine("parity", "compose.yaml"),
                new ComposeResolveOptions
                {
                    Profiles = new HashSet<string>(["test"], StringComparer.Ordinal),
                });
            var services = cli.RootElement.GetProperty("services");
            var app = services.GetProperty("app");

            AssertCliConfigSubset(project, cli.RootElement);
            Assert.Equal(
                project.Services["app"].DependsOn.Single().Condition,
                app.GetProperty("depends_on")
                    .GetProperty("database")
                    .GetProperty("condition")
                    .GetString());
            Assert.Equal(
                project.Services["app"].Environment["LOG_LEVEL"],
                app.GetProperty("environment").GetProperty("LOG_LEVEL").GetString());
            Assert.True(cli.RootElement.GetProperty("networks").TryGetProperty("default", out _));
            Assert.DoesNotContain("default", project.Networks.Keys);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_matches_the_conformance_fixture_subset()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("conformance"), "compose.yaml");
            var project = ResolveFixture(Path.Combine("conformance", "compose.yaml"));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");

            AssertCliConfigSubset(project, cli.RootElement);
            Assert.Equal(
                project.Services["app"].Ports[0].HostIp,
                app.GetProperty("ports")[0].GetProperty("host_ip").GetString());
            Assert.Equal("8080", app.GetProperty("ports")[0].GetProperty("published").GetString());
            Assert.Equal(8080, project.Services["app"].Ports[0].Published);
            Assert.Equal("ingress", app.GetProperty("ports")[0].GetProperty("mode").GetString());
            Assert.Equal(
                project.Services["app"].Mounts.Single().Target,
                app.GetProperty("volumes")[0].GetProperty("target").GetString());
            Assert.NotEqual(
                project.Services["app"].Mounts.Single().Source,
                app.GetProperty("volumes")[0].GetProperty("source").GetString());
            Assert.Equal(
                project.Services["app"].Configs.Single().Target,
                app.GetProperty("configs")[0].GetProperty("target").GetString());
            Assert.Equal(
                project.Services["app"].Secrets.Single().Target,
                app.GetProperty("secrets")[0].GetProperty("target").GetString());
            Assert.Equal(
                project.Networks["backend"].Name,
                cli.RootElement.GetProperty("networks")
                    .GetProperty("backend")
                    .GetProperty("name")
                    .GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_matches_the_ports_fixture_subset()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "ports.yaml");
            var project = ResolveFixture(Path.Combine("parity", "ports.yaml"));
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "ports.cli.json")));

            AssertCliConfigSubset(project, cli.RootElement);
            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("web")
                    .GetProperty("environment")
                    .GetProperty("PRICE")
                    .GetString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("web")
                    .GetProperty("environment")
                    .GetProperty("PRICE")
                    .GetString());
            Assert.Equal(
                "parityports_frontend",
                cli.RootElement.GetProperty("networks")
                    .GetProperty("frontend")
                    .GetProperty("name")
                    .GetString());
            Assert.Equal("frontend", project.Networks["frontend"].Name);
        }

        [Fact]
        public void Parity_unsupported_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(
                Path.Combine("parity", "unsupported.yaml"));
            var goldenPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "unsupported.cli.json");
            using var cli = JsonDocument.Parse(File.ReadAllText(goldenPath));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Equal("parityunsupported", project.Name);
            Assert.Empty(project.Diagnostics);
            Assert.Equal(service.Image, app.GetProperty("image").GetString());
            Assert.Equal(
                service.Command,
                app.GetProperty("command")
                    .EnumerateArray()
                    .Select(item => item.GetString() ?? string.Empty)
                    .ToArray());
            Assert.Equal("/work", service.WorkingDirectory);
            Assert.Equal("1000:1000", service.User);
            Assert.Equal("unless-stopped", service.Restart?.Name);
            Assert.Equal(["1.1.1.1"], service.Dns);
            Assert.Equal(["CMD", "true"], service.Healthcheck?.Test);
            Assert.Equal(2, service.Healthcheck?.Retries);
            Assert.Equal(5_000_000_000, service.Healthcheck?.IntervalNanoseconds);
            Assert.Equal(1_000_000_000, service.Healthcheck?.TimeoutNanoseconds);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_unsupported_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "unsupported.yaml");
            var project = ResolveFixture(
                Path.Combine("parity", "unsupported.yaml"));
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "unsupported.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal("unless-stopped", app.GetProperty("restart").GetString());
            Assert.Equal("/work", app.GetProperty("working_dir").GetString());
            Assert.Equal("1000:1000", app.GetProperty("user").GetString());
            Assert.Equal("1.1.1.1", app.GetProperty("dns")[0].GetString());
            Assert.Equal("CMD", app.GetProperty("healthcheck").GetProperty("test")[0].GetString());
            Assert.Empty(project.Diagnostics);
            Assert.Equal("/work", project.Services["app"].WorkingDirectory);
            Assert.Equal("unless-stopped", project.Services["app"].Restart?.Name);
        }

        [Fact]
        public void Parity_envfile_fixture_merges_like_cli_config()
        {
            var heldEnvFixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "app.env");
            if (!File.Exists(heldEnvFixture))
            {
                Assert.Skip("The parity app.env fixture is held; this test needs that file to run.");
            }

            var project = ResolveFixture(Path.Combine("parity", "envfile.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "envfile.cli.json")));
            var environment = cli.RootElement
                .GetProperty("services")
                .GetProperty("app")
                .GetProperty("environment");

            Assert.Empty(project.Diagnostics);
            Assert.Equal(["app.env", "missing.env"], project.Services["app"].EnvFiles);
            Assert.False(cli.RootElement.GetProperty("services").GetProperty("app").TryGetProperty("env_file", out _));
            Assert.Equal(
                environment.GetProperty("FROM_FILE").GetString(),
                project.Services["app"].Environment["FROM_FILE"]);
            Assert.Equal(
                environment.GetProperty("EXPORTED").GetString(),
                project.Services["app"].Environment["EXPORTED"]);
            Assert.Equal(
                environment.GetProperty("SHARED").GetString(),
                project.Services["app"].Environment["SHARED"]);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_matches_the_envfile_fixture_subset()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "envfile.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "envfile.cli.json")));
            var project = ResolveFixture(Path.Combine("parity", "envfile.yaml"));

            AssertCliConfigSubset(project, cli.RootElement);
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("environment")
                    .GetProperty("SHARED")
                    .GetString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("environment")
                    .GetProperty("SHARED")
                    .GetString());
            Assert.False(
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .TryGetProperty("env_file", out _));
        }

        [Fact]
        public void Parity_leftovers_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "leftovers.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "leftovers.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Equal("parityleftovers", project.Name);
            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("hostname").GetString(), service.Hostname);
            Assert.Equal(["db:198.51.100.2"], service.ExtraHosts);
            Assert.Equal("db=198.51.100.2", app.GetProperty("extra_hosts")[0].GetString());
            Assert.Equal(["8080"], service.Expose);
            Assert.True(service.Tty);
            Assert.True(service.StdinOpen);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_leftover_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "leftovers.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "leftovers.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "app.host",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("hostname")
                    .GetString());
            Assert.Equal(
                "db=198.51.100.2",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("extra_hosts")[0]
                    .GetString());
        }

        [Fact]
        public void Parity_hostconfig_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "hostconfig.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "hostconfig.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(["NET_ADMIN"], service.CapAdd);
            Assert.Equal(["MKNOD"], service.CapDrop);
            Assert.True(service.ReadOnly);
            Assert.True(service.Init);
            Assert.Equal(67_108_864, service.ShmSize);
            Assert.Equal("67108864", app.GetProperty("shm_size").GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_hostconfig_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "hostconfig.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "hostconfig.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "NET_ADMIN",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("cap_add")[0]
                    .GetString());
            Assert.Equal(
                "67108864",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("shm_size")
                    .GetString());
        }

        [Fact]
        public void Resolve_diagnoses_invalid_shm_size()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve(
                [ComposeDocument.Parse("""
                    services:
                      app:
                        image: alpine
                        shm_size: huge
                    """)]));

            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3057");
        }

        [Fact]
        public void Parity_limits_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "limits.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "limits.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("stop_signal").GetString(), service.StopSignal);
            Assert.Equal(10_000_000_000, service.StopGracePeriodNanoseconds);
            Assert.Equal(string.Empty, service.Tmpfs["/run"]);
            Assert.Equal("size=64m", service.Tmpfs["/tmp"]);
            Assert.Equal(1024, service.Ulimits.Single(limit => limit.Name == "nofile").Soft);
            Assert.Equal(2048, service.Ulimits.Single(limit => limit.Name == "nofile").Hard);
            Assert.Equal(65535, service.Ulimits.Single(limit => limit.Name == "nproc").Soft);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_limits_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "limits.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "limits.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "10s",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("stop_grace_period")
                    .GetString());
            Assert.Equal(
                65535,
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("ulimits")
                    .GetProperty("nproc")
                    .GetInt32());
        }

        [Fact]
        public void Parity_isolation_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "isolation.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "isolation.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(["1000", "audio"], service.GroupAdd);
            Assert.Equal("1024", service.Sysctls["net.core.somaxconn"]);
            Assert.Equal(["no-new-privileges:true"], service.SecurityOpt);
            Assert.Equal("audio", app.GetProperty("group_add")[1].GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_isolation_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "isolation.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "isolation.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "no-new-privileges:true",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("security_opt")[0]
                    .GetString());
            Assert.Equal(
                "1024",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("sysctls")
                    .GetProperty("net.core.somaxconn")
                    .GetString());
        }

        [Fact]
        public void Parity_logging_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "logging.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "logging.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("platform").GetString(), service.Platform);
            Assert.Equal(["example.test"], service.DnsSearch);
            Assert.Equal("json-file", service.Logging?.Driver);
            Assert.Equal("10m", service.Logging?.Options["max-size"]);
        }

        [Fact]
        public void Parity_resources_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "resources.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "resources.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(0.5m, service.Cpus);
            Assert.Equal(1024, service.CpuShares);
            Assert.Equal(100_000, service.CpuPeriod);
            Assert.Equal(50_000, service.CpuQuota);
            Assert.Equal("0-1", service.CpuSet);
            Assert.Equal(67_108_864, service.MemoryLimit);
            Assert.Equal(100, service.PidsLimit);
            Assert.Equal("0.5", app.GetProperty("cpus").ToString());
            Assert.Equal(1024, app.GetProperty("cpu_shares").GetInt32());
            Assert.Equal(100_000, app.GetProperty("cpu_period").GetInt32());
            Assert.Equal(50_000, app.GetProperty("cpu_quota").GetInt32());
            Assert.Equal("0-1", app.GetProperty("cpuset").GetString());
            Assert.Equal("67108864", app.GetProperty("mem_limit").GetString());
            Assert.Equal(100, app.GetProperty("pids_limit").GetInt32());
        }

        [Fact]
        public void Resolve_rejects_invalid_cpus_and_pids_limit()
        {
            var cpus = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            cpus: nope
                        """)]));
            var pids = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            pids_limit: -2
                        """)]));

            Assert.Contains(cpus.Diagnostics, diagnostic => diagnostic.Code == "CP3065");
            Assert.Contains(pids.Diagnostics, diagnostic => diagnostic.Code == "CP3067");
        }

        [Fact]
        public void Resolve_rejects_invalid_cpu_shares_period_quota_and_cpuset()
        {
            var shares = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            cpu_shares: 0
                        """)]));
            var period = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            cpu_period: nope
                        """)]));
            var quota = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            cpu_quota: -1
                        """)]));
            var cpuset = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            cpuset: abc
                        """)]));

            Assert.Contains(shares.Diagnostics, diagnostic => diagnostic.Code == "CP3073");
            Assert.Contains(period.Diagnostics, diagnostic => diagnostic.Code == "CP3074");
            Assert.Contains(quota.Diagnostics, diagnostic => diagnostic.Code == "CP3075");
            Assert.Contains(cpuset.Diagnostics, diagnostic => diagnostic.Code == "CP3076");
        }

        [Fact]
        public void Parity_identity_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "identity.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "identity.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("mac_address").GetString(), service.MacAddress);
            Assert.Equal(app.GetProperty("domainname").GetString(), service.Domainname);
        }

        [Fact]
        public void Parity_resolver_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "resolver.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "resolver.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("dns_opt")[0].GetString(), service.DnsOpt[0]);
            Assert.Equal(app.GetProperty("uts").GetString(), service.Uts);
        }

        [Fact]
        public void Parity_volumesfrom_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "volumesfrom.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "volumesfrom.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("volumes_from")[0].GetString(), service.VolumesFrom[0]);
            Assert.Equal(app.GetProperty("volumes_from")[1].GetString(), service.VolumesFrom[1]);
            Assert.Contains(service.DependsOn, dependency => dependency.Service == "data");
        }

        [Fact]
        public void Resolve_rejects_invalid_and_unknown_volumes_from()
        {
            var invalid = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            volumes_from: not-a-list
                        """)]));
            var missing = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            volumes_from: [ghost:ro]
                        """)]));

            Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "CP3077");
            Assert.Contains(missing.Diagnostics, diagnostic => diagnostic.Code == "CP3078");
        }

        [Fact]
        public void Parity_pullpolicy_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "pullpolicy.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "pullpolicy.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("pull_policy").GetString(), service.PullPolicy);
        }

        [Fact]
        public void Resolve_rejects_invalid_pull_policy()
        {
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            pull_policy: sometimes
                        """)]));

            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3079");
        }

        [Fact]
        public void Parity_gpus_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "gpus.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "gpus.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var gpu = Assert.Single(project.Services["app"].Gpus);
            var cliGpu = app.GetProperty("gpus")[0];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(cliGpu.GetProperty("driver").GetString(), gpu.Driver);
            Assert.Equal(cliGpu.GetProperty("count").GetInt32(), gpu.Count);
            Assert.Equal(cliGpu.GetProperty("capabilities")[0].GetString(), gpu.Capabilities[0]);
        }

        [Fact]
        public void Resolve_rejects_invalid_gpus_and_count_with_device_ids()
        {
            var invalid = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            gpus: nope
                        """)]));
            var both = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            gpus:
                              - count: 1
                                device_ids: ["0"]
                        """)]));

            Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "CP3080");
            Assert.Contains(both.Diagnostics, diagnostic => diagnostic.Code == "CP3081");
        }

        [Fact]
        public void Resolve_maps_annotations_mem_reservation_and_local_config_content()
        {
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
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
                        configs:
                          app:
                            content: debug=true
                        """)]));

            Assert.Empty(project.Diagnostics);
            Assert.Equal("team", project.Services["app"].Annotations["com.example.owner"]);
            Assert.Equal(33_554_432, project.Services["app"].MemoryReservation);
            Assert.Equal("default", project.Services["app"].Isolation);
            Assert.Equal("runc", project.Services["app"].Runtime);
            Assert.True(project.Services["app"].OomKillDisable);
            Assert.Equal(200, project.Services["app"].OomScoreAdj);
            Assert.Equal("debug=true", project.Configs["app"].Content);
        }

        [Fact]
        public void Resolve_diagnoses_remaining_spec_keys_as_named_rejects()
        {
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        models:
                          llm:
                            model: example
                        services:
                          app:
                            image: alpine
                            provider:
                              type: compose
                            extends:
                              service: base
                            post_start:
                              - command: echo hi
                            blkio_config:
                              weight: 300
                        """)]));

            Assert.Contains(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Path == "$.models");
            Assert.Contains(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Path.EndsWith("provider", StringComparison.Ordinal));
            Assert.Contains(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3115"
                    && diagnostic.Path.EndsWith("extends", StringComparison.Ordinal));
            Assert.Contains(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Path == "$.models");
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Code == "CP3023");
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_resource_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "resources.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "resources.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("cpus")
                    .ToString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("cpus")
                    .ToString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_volumes_from_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "volumesfrom.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "volumesfrom.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("volumes_from")[0]
                    .GetString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("volumes_from")[0]
                    .GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_pull_policy_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "pullpolicy.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "pullpolicy.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("pull_policy")
                    .GetString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("pull_policy")
                    .GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_gpus_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "gpus.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "gpus.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                golden.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("gpus")[0]
                    .GetProperty("driver")
                    .GetString(),
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("gpus")[0]
                    .GetProperty("driver")
                    .GetString());
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_logging_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "logging.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "logging.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "linux/amd64",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("platform")
                    .GetString());
            Assert.Equal(
                "10m",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("logging")
                    .GetProperty("options")
                    .GetProperty("max-size")
                    .GetString());
        }

        [Fact]
        public void Parity_namespaces_fixture_maps_cli_kept_runtime_keys()
        {
            var project = ResolveFixture(Path.Combine("parity", "namespaces.yaml"));
            using var cli = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "namespaces.cli.json")));
            var app = cli.RootElement.GetProperty("services").GetProperty("app");
            var service = project.Services["app"];

            Assert.Empty(project.Diagnostics);
            Assert.Equal(app.GetProperty("network_mode").GetString(), service.NetworkMode);
            Assert.Equal(app.GetProperty("ipc").GetString(), service.Ipc);
            Assert.Equal(app.GetProperty("pid").GetString(), service.Pid);
            Assert.Equal(app.GetProperty("userns_mode").GetString(), service.UsernsMode);
        }

        [Fact]
        public void Resolve_rejects_network_mode_with_networks_and_unknown_service()
        {
            var combined = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            network_mode: host
                            networks: [private]
                        networks:
                          private: {}
                        """)]));
            var missing = ComposeProject.Resolve(
                ComposeResolver.Resolve(
                    [ComposeDocument.Parse("""
                        services:
                          app:
                            image: alpine
                            ipc: service:missing
                        """)]));

            Assert.Contains(combined.Diagnostics, diagnostic => diagnostic.Code == "CP3064");
            Assert.Contains(missing.Diagnostics, diagnostic => diagnostic.Code == "CP3063");
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerComposeCli)]
        public async Task Local_compose_cli_config_keeps_namespace_service_keys()
        {
            using var cli = await RunComposeConfigAsync(Path.Combine("parity"), "namespaces.yaml");
            using var golden = JsonDocument.Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity", "namespaces.cli.json")));

            Assert.Equal(
                golden.RootElement.GetProperty("name").GetString(),
                cli.RootElement.GetProperty("name").GetString());
            Assert.Equal(
                "none",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("network_mode")
                    .GetString());
            Assert.Equal(
                "host",
                cli.RootElement.GetProperty("services")
                    .GetProperty("app")
                    .GetProperty("userns_mode")
                    .GetString());
        }

        private static ComposeProject Resolve(
            string source,
            ComposeResolveOptions? options = null)
        {
            return ResolveFile(source, "compose.yaml", options);
        }

        private static ComposeProject ResolveFixture(string relativeFile, ComposeResolveOptions? options = null)
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", relativeFile);
            return ResolveFile(File.ReadAllText(file), file, options);
        }

        private static ComposeProject ResolveFile(
            string source,
            string filePath,
            ComposeResolveOptions? options)
        {
            return ComposeProject.Resolve(
                ComposeResolver.Resolve([ComposeDocument.Parse(source, filePath)], options),
                options);
        }

        private static void AssertCliConfigSubset(ComposeProject project, JsonElement cli)
        {
            var services = cli.GetProperty("services");
            Assert.Equal(project.Name, cli.GetProperty("name").GetString());
            Assert.Equal(
                project.Services.Keys.OrderBy(name => name, StringComparer.Ordinal),
                services.EnumerateObject()
                    .Select(property => property.Name)
                    .OrderBy(name => name, StringComparer.Ordinal));
        }

        private static async Task<JsonDocument> RunComposeConfigAsync(string relativeDirectory, string fileName, IReadOnlyList<string>? extraArgs = null)
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("DOCKER_COMPOSE_PARITY_TESTS"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set DOCKER_COMPOSE_PARITY_TESTS=1 to run Docker Compose CLI config parity fixtures.");
            }

            var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", relativeDirectory);
            var file = Path.Combine(directory, fileName);
            var start = new ProcessStartInfo("docker")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add("compose");
            start.ArgumentList.Add("--project-directory");
            start.ArgumentList.Add(directory);
            start.ArgumentList.Add("-f");
            start.ArgumentList.Add(file);
            if (extraArgs is not null)
            {
                foreach (var argument in extraArgs)
                    start.ArgumentList.Add(argument);
            }

            start.ArgumentList.Add("config");
            start.ArgumentList.Add("--format");
            start.ArgumentList.Add("json");
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException(
                    "Could not start Docker Compose CLI.");
            var outputTask = process.StandardOutput.ReadToEndAsync(
                TestContext.Current.CancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(
                TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            var output = await outputTask;
            var error = await errorTask;
            Assert.True(process.ExitCode == 0, error);
            return JsonDocument.Parse(output);
        }
    }
}
