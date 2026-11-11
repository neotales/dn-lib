namespace Neotales.Exec.Tests;

public static class ProcessExceptionTests
{
    [Fact]
    public static void DefaultConstructorShouldCreateException()
    {
        var ex = new ProcessException();

        Assert.NotNull(ex);
    }

    [Fact]
    public static void ConstructorWithExitCodeShouldSetMessageWithExitCode()
    {
        var ex = new ProcessException(42);

        Assert.Equal("Process exited with code 42", ex.Message);
    }

    [Fact]
    public static void ConstructorWithExitCodeAndProcessNameShouldSetMessageWithProcessName()
    {
        var ex = new ProcessException(1, "git");

        Assert.Equal("Process git exited with code 1", ex.Message);
    }

    [Fact]
    public static void ConstructorWithCustomMessageShouldSetCustomMessage()
    {
        var ex = new ProcessException(1, "git", "Git command failed");

        Assert.Equal("Git command failed", ex.Message);
    }

    [Fact]
    public static void ConstructorWithNullMessageShouldUseDefaultMessage()
    {
        var ex = new ProcessException(1, "git", null);

        Assert.Equal("Process git exited with code 1", ex.Message);
    }

    [Fact]
    public static void ConstructorWithInnerExceptionShouldSetInnerException()
    {
        var inner = new InvalidOperationException("Inner error");
        var ex = new ProcessException(1, "git", "Failed", inner);

        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public static void ConstructorWithMessageOnlyShouldSetMessage()
    {
        var ex = new ProcessException("Custom error message");

        Assert.Equal("Custom error message", ex.Message);
    }

    [Fact]
    public static void ConstructorWithMessageAndInnerExceptionShouldSetBoth()
    {
        var inner = new InvalidOperationException("Inner error");
        var ex = new ProcessException("Custom error", inner);

        Assert.Equal("Custom error", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public static void ProcessExceptionShouldInheritFromSystemException()
    {
        var ex = new ProcessException();

        Assert.IsType<SystemException>(ex, false);
    }
}