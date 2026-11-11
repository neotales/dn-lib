namespace Neotales.Exec.Tests;

public static class CommandOptionsTests
{
    [Fact]
    public static void DefaultConstructorShouldInitializeWithDefaultValues()
    {
        var options = new CommandOptions();

        Assert.Equal(string.Empty, options.File);
        Assert.Empty(options.Args);
        Assert.Null(options.Cwd);
        Assert.Null(options.Env);
        Assert.Empty(options.Disposables);
        Assert.Equal(Stdio.Inherit, options.Stdout);
        Assert.Equal(Stdio.Inherit, options.Stderr);
        Assert.Equal(Stdio.Inherit, options.Stdin);
        Assert.Null(options.User);
        Assert.Null(options.Verb);
        Assert.False(options.LoadUserProfile);
        Assert.False(options.CreateNoWindow);
        Assert.False(options.UseShellExecute);
    }

    [Fact]
    public static void ToStartInfoShouldResolvePath()
    {
        var cmd = new Command().WithExecutable("dotnet");

        var startInfo = cmd.Options.ToStartInfo();

        Assert.Contains("dotnet", startInfo.FileName);
    }

    [Fact]
    public static void ToStartInfoShouldSetArguments()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"]);

        var startInfo = cmd.Options.ToStartInfo();

#if NET5_0_OR_GREATER
        Assert.Single(startInfo.ArgumentList);
        Assert.Equal("--version", startInfo.ArgumentList[0]);
#endif
    }

    [Fact]
    public static void ToStartInfoShouldSetWorkingDirectory()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithCwd("/home/user/project");

        var startInfo = cmd.Options.ToStartInfo();

        Assert.Equal("/home/user/project", startInfo.WorkingDirectory);
    }

    [Fact]
    public static void ToStartInfoShouldSetEnvironmentVariables()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .SetEnv("MY_VAR", "my_value");

        var startInfo = cmd.Options.ToStartInfo();

        Assert.Equal("my_value", startInfo.Environment["MY_VAR"]);
    }

    [Fact]
    public static void ToStartInfoWithPipedStdoutShouldRedirectStandardOutput()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithStdout(Stdio.Piped);

        var startInfo = cmd.Options.ToStartInfo();

        Assert.True(startInfo.RedirectStandardOutput);
    }

    [Fact]
    public static void ToStartInfoWithPipedStderrShouldRedirectStandardError()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithStderr(Stdio.Piped);

        var startInfo = cmd.Options.ToStartInfo();

        Assert.True(startInfo.RedirectStandardError);
    }

    [Fact]
    public static void ToStartInfoWithPipedStdinShouldRedirectStandardInput()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithStdin(Stdio.Piped);

        var startInfo = cmd.Options.ToStartInfo();

        Assert.True(startInfo.RedirectStandardInput);
    }

    [Fact]
    public static void ToStartInfoWithRedirectedStreamsShouldSetCreateNoWindow()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithStdout(Stdio.Piped);

        var startInfo = cmd.Options.ToStartInfo();

        Assert.True(startInfo.CreateNoWindow);
    }

    [Fact]
    public static void ToStartInfoWithRedirectedStreamsShouldDisableShellExecute()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithStdout(Stdio.Piped);

        var startInfo = cmd.Options.ToStartInfo();

        Assert.False(startInfo.UseShellExecute);
    }

    [Fact]
    public static void ToStartInfoWithExistingStartInfoShouldModifyInPlace()
    {
        var cmd = new Command()
            .WithExecutable("dotnet")
            .WithArgs(["--version"])
            .WithCwd("/home/user");
        var startInfo = new System.Diagnostics.ProcessStartInfo();

        cmd.Options.ToStartInfo(startInfo);

        Assert.Contains("dotnet", startInfo.FileName);
        Assert.Equal("/home/user", startInfo.WorkingDirectory);
    }

    [Fact]
    public static void CreateNoWindowShouldBeSettable()
    {
        var options = new CommandOptions { CreateNoWindow = true };

        Assert.True(options.CreateNoWindow);
    }

    [Fact]
    public static void UseShellExecuteShouldBeSettable()
    {
        var options = new CommandOptions { UseShellExecute = true };

        Assert.True(options.UseShellExecute);
    }

    [Fact]
    public static void VerbShouldBeSettable()
    {
        var options = new CommandOptions { Verb = "runas" };

        Assert.Equal("runas", options.Verb);
    }
}