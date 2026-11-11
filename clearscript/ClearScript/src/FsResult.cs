namespace Neotales.ClearScript
{

    /// <summary>
    /// The result of a filesystem operation. Failures are reported as data so the JavaScript
    /// shim can raise Node-compatible errors with <c>code</c>, <c>syscall</c>, and <c>path</c>.
    /// </summary>
    public sealed record FsResult
    {
        /// <summary>Initializes a new instance of the <see cref="FsResult"/> class.</summary>
        /// <param name="ok">Whether the operation succeeded.</param>
        /// <param name="code">The Node-compatible error code, or <c>null</c> on success.</param>
        /// <param name="syscall">The name of the failed operation, or <c>null</c> on success.</param>
        /// <param name="path">The path involved in the failure, or <c>null</c> on success.</param>
        /// <param name="message">The failure message, or <c>null</c> on success.</param>
        internal FsResult(bool ok, string? code, string? syscall, string? path, string? message)
        {
            this.Ok = ok;
            this.Code = code;
            this.Syscall = syscall;
            this.Path = path;
            this.Message = message;
        }

        /// <summary>Gets a value indicating whether the operation succeeded.</summary>
        public bool Ok
        {
            get;
        }

        /// <summary>Gets the Node-compatible error code, such as <c>ENOENT</c>.</summary>
        public string? Code
        {
            get;
        }

        /// <summary>Gets the name of the failed operation.</summary>
        public string? Syscall
        {
            get;
        }

        /// <summary>Gets the path involved in the failure.</summary>
        public string? Path
        {
            get;
        }

        /// <summary>Gets the failure message.</summary>
        public string? Message
        {
            get;
        }

        /// <summary>Gets the text payload, when the operation returned text.</summary>
        public string? Text
        {
            get; init;
        }

        /// <summary>Gets the base64 payload, when the operation returned bytes.</summary>
        public string? Base64
        {
            get; init;
        }

        /// <summary>Gets the directory entry names.</summary>
        public string[]? Names
        {
            get; init;
        }

        /// <summary>Gets the directory entries.</summary>
        public FsDirEntry[]? Entries
        {
            get; init;
        }

        /// <summary>Gets the stat information.</summary>
        public FsStat? Stat
        {
            get; init;
        }

        /// <summary>Gets the open file handle identifier.</summary>
        public int Handle
        {
            get; init;
        }

        /// <summary>Gets the number of bytes affected by the operation.</summary>
        public int Count
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the target already existed.</summary>
        public bool Existed
        {
            get; init;
        }

        /// <summary>Gets a result that carries no payload.</summary>
        /// <returns>A successful result.</returns>
        internal static FsResult Success() => new(true, null, null, null, null);

        /// <summary>Gets a result that carries a text payload.</summary>
        /// <param name="value">The text payload.</param>
        /// <returns>A successful result carrying <paramref name="value"/>.</returns>
        internal static FsResult TextOf(string value) => new(true, null, null, null, null) { Text = value };

        /// <summary>Gets a result that carries a byte payload.</summary>
        /// <param name="value">The bytes to carry, base64 encoded.</param>
        /// <returns>A successful result carrying the encoded bytes.</returns>
        internal static FsResult Bytes(byte[] value) =>
            new(true, null, null, null, null)
            {
                Base64 = Convert.ToBase64String(value),
            };

        /// <summary>Gets a result that carries a directory listing.</summary>
        /// <param name="names">The entry names.</param>
        /// <param name="entries">The entries, in the same order as the names.</param>
        /// <returns>A successful result carrying the listing.</returns>
        internal static FsResult Directory(string[] names, FsDirEntry[] entries) =>
            new(true, null, null, null, null)
            {
                Names = names,
                Entries = entries,
            };

        /// <summary>Gets a result that carries stat information.</summary>
        /// <param name="stat">The stat information.</param>
        /// <returns>A successful result carrying the stat information.</returns>
        internal static FsResult StatEntry(FsStat stat) => new(true, null, null, null, null) { Stat = stat };

        /// <summary>Gets a result that carries an open handle identifier.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <returns>A successful result carrying the handle.</returns>
        internal static FsResult Opened(int handle) => new(true, null, null, null, null) { Handle = handle };

        /// <summary>Gets a result that carries a byte count.</summary>
        /// <param name="count">The number of bytes affected.</param>
        /// <returns>A successful result carrying the count.</returns>
        internal static FsResult Counted(int count) => new(true, null, null, null, null) { Count = count };

        /// <summary>Gets a result that reports the target already existed.</summary>
        /// <returns>A successful result with <see cref="Existed"/> set.</returns>
        internal static FsResult Existing() => new(true, null, null, null, null) { Existed = true };

        /// <summary>Gets a result that reports a failure as data rather than as an exception.</summary>
        /// <param name="syscall">The name of the failed operation.</param>
        /// <param name="path">The path involved in the failure.</param>
        /// <param name="error">The exception the operation raised.</param>
        /// <param name="fallbackCode">The code to use when the exception does not map to one.</param>
        /// <returns>A failed result carrying the mapped code and the failure message.</returns>
        internal static FsResult Failure(string syscall, string? path, Exception error, string fallbackCode) =>
            new(false, FsErrorCode.Map(error, fallbackCode), syscall, path, error.Message);
    }

    /// <summary>
    /// A single directory entry returned by <see cref="NeotalesFileSystem.ReadDirectory"/>.
    /// </summary>
    public sealed class FsDirEntry(string name, bool isFile, bool isDirectory, bool isSymlink)
    {
        /// <summary>Gets the entry name.</summary>
        public string Name { get; } = name;

        /// <summary>Gets a value indicating whether the entry is a regular file.</summary>
        public bool IsFile { get; } = isFile;

        /// <summary>Gets a value indicating whether the entry is a directory.</summary>
        public bool IsDirectory { get; init; } = isDirectory;

        /// <summary>Gets a value indicating whether the entry is a symbolic link.</summary>
        public bool IsSymlink { get; init; } = isSymlink;
    }

    /// <summary>
    /// Stat information for a filesystem entry.
    /// </summary>
    public sealed record FsStat
    {
        /// <summary>Initializes a new instance of the <see cref="FsStat"/> class.</summary>
        /// <param name="isFile">Whether the entry is a regular file.</param>
        /// <param name="isDirectory">Whether the entry is a directory.</param>
        /// <param name="isSymlink">Whether the entry is a symbolic link.</param>
        /// <param name="isBlockDevice">Whether the entry is a block device.</param>
        /// <param name="isCharacterDevice">Whether the entry is a character device.</param>
        /// <param name="isFifo">Whether the entry is a FIFO.</param>
        /// <param name="isSocket">Whether the entry is a socket.</param>
        /// <param name="size">The size in bytes.</param>
        /// <param name="mode">The Unix mode, or <c>0</c> when unknown.</param>
        /// <param name="dev">The device identifier, or <c>-1</c> when unknown.</param>
        /// <param name="ino">The inode number, or <c>-1</c> when unknown.</param>
        /// <param name="uid">The owning user identifier, or <c>-1</c> when unknown.</param>
        /// <param name="gid">The owning group identifier, or <c>-1</c> when unknown.</param>
        /// <param name="nlink">The number of hard links, or <c>-1</c> when unknown.</param>
        /// <param name="rdev">The special file device identifier, or <c>-1</c> for ordinary entries.</param>
        /// <param name="blksize">The preferred I/O block size, or <c>-1</c> when unknown.</param>
        /// <param name="blocks">The number of allocated blocks, or <c>-1</c> when unknown.</param>
        /// <param name="atimeMs">The last access time in milliseconds since the Unix epoch.</param>
        /// <param name="mtimeMs">The last write time in milliseconds since the Unix epoch.</param>
        /// <param name="ctimeMs">The metadata change time in milliseconds since the Unix epoch.</param>
        /// <param name="birthtimeMs">The creation time in milliseconds since the Unix epoch.</param>
        internal FsStat(
            bool isFile,
            bool isDirectory,
            bool isSymlink,
            bool isBlockDevice,
            bool isCharacterDevice,
            bool isFifo,
            bool isSocket,
            long size,
            int mode,
            long dev,
            long ino,
            int uid,
            int gid,
            long nlink,
            long rdev,
            long blksize,
            long blocks,
            double atimeMs,
            double mtimeMs,
            double ctimeMs,
            double birthtimeMs)
        {
            this.IsFile = isFile;
            this.IsDirectory = isDirectory;
            this.IsSymlink = isSymlink;
            this.IsBlockDevice = isBlockDevice;
            this.IsCharacterDevice = isCharacterDevice;
            this.IsFifo = isFifo;
            this.IsSocket = isSocket;
            this.Size = size;
            this.Mode = mode;
            this.Dev = dev;
            this.Ino = ino;
            this.Uid = uid;
            this.Gid = gid;
            this.Nlink = nlink;
            this.Rdev = rdev;
            this.Blksize = blksize;
            this.Blocks = blocks;
            this.AtimeMs = atimeMs;
            this.MtimeMs = mtimeMs;
            this.CtimeMs = ctimeMs;
            this.BirthtimeMs = birthtimeMs;
        }

        /// <summary>Gets a value indicating whether the entry is a regular file.</summary>
        public bool IsFile
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a directory.</summary>
        public bool IsDirectory
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a symbolic link.</summary>
        public bool IsSymlink
        {
            get; init;
        }

        /// <summary>Gets the entry size in bytes.</summary>
        public long Size
        {
            get; init;
        }

        /// <summary>Gets the Unix mode, including the file type in the high bits, or <c>0</c> on Windows.</summary>
        public int Mode
        {
            get; init;
        }

        /// <summary>
        /// Gets the device identifier the entry lives on, or <c>-1</c> when the host cannot report
        /// it. Real on Unix, where it comes from <c>stat(2)</c>.
        /// </summary>
        public long Dev
        {
            get; init;
        }

        /// <summary>
        /// Gets the inode number, or <c>-1</c> when the host cannot report it. This is what
        /// distinguishes two hard links to the same file, so it matters for deduplication.
        /// </summary>
        public long Ino
        {
            get; init;
        }

        /// <summary>Gets the owning user identifier, or <c>-1</c> when unknown.</summary>
        public int Uid
        {
            get; init;
        }

        /// <summary>Gets the owning group identifier, or <c>-1</c> when unknown.</summary>
        public int Gid
        {
            get; init;
        }

        /// <summary>Gets the number of hard links to the entry, or <c>-1</c> when unknown.</summary>
        public long Nlink
        {
            get; init;
        }

        /// <summary>Gets the device identifier for a special file, or <c>-1</c> for ordinary entries.</summary>
        public long Rdev
        {
            get; init;
        }

        /// <summary>Gets the preferred I/O block size, or <c>-1</c> when unknown.</summary>
        public long Blksize
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of allocated 512-byte blocks. This differs from
        /// <see cref="Size"/> for sparse and compressed files.
        /// </summary>
        public long Blocks
        {
            get; init;
        }

        /// <summary>Gets the last access time in milliseconds since the Unix epoch.</summary>
        public double AtimeMs
        {
            get; init;
        }

        /// <summary>Gets the last write time in milliseconds since the Unix epoch.</summary>
        public double MtimeMs
        {
            get; init;
        }

        /// <summary>Gets the metadata change time in milliseconds since the Unix epoch.</summary>
        public double CtimeMs
        {
            get; init;
        }

        /// <summary>Gets the creation time in milliseconds since the Unix epoch.</summary>
        public double BirthtimeMs
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a block device.</summary>
        public bool IsBlockDevice
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a character device.</summary>
        public bool IsCharacterDevice
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a FIFO.</summary>
        public bool IsFifo
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the entry is a socket.</summary>
        public bool IsSocket
        {
            get; init;
        }
    }

    /// <summary>
    /// Maps .NET exceptions to Node-compatible error codes.
    /// </summary>
    internal static class FsErrorCode
    {
        /// <summary>Maps a .NET exception to a Node-compatible error code.</summary>
        /// <param name="error">The exception to map.</param>
        /// <param name="fallback">The code to return when the exception is not one this host names.</param>
        /// <returns>The Node-compatible error code.</returns>
        internal static string Map(Exception error, string fallback) => error switch
        {
            FileNotFoundException => "ENOENT",
            DirectoryNotFoundException => "ENOENT",
            UnauthorizedAccessException => "EACCES",
            PathTooLongException => "ENAMETOOLONG",
            NotSupportedException => "ENOTSUP",
            ArgumentException => "EINVAL",
            IOException => fallback,
            _ => fallback,
        };
    }
}
