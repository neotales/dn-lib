using System.Threading.Channels;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeWatchTests
    {
        [Fact]
        public void Planner_rejects_secret_bearing_sources_by_default()
        {
            var root = CreateTempRoot();
            try
            {
                var env = Path.Combine(root, ".env");
                File.WriteAllText(env, "TOKEN=nope");
                var compose = Path.Combine(root, "compose.yaml");
                var yaml = """
                    services:
                      app:
                        image: alpine
                        develop:
                          watch: [{ path: ./.env, action: rebuild }]
                    """;
                File.WriteAllText(compose, yaml);
                var project = ComposeProject.Resolve(
                    ComposeResolver.Resolve([ComposeDocument.Parse(File.ReadAllText(compose), compose)]));
                var policy = new ComposeWatchPolicy { ApprovedRoots = [root] };

                var error = Assert.Throws<DockerConfigurationException>(() =>
                    ComposeWatchPlanner.CreatePlan(project, "app", policy));

                Assert.Contains("secret-bearing", error.Message, StringComparison.Ordinal);
                var allowed = ComposeWatchPlanner.CreatePlan(
                    project,
                    "app",
                    policy with
                    {
                        AllowSecretBearingFiles = true,
                    });
                Assert.Equal(env, Assert.Single(allowed).SourcePath);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void Sync_archive_rejects_secret_bearing_files_by_default()
        {
            var root = CreateTempRoot();
            try
            {
                var key = Path.Combine(root, "id_ed25519");
                File.WriteAllText(key, "not-a-real-key");
                var item = new ComposeWatchPlanItem(
                    "app",
                    root,
                    "/app",
                    ComposeWatchAction.Sync,
                    [],
                    false,
                    new("compose.yaml", 1, 1, 1, 1));

                var error = Assert.Throws<DockerConfigurationException>(() =>
                    ComposeWatchArchive.CreateSyncArchive(
                        new(item, key, WatcherChangeTypes.Changed)));

                Assert.Contains("Secret-bearing", error.Message, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Debouncer_keeps_the_latest_path_event_after_a_quiet_period()
        {
            var item = new ComposeWatchPlanItem("app", "/src", "/app", ComposeWatchAction.Sync, [], false, new("compose.yaml", 1, 1, 1, 1));
            var source = Channel.CreateUnbounded<ComposeWatchChange>();
            var hold = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var delayCount = 0;
            var batches = new List<IReadOnlyList<ComposeWatchChange>>();

#pragma warning disable SA1313 // discard parameter
            Task Delay(TimeSpan _, CancellationToken cancellationToken)
#pragma warning restore SA1313
            {
                Interlocked.Increment(ref delayCount);
                return Volatile.Read(ref hold).Task.WaitAsync(cancellationToken);
            }

            var consume = ConsumeAsync(
                ComposeWatchDebouncer.CoalesceAsync(
                    source.Reader.ReadAllAsync(TestContext.Current.CancellationToken),
                    TimeSpan.FromMilliseconds(25),
                    Delay,
                    TestContext.Current.CancellationToken),
                batches,
                TestContext.Current.CancellationToken);

            source.Writer.TryWrite(new(item, "/src/a.txt", WatcherChangeTypes.Created));
            source.Writer.TryWrite(new(item, "/src/a.txt", WatcherChangeTypes.Changed));
            source.Writer.TryWrite(new(item, "/src/b.txt", WatcherChangeTypes.Changed));
            await WaitUntilAsync(() => Volatile.Read(ref delayCount) > 0);
            Volatile.Read(ref hold).TrySetResult();
            await WaitUntilAsync(() => batches.Count == 1);
            Assert.Equal(["/src/a.txt", "/src/b.txt"], batches[0].Select(change => change.FullPath).ToArray());
            Assert.Equal(
                WatcherChangeTypes.Changed,
                batches[0].Single(change => change.FullPath == "/src/a.txt").ChangeType);

            var afterFirst = Volatile.Read(ref delayCount);
            Interlocked.Exchange(ref hold, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            source.Writer.TryWrite(new(item, "/src/c.txt", WatcherChangeTypes.Changed));
            await WaitUntilAsync(() => Volatile.Read(ref delayCount) > afterFirst);
            Volatile.Read(ref hold).TrySetResult();
            await WaitUntilAsync(() => batches.Count == 2);
            source.Writer.Complete();
            await consume;

            Assert.Equal("/src/c.txt", Assert.Single(batches[1]).FullPath);
        }

        [Fact]
        public async Task Debouncer_stops_when_the_caller_cancels()
        {
            var item = new ComposeWatchPlanItem(
                "app",
                "/src",
                "/app",
                ComposeWatchAction.Rebuild,
                [],
                false,
                new("compose.yaml", 1, 1, 1, 1));
            var source = Channel.CreateUnbounded<ComposeWatchChange>();
            using var cancel = new CancellationTokenSource();
            var delayStarted = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

#pragma warning disable SA1313 // discard parameter
            Task Delay(TimeSpan _, CancellationToken cancellationToken)
#pragma warning restore SA1313
            {
                delayStarted.TrySetResult();
                return Task.Delay(Timeout.Infinite, cancellationToken);
            }

            var consume = ComposeWatchDebouncer.CoalesceAsync(source.Reader.ReadAllAsync(cancel.Token), TimeSpan.FromSeconds(30), Delay, cancel.Token)
                .GetAsyncEnumerator(cancel.Token);
            var move = consume.MoveNextAsync();
            source.Writer.TryWrite(new(item, "/src/a.txt", WatcherChangeTypes.Changed));
            await delayStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            await cancel.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                move.AsTask);
        }

        private static string CreateTempRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), $"compose-watch-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            return root;
        }

        private static async Task ConsumeAsync(
            IAsyncEnumerable<IReadOnlyList<ComposeWatchChange>> source,
            List<IReadOnlyList<ComposeWatchChange>> batches,
            CancellationToken cancellationToken)
        {
            await foreach (var batch in source.WithCancellation(cancellationToken))
                batches.Add(batch);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("Watch debounce test timed out.");

                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
    }
}
