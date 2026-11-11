using System.Runtime.InteropServices;

namespace Neotales.ClearScript
{

    /// <summary>
    /// Minimal libc bindings used to report Unix identity values to JavaScript.
    /// </summary>
    /// <remarks>
    /// These entry points exist on glibc, musl and the BSDs, and are only ever reached
    /// through <see cref="UnixIdentity.Of"/>, which reports <c>-1</c> on a host that does
    /// not have them rather than failing.
    /// </remarks>
    internal static class PInvoke
    {
        /// <summary>Reads the real user identifier of the calling process.</summary>
        /// <returns>The real user identifier.</returns>
        [DllImport("libc", EntryPoint = "getuid")]
        internal static extern uint Getuid();

        /// <summary>Reads the effective user identifier of the calling process.</summary>
        /// <returns>The effective user identifier.</returns>
        [DllImport("libc", EntryPoint = "geteuid")]
        internal static extern uint Geteuid();

        /// <summary>Reads the real group identifier of the calling process.</summary>
        /// <returns>The real group identifier.</returns>
        [DllImport("libc", EntryPoint = "getgid")]
        internal static extern uint Getgid();

        /// <summary>Reads the effective group identifier of the calling process.</summary>
        /// <returns>The effective group identifier.</returns>
        [DllImport("libc", EntryPoint = "getegid")]
        internal static extern uint Getegid();

        /// <summary>Reads the identifier of the calling process's parent.</summary>
        /// <returns>The parent process identifier.</returns>
        [DllImport("libc", EntryPoint = "getppid")]
        internal static extern uint Getppid();

        /// <summary>Creates a hard link, which is the call that makes inode identity observable.</summary>
        /// <param name="existing">The existing path.</param>
        /// <param name="created">The path of the link to create.</param>
        /// <returns>Zero on success, otherwise the native error number.</returns>
#pragma warning disable CA2101 // LPUTF8Str is libc's encoding; CA2101 does not recognize it.
        [DllImport("libc", EntryPoint = "link", SetLastError = true)]
        internal static extern int Link(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string existing,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string created);
#pragma warning restore CA2101
    }
}
