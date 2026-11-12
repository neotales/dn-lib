using System.Runtime.InteropServices;

namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// Puts a Linux terminal into raw mode and restores it on dispose.
    /// </summary>
    public sealed class TerminalRawMode : IDisposable
    {
        // Linux termios masks: drop break/CR mapping, output post-processing,
        // echo, canonical mode, signals, and extensions.
        private const int ControlOffset = 17;
        private const int VTime = 5;
        private const int VMin = 6;
        private const uint Opost = 0x1;
        private const uint InputRawClear = 0x5EB;
        private const uint LocalRawClear = 0x804B;

        private readonly int fd;
        private Termios original;
        private bool active;

        private TerminalRawMode(int fd, Termios original)
        {
            this.fd = fd;
            this.original = original;
            this.active = true;
        }

        /// <summary>
        /// Gets the native <c>termios</c> size used by this process.
        /// </summary>
        public static int NativeSize
            => Marshal.SizeOf<Termios>();

        /// <summary>
        /// Enables raw mode on standard input when it is a Linux terminal.
        /// </summary>
        /// <returns>
        /// The mode to dispose, or <see langword="null"/> when raw mode is not
        /// available.
        /// </returns>
        public static TerminalRawMode? TryEnableStandardInput()
        {
            if (System.Console.IsInputRedirected)
                return null;

            return TryEnable(0);
        }

        /// <summary>
        /// Enables raw mode on <paramref name="fd"/>.
        /// </summary>
        /// <param name="fd">The file descriptor.</param>
        /// <returns>
        /// The mode to dispose, or <see langword="null"/> when the descriptor is
        /// not a Linux terminal.
        /// </returns>
        public static TerminalRawMode? TryEnable(int fd)
        {
            if (!OperatingSystem.IsLinux())
                return null;

            if (!TryGet(fd, out Termios current))
                return null;

            Termios raw = current;
            raw.InputFlags &= ~InputRawClear;
            raw.OutputFlags &= ~Opost;
            raw.LocalFlags &= ~LocalRawClear;
            SetControl(ref raw, VTime, 0);
            SetControl(ref raw, VMin, 1);
            if (!TrySet(fd, raw))
                return null;

            return new TerminalRawMode(fd, current);
        }

        /// <summary>
        /// Restores the previous terminal mode.
        /// </summary>
        public void Dispose()
        {
            if (!this.active)
                return;

            this.active = false;
            TrySet(this.fd, this.original);
        }

        private static void SetControl(ref Termios value, int index, byte data)
        {
            Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Termios>()];
            MemoryMarshal.Write(bytes, in value);
            bytes[ControlOffset + index] = data;
            value = MemoryMarshal.Read<Termios>(bytes);
        }

        [DllImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
        private static extern int GetAttributes(int fd, out Termios termios);

        [DllImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
        private static extern int SetAttributes(int fd, int actions, ref Termios termios);

        private static bool TryGet(int fd, out Termios termios)
            => GetAttributes(fd, out termios) == 0;

        private static bool TrySet(int fd, Termios termios)
            => SetAttributes(fd, 0, ref termios) == 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct Termios
        {
            public uint InputFlags;
            public uint OutputFlags;
            public uint ControlFlags;
            public uint LocalFlags;
            public byte Line;
            public byte C0;
            public byte C1;
            public byte C2;
            public byte C3;
            public byte C4;
            public byte C5;
            public byte C6;
            public byte C7;
            public byte C8;
            public byte C9;
            public byte C10;
            public byte C11;
            public byte C12;
            public byte C13;
            public byte C14;
            public byte C15;
            public byte C16;
            public byte C17;
            public byte C18;
            public byte C19;
            public byte C20;
            public byte C21;
            public byte C22;
            public byte C23;
            public byte C24;
            public byte C25;
            public byte C26;
            public byte C27;
            public byte C28;
            public byte C29;
            public byte C30;
            public byte C31;
            public uint InputSpeed;
            public uint OutputSpeed;
        }
    }
}
