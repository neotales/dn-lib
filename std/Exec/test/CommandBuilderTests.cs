namespace Neotales.Exec.Tests;

public static class CommandBuilderTests
{
    [Fact]
    public static void WithExecutableShouldSetOptionsFile()
    {
        var cmd = new Command().WithExecutable("dotnet");

        Assert.Equal("dotnet", cmd.Options.File);
    }

    [Fact]
    public static void WithExecutableShouldReturnSameInstance()
    {
        var cmd = new Command();

        var result = cmd.WithExecutable("dotnet");

        Assert.Same(cmd, result);
    }

    [Fact]
    public static void WithArgsShouldSetOptionsArgs()
    {
        var cmd = new Command().WithArgs(["--version", "--info"]);

        Assert.Equal(2, cmd.Options.Args.Count);
        Assert.Equal("--version", cmd.Options.Args[0]);
        Assert.Equal("--info", cmd.Options.Args[1]);
    }

    [Fact]
    public static void WithCwdShouldSetWorkingDirectory()
    {
        var cmd = new Command().WithCwd("/home/user/project");

        Assert.Equal("/home/user/project", cmd.Options.Cwd);
    }

    [Fact]
    public static void SetEnvSingleValueShouldSetEnvironmentVariable()
    {
        var cmd = new Command().SetEnv("MY_VAR", "my_value");

        Assert.NotNull(cmd.Options.Env);
        Assert.Equal("my_value", cmd.Options.Env["MY_VAR"]);
    }

    [Fact]
    public static void SetEnvMultipleValuesShouldSetAllVariables()
    {
        var cmd = new Command().SetEnv(new Dictionary<string, string?>
        {
            ["VAR1"] = "value1",
            ["VAR2"] = "value2",
        });

        Assert.Equal(2, cmd.Options.Env!.Count);
    }

    [Fact]
    public static void WithStdoutShouldSetStdout()
    {
        var cmd = new Command().WithStdout(Stdio.Piped);

        Assert.Equal(Stdio.Piped, cmd.Options.Stdout);
    }

    [Fact]
    public static void WithStderrShouldSetStderr()
    {
        var cmd = new Command().WithStderr(Stdio.Piped);

        Assert.Equal(Stdio.Piped, cmd.Options.Stderr);
    }

    [Fact]
    public static void WithStdinShouldSetStdin()
    {
        var cmd = new Command().WithStdin(Stdio.Piped);

        Assert.Equal(Stdio.Piped, cmd.Options.Stdin);
    }

    [Fact]
    public static void AsPipedShouldSetAllStreamsToPiped()
    {
        var cmd = new Command().AsPiped();

        Assert.Equal(Stdio.Piped, cmd.Options.Stdout);
        Assert.Equal(Stdio.Piped, cmd.Options.Stderr);
        Assert.Equal(Stdio.Piped, cmd.Options.Stdin);
    }

    [Fact]
    public static void AsOutputShouldSetStdoutAndStderrToPipedStdinToInherit()
    {
        var cmd = new Command().AsOutput();

        Assert.Equal(Stdio.Piped, cmd.Options.Stdout);
        Assert.Equal(Stdio.Piped, cmd.Options.Stderr);
        Assert.Equal(Stdio.Inherit, cmd.Options.Stdin);
    }

    [Fact]
    public static void WithStdioShouldSetAllStreams()
    {
        var cmd = new Command().WithStdio(Stdio.Null);

        Assert.Equal(Stdio.Null, cmd.Options.Stdout);
        Assert.Equal(Stdio.Null, cmd.Options.Stderr);
        Assert.Equal(Stdio.Null, cmd.Options.Stdin);
    }

    [Fact]
    public static void WithVerbShouldSetVerb()
    {
        var cmd = new Command().WithVerb("runas");

        Assert.Equal("runas", cmd.Options.Verb);
    }

    [Fact]
    public static void AsWindowsAdminShouldSetVerbToRunas()
    {
        var cmd = new Command().AsWindowsAdmin();

        Assert.Equal("runas", cmd.Options.Verb);
    }

    [Fact]
    public static void AsSudoShouldSetVerbToSudo()
    {
        var cmd = new Command().AsSudo();

        Assert.Equal("sudo", cmd.Options.Verb);
    }

    [Fact]
    public static void AddDisposableShouldAddToDisposablesList()
    {
        var disposable = new TestDisposable();

        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .AddDisposable(disposable);

        cmd.Run();

        Assert.True(disposable.Disposed);
    }

    [Fact]
    public static void PipeWithCommandOptionsShouldCreatePipe()
    {
        var cmd = new Command().WithExecutable("echo");
        var nextCmd = new Command().WithExecutable("cat");

        var pipe = cmd.Pipe(nextCmd.Options);

        Assert.Equal(2, pipe.Commands.Count);
    }

    [Fact]
    public static void PipeWithCommandArgsShouldCreatePipe()
    {
        var cmd = new Command().WithExecutable("echo");
        var args = new CommandArgs(["cat"]);

        var pipe = cmd.Pipe(args);

        Assert.Equal(2, pipe.Commands.Count);
    }

    [Fact]
    public static void PipeWithICommandOptionsOwnerShouldCreatePipe()
    {
        var cmd1 = new Command().WithExecutable("echo");
        var cmd2 = new Command().WithExecutable("cat");

        var pipe = cmd1.Pipe(cmd2);

        Assert.Equal(2, pipe.Commands.Count);
    }

    [Fact]
    public static void SpawnShouldReturnChildProcess()
    {
        var cmd = new Command().WithExecutable("dotnet").WithArgs(["--version"]);

        using var process = cmd.Spawn();

        Assert.NotNull(process);
        Assert.True(process.Id > 0);
    }

    [Fact]
    public static void SpawnWithArgsShouldUseArgsAndClearAfter()
    {
        var cmd = new Command().WithExecutable("dotnet");
        var args = new CommandArgs(["--version"]);

        using var process = cmd.Spawn(args);

        Assert.NotNull(process);
        Assert.Empty(cmd.Options.Args);
    }

    [Fact]
    public static void RunShouldReturnOutput()
    {
        var output = new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .Run();

        Assert.Equal(0, output.ExitCode);
    }

    [Fact]
    public static void RunWithArgsShouldUseArgs()
    {
        var cmd = new Command().WithExecutable("dotnet");
        var args = new CommandArgs(["--version"]);

        var output = cmd.Run(args);

        Assert.Equal(0, output.ExitCode);
    }

    [Fact]
    public static async ValueTask RunAsyncShouldReturnOutput()
    {
        var output = await new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, output.ExitCode);
    }

    [Fact]
    public static async ValueTask RunAsyncWithArgsShouldUseArgs()
    {
        var cmd = new Command().WithExecutable("dotnet");
        var args = new CommandArgs(["--version"]);

        var output = await cmd.RunAsync(args, TestContext.Current.CancellationToken);

        Assert.Equal(0, output.ExitCode);
    }

    [Fact]
    public static void OutputShouldReturnOutputWithCapturedStdout()
    {
        var output = new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .Output();

        Assert.Equal(0, output.ExitCode);
        Assert.NotEmpty(output.Stdout);
    }

    [Fact]
    public static void OutputWithArgsShouldUseArgs()
    {
        var cmd = new Command().WithExecutable("dotnet");
        var args = new CommandArgs(["--version"]);

        var output = cmd.Output(args);

        Assert.Equal(0, output.ExitCode);
        Assert.NotEmpty(output.Stdout);
    }

    [Fact]
    public static async ValueTask OutputAsyncShouldReturnOutputWithCapturedStdout()
    {
        var output = await new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .OutputAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, output.ExitCode);
        Assert.NotEmpty(output.Stdout);
    }

    [Fact]
    public static async ValueTask OutputAsyncWithArgsShouldUseArgs()
    {
        var cmd = new Command().WithExecutable("dotnet");
        var args = new CommandArgs(["--version"]);

        var output = await cmd.OutputAsync(args, TestContext.Current.CancellationToken);

        Assert.Equal(0, output.ExitCode);
        Assert.NotEmpty(output.Stdout);
    }

    private sealed class TestDisposable : IDisposable
    {
        public bool Disposed
        {
            get; private set;
        }

        public void Dispose()
        {
            this.Disposed = true;
        }
    }
}