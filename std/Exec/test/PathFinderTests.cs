namespace Neotales.Exec.Tests;

public static class PathFinderTests
{
    [Fact]
    public static void DefaultShouldReturnSingletonInstance()
    {
        var instance1 = PathFinder.Default;
        var instance2 = PathFinder.Default;

        Assert.Same(instance1, instance2);
    }

    [Fact]
    public static void HasWhenNotRegisteredShouldReturnFalse()
    {
        var uniqueName = $"test_not_registered_{Guid.NewGuid()}";

        var result = PathFinder.Default.Has(uniqueName);

        Assert.False(result);
    }

    [Fact]
    public static void HasWhenRegisteredShouldReturnTrue()
    {
        var uniqueName = $"test_registered_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);
        PathFinder.Default.Register(uniqueName, hint);

        var result = PathFinder.Default.Has(uniqueName);

        Assert.True(result);
    }

    [Fact]
    public static void RegisterShouldAddEntryToPathFinder()
    {
        var uniqueName = $"test_register_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);
        PathFinder.Default.Register(uniqueName, hint);

        Assert.True(PathFinder.Default.Has(uniqueName));
    }

    [Fact]
    public static void RegisterShouldSetVariableWhenNotProvided()
    {
        var uniqueName = "mytool";
        var hint = new PathHint(uniqueName);
        hint.Variable = null;

        PathFinder.Default.Register($"test_var_{Guid.NewGuid()}", hint);

        Assert.NotNull(hint.Variable);
        Assert.Contains("_PATH", hint.Variable);
    }

    [Fact]
    public static void RegisterWithFactoryShouldCreateEntryIfNotExists()
    {
        var uniqueName = $"test_factory_{Guid.NewGuid()}";
        PathFinder.Default.Register(uniqueName, () => new PathHint(uniqueName)
        {
            Executable = "test_exe",
        });

        Assert.True(PathFinder.Default.Has(uniqueName));
    }

    [Fact]
    public static void RegisterWithFactoryShouldNotOverwriteExisting()
    {
        var uniqueName = $"test_factory_no_overwrite_{Guid.NewGuid()}";
        var original = new PathHint(uniqueName) { Executable = "original" };
        PathFinder.Default.Register(uniqueName, original);

        PathFinder.Default.Register(uniqueName, () => new PathHint(uniqueName) { Executable = "new" });

        var entry = PathFinder.Default[uniqueName];
        Assert.Equal("original", entry!.Executable);
    }

    [Fact]
    public static void IndexerGetWhenNotExistsShouldReturnNull()
    {
        var result = PathFinder.Default[$"nonexistent_{Guid.NewGuid()}"];

        Assert.Null(result);
    }

    [Fact]
    public static void IndexerGetWhenExistsShouldReturnEntry()
    {
        var uniqueName = $"test_indexer_get_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);
        PathFinder.Default.Register(uniqueName, hint);

        var result = PathFinder.Default[uniqueName];

        Assert.Same(hint, result);
    }

    [Fact]
    public static void IndexerSetWithNullShouldRemoveEntry()
    {
        var uniqueName = $"test_indexer_remove_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);
        PathFinder.Default.Register(uniqueName, hint);

        PathFinder.Default[uniqueName] = null;

        Assert.False(PathFinder.Default.Has(uniqueName));
    }

    [Fact]
    public static void IndexerSetWithValueShouldAddEntry()
    {
        var uniqueName = $"test_indexer_set_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);

        PathFinder.Default[uniqueName] = hint;

        Assert.True(PathFinder.Default.Has(uniqueName));
        Assert.Same(hint, PathFinder.Default[uniqueName]);
    }

    [Fact]
    public static void FindWithFullyQualifiedPathShouldReturnSamePath()
    {
        var path = Environment.ProcessPath;
        Assert.NotNull(path);
        Assert.True(Path.IsPathFullyQualified(path));

        var result = PathFinder.Default.Find(path!);

        Assert.Equal(path, result);
    }

    [Fact]
    public static void FindOrThrowWhenFoundShouldReturnPath()
    {
        var dotnet = PathFinder.Which("dotnet");
        Assert.SkipWhen(dotnet is null, "dotnet not found on PATH");

        var result = PathFinder.Default.FindOrThrow("dotnet");

        Assert.NotNull(result);
    }

    [Fact]
    public static void FindOrThrowWhenNotFoundShouldThrowFileNotFoundException()
    {
        var uniqueName = $"nonexistent_{Guid.NewGuid()}_cmd";

        Assert.Throws<FileNotFoundException>(() => PathFinder.Default.FindOrThrow(uniqueName));
    }

    [Fact]
    public static void UpdateWhenExistsShouldUpdateEntry()
    {
        var uniqueName = $"test_update_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName);
        PathFinder.Default.Register(uniqueName, hint);

        PathFinder.Default.Update(uniqueName, h => h.Executable = "updated_exe");

        Assert.Equal("updated_exe", hint.Executable);
    }

    [Fact]
    public static void UpdateWhenNotExistsShouldNotThrow()
    {
        var uniqueName = $"test_update_nonexistent_{Guid.NewGuid()}";

        PathFinder.Default.Update(uniqueName, h => h.Executable = "should_not_be_set");
    }

    [Fact]
    public static void RegisterOrUpdateWhenNotExistsShouldCreateAndRegister()
    {
        var uniqueName = $"test_register_or_update_{Guid.NewGuid()}";

        PathFinder.Default.RegisterOrUpdate(uniqueName, h => h.Executable = "new_exe");

        Assert.True(PathFinder.Default.Has(uniqueName));
        var entry = PathFinder.Default[uniqueName];
        Assert.Equal("new_exe", entry!.Executable);
    }

    [Fact]
    public static void RegisterOrUpdateWhenExistsShouldUpdate()
    {
        var uniqueName = $"test_register_or_update_exists_{Guid.NewGuid()}";
        var hint = new PathHint(uniqueName) { Executable = "original" };
        PathFinder.Default.Register(uniqueName, hint);

        PathFinder.Default.RegisterOrUpdate(uniqueName, h => h.Executable = "updated");

        Assert.Equal("updated", hint.Executable);
    }

    [Fact]
    public static void WhichWithNullCommandShouldThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PathFinder.Which(null!));
    }

    [Fact]
    public static void WhichWithEmptyCommandShouldThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PathFinder.Which(string.Empty));
    }

    [Fact]
    public static void WhichWithExistingCommandShouldReturnPath()
    {
        var dotnet = PathFinder.Which("dotnet");
        Assert.SkipWhen(dotnet is null, "dotnet not found on PATH");

        Assert.NotNull(dotnet);
        Assert.True(System.IO.File.Exists(dotnet));
    }

    [Fact]
    public static void WhichWithNonExistentCommandShouldReturnNull()
    {
        var result = PathFinder.Which($"nonexistent_{Guid.NewGuid()}_cmd");

        Assert.Null(result);
    }
}
