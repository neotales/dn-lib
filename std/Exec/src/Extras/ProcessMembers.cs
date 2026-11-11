using System.Diagnostics;

using Neotales.Exec;

namespace Neotales.Extras;

/// <summary>Provides process extension methods for running commands.</summary>
public static class ProcessMembers
{
    extension(Process process)
    {
#pragma warning disable S2325, SA1101
#if NETLEGACY
/// <summary>
        /// Waits asynchronously for the process to exit.
        /// </summary>
        /// <param name="cancellationToken">
        /// A cancellation token. If invoked, the task will return
        /// immediately as canceled.</param>
        /// <returns>A Task representing waiting for the process to end.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// using var process = Process.Start("dotnet", "--version");
        /// await process.WaitForExitAsync();
        /// Assert.True(process.HasExited);
        /// </code>
        /// </example>
        /// </remarks>
        public Task WaitForExitAsync(CancellationToken cancellationToken = default)
        {
            if (process.HasExited)
                return Task.CompletedTask;

            var tcs = new TaskCompletionSource<object>();
            process.EnableRaisingEvents = true;

            process.Exited += (sender, args) => tcs.TrySetResult(true);
            if (cancellationToken != default)
                cancellationToken.Register(() => tcs.SetCanceled());

            return process.HasExited ? Task.CompletedTask : tcs.Task;
        }

#endif
    }

    extension(Process)
    {
        /// <summary>Creates a command from command arguments.</summary>
        /// <param name="args">The command arguments.</param>
        /// <returns>The configured command.</returns>
        public static Command Cmd(CommandArgs args)
        {
            return new Command(args);
        }

        /// <summary>Creates a command from command options.</summary>
        /// <param name="options">The command options.</param>
        /// <returns>The configured command.</returns>
        public static Command Cmd(CommandOptions options)
        {
            return new Command(options);
        }

        /// <summary>Executes the command and returns its output.</summary>
        /// <param name="args">The command arguments.</param>
        /// <returns>The command output.</returns>
        public static Output Output(CommandArgs args)
        {
            return new Command(args).Output();
        }

        /// <summary>Executes the command and returns its output.</summary>
        /// <param name="options">The command options.</param>
        /// <returns>The command output.</returns>
        public static Output Output(CommandOptions options)
        {
            return new Command(options).Output();
        }

        /// <summary>Executes the command asynchronously and returns its output.</summary>
        /// <param name="args">The command arguments.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The command output.</returns>
        public static ValueTask<Output> OutputAsync(CommandArgs args, CancellationToken cancellationToken = default)
        {
            return new Command(args).OutputAsync(cancellationToken);
        }

        /// <summary>Executes the command asynchronously and returns its output.</summary>
        /// <param name="options">The command options.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The command output.</returns>
        public static ValueTask<Output> OutputAsync(CommandOptions options, CancellationToken cancellationToken = default)
        {
            return new Command(options).OutputAsync(cancellationToken);
        }

        /// <summary>Runs the command and returns its output.</summary>
        /// <param name="args">The command arguments.</param>
        /// <returns>The command output.</returns>
        public static Output Run(CommandArgs args)
        {
            return new Command(args).Run();
        }

        /// <summary>Runs the command and returns its output.</summary>
        /// <param name="options">The command options.</param>
        /// <returns>The command output.</returns>
        public static Output Run(CommandOptions options)
        {
            return new Command(options).Run();
        }

        /// <summary>Runs the command asynchronously and returns its output.</summary>
        /// <param name="args">The command arguments.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The command output.</returns>
        public static ValueTask<Output> RunAsync(CommandArgs args, CancellationToken cancellationToken = default)
        {
            return new Command(args).RunAsync(cancellationToken);
        }

        /// <summary>Runs the command asynchronously and returns its output.</summary>
        /// <param name="options">The command options.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The command output.</returns>
        public static ValueTask<Output> RunAsync(CommandOptions options, CancellationToken cancellationToken = default)
        {
            return new Command(options).RunAsync(cancellationToken);
        }

        /// <summary>Starts the command and returns its child process.</summary>
        /// <param name="args">The command arguments.</param>
        /// <returns>The started child process.</returns>
        public static ChildProcess Spawn(CommandArgs args)
        {
            return new Command(args).Spawn();
        }

        /// <summary>Starts the command and returns its child process.</summary>
        /// <param name="options">The command options.</param>
        /// <returns>The started child process.</returns>
        public static ChildProcess Spawn(CommandOptions options)
        {
            return new Command(options).Spawn();
        }
    }
}
