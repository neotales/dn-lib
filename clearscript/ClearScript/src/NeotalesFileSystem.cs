namespace Neotales.ClearScript
{

    /// <summary>
    /// Exposes the subset of <c>System.IO</c> that the JavaScript filesystem shim needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A path from the bundle is not contained.</b> <see cref="Resolve(string)"/> resolves a
    /// relative path against the working directory and returns an absolute path, and that is
    /// all it does: a path containing <c>..</c>, a path that is absolute to begin with, or a
    /// path that reaches outside the working directory through a symbolic link is resolved
    /// and then handed to the operating system. There is no root to confine the bundle to, on
    /// purpose or otherwise, and a caller that hands a bundle an untrusted path is handing it
    /// the caller's filesystem access.
    /// </para>
    /// <para>
    /// So the trust boundary is the bundle, not this type. Run a bundle whose inputs you do not
    /// control in a process whose credentials and working directory you have chosen for that
    /// reason: a container, a dedicated user, a directory that holds nothing you would mind
    /// losing. Nothing here inspects the caller's intent, and no member of this type can be
    /// made safe by configuration.
    /// </para>
    /// <para>
    /// Symbolic links are followed where the underlying call follows them, and
    /// <see cref="Stat(string, bool)"/> is the one member that can be asked not to. Every other
    /// member resolves the path and then acts on whatever the path names at the moment of the
    /// call, so a path that is checked and then used is a check and a use against two different
    /// files if the name is replaced in between.
    /// </para>
    /// </remarks>
    public sealed class NeotalesFileSystem
    {
        private readonly string workingDirectory;
        private readonly Dictionary<int, FileStream> handles = [];
        private int nextHandle = 1;

        /// <summary>Initializes a new instance of the <see cref="NeotalesFileSystem"/> class.</summary>
        /// <param name="workingDirectory">The directory used to resolve relative paths.</param>
        public NeotalesFileSystem(string workingDirectory) => this.workingDirectory = workingDirectory;

        /// <summary>Opens a file and returns a handle identifier.</summary>
        /// <param name="path">The file to open.</param>
        /// <param name="flags">Node-compatible open flags.</param>
        /// <returns>The result, carrying the handle on success or the Node-compatible code on failure.</returns>
        public FsResult Open(string path, int flags)
        {
            var full = this.Resolve(path);
            const int oWronly = 1;
            const int oRdwr = 2;
            const int oCreat = 64;
            const int oExcl = 128;
            const int oTrunc = 512;
            const int oAppend = 1024;

            var access = (flags & 3) switch
            {
                oWronly => FileAccess.Write,
                oRdwr => FileAccess.ReadWrite,
                _ => FileAccess.Read,
            };

            var mode = (flags & oAppend) != 0 ? FileMode.Append
                : (flags & oTrunc) != 0 ? FileMode.Truncate
                : (flags & oCreat) != 0
                    ? (flags & oExcl) != 0 ? FileMode.CreateNew : FileMode.OpenOrCreate
                : FileMode.Open;

            try
            {
                var stream = new FileStream(full, mode, access, FileShare.ReadWrite);
                var handle = this.nextHandle++;
                this.handles[handle] = stream;
                return FsResult.Opened(handle);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("open", full, error, (flags & oExcl) != 0 ? "EEXIST" : "EIO");
            }
        }

        /// <summary>Reads bytes from an open handle.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <param name="count">The number of bytes to read.</param>
        /// <param name="position">The absolute position, or <c>-1</c> to use the stream position.</param>
        /// <returns>The result, carrying the bytes read and the number of bytes on success.</returns>
        public FsResult Read(int handle, int count, int position)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("read");
            try
            {
                if (position >= 0)
                    stream.Seek(position, SeekOrigin.Begin);
                var buffer = new byte[count];
                var read = stream.ReadAtLeast(buffer, count, false);
                return FsResult.Bytes(buffer[..read]) with
                {
                    Count = read,
                };
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentException)
            {
                return FsResult.Failure("read", stream.Name, error, "EIO");
            }
        }

        /// <summary>Writes bytes to an open handle.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <param name="base64">The base64 encoded payload.</param>
        /// <param name="position">The absolute position, or <c>-1</c> to use the stream position.</param>
        /// <returns>The result, carrying the number of bytes written on success.</returns>
        public FsResult Write(int handle, string base64, int position)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("write");
            try
            {
                if (position >= 0)
                    stream.Seek(position, SeekOrigin.Begin);
                var bytes = Convert.FromBase64String(base64);
                stream.Write(bytes, 0, bytes.Length);
                return FsResult.Counted(bytes.Length);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentException)
            {
                return FsResult.Failure("write", stream.Name, error, "EIO");
            }
        }

        /// <summary>Closes an open handle.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <returns>The result, which is successful unless the handle could not be disposed.</returns>
        public FsResult Close(int handle)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("close");
            this.handles.Remove(handle);
            try
            {
                stream.Dispose();
                return FsResult.Success();
            }
            catch (IOException error)
            {
                return FsResult.Failure("close", stream.Name, error, "EIO");
            }
        }

        /// <summary>Truncates an open handle to a length.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <param name="length">The new length.</param>
        /// <returns>The result, which is successful when the handle was resized.</returns>
        public FsResult Truncate(int handle, long length)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("ftruncate");
            try
            {
                stream.SetLength(length);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentException)
            {
                return FsResult.Failure("ftruncate", stream.Name, error, "EIO");
            }
        }

        /// <summary>Flushes an open handle to disk.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <returns>The result, which is successful when the data reached the device.</returns>
        public FsResult Sync(int handle)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("fsync");
            try
            {
                stream.Flush(true);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentException)
            {
                return FsResult.Failure("fsync", stream.Name, error, "EIO");
            }
        }

        /// <summary>Reads metadata for an open handle.</summary>
        /// <param name="handle">The handle identifier.</param>
        /// <returns>The result, carrying the stat information for the open handle.</returns>
        public FsResult StatHandle(int handle)
        {
            if (!this.handles.TryGetValue(handle, out var stream))
                return Closed("fstat");
            try
            {
                if (NativeFileStatusReader.IsSupported &&
                    NativeFileStatusReader.TryFStat(stream.SafeFileHandle, out var status) == 0)
                {
                    // An open handle always refers to the file itself, never to a link.
                    return FsResult.StatEntry(FromNative(status) with
                    {
                        IsFile = true,
                        IsSymlink = false,
                    });
                }

                var info = new FileInfo(stream.Name);
                var modified = Milliseconds(info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue);
                var accessed = Milliseconds(info.Exists ? info.LastAccessTimeUtc : DateTime.MinValue);
                return FsResult.StatEntry(Unknown(true, false, false, stream.Length, accessed, modified, modified, modified));
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentException)
            {
                return FsResult.Failure("fstat", stream.Name, error, "EIO");
            }
        }

        /// <summary>Resolves a path against the configured working directory.</summary>
        /// <param name="path">The path to resolve.</param>
        /// <returns>The absolute path.</returns>
        public string Resolve(string path) => Path.GetFullPath(path, this.workingDirectory);

        /// <summary>Determines whether a path exists.</summary>
        /// <param name="path">The path to test.</param>
        /// <returns><c>true</c> when a file or directory exists at the path; otherwise <c>false</c>.</returns>
        public bool Exists(string path) => File.Exists(this.Resolve(path)) || Directory.Exists(this.Resolve(path));

        /// <summary>Verifies that a path is readable, writable, or both.</summary>
        /// <param name="path">The path to check.</param>
        /// <param name="write">Whether write access is required.</param>
        /// <returns>The result, which is successful when the access the caller asked for is permitted.</returns>
        public FsResult Access(string path, bool write)
        {
            var full = this.Resolve(path);
            try
            {
                if (Directory.Exists(full))
                {
                    return FsResult.Success();
                }

                if (!File.Exists(full))
                    throw new FileNotFoundException("File not found.", full);
                if (write)
                {
                    using var stream = new FileStream(full, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                }

                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("access", full, error, "EACCES");
            }
        }

        /// <summary>Reads a file as UTF-8 text.</summary>
        /// <param name="path">The file to read.</param>
        /// <returns>The result, carrying the file text on success.</returns>
        public FsResult ReadText(string path)
        {
            var full = this.Resolve(path);
            try
            {
                return FsResult.TextOf(File.ReadAllText(full));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("readFile", full, error, "EIO");
            }
        }

        /// <summary>Reads a file as raw bytes.</summary>
        /// <param name="path">The file to read.</param>
        /// <returns>The result, carrying the base64 encoded bytes on success.</returns>
        public FsResult ReadBytes(string path)
        {
            var full = this.Resolve(path);
            try
            {
                return FsResult.Bytes(File.ReadAllBytes(full));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("readFile", full, error, "EIO");
            }
        }

        /// <summary>Writes UTF-8 text to a file.</summary>
        /// <param name="path">The file to write.</param>
        /// <param name="text">The text to write.</param>
        /// <param name="append">Whether existing content is kept.</param>
        /// <returns>The result, which is successful when the text was written.</returns>
        public FsResult WriteText(string path, string text, bool append)
        {
            var full = this.Resolve(path);
            try
            {
                if (append)
                    File.AppendAllText(full, text);
                else
                    File.WriteAllText(full, text);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("writeFile", full, error, "EIO");
            }
        }

        /// <summary>Writes raw bytes to a file.</summary>
        /// <param name="path">The file to write.</param>
        /// <param name="base64">The base64 encoded payload.</param>
        /// <param name="append">Whether existing content is kept.</param>
        /// <returns>The result, which is successful when the bytes were written.</returns>
        public FsResult WriteBytes(string path, string base64, bool append)
        {
            var full = this.Resolve(path);
            try
            {
                var bytes = Convert.FromBase64String(base64);
                if (append)
                {
                    using var stream = new FileStream(full, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    stream.Write(bytes, 0, bytes.Length);
                }
                else
                {
                    File.WriteAllBytes(full, bytes);
                }

                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("writeFile", full, error, "EIO");
            }
        }

        /// <summary>Lists the entries of a directory.</summary>
        /// <param name="path">The directory to list.</param>
        /// <returns>The result, carrying the entry names and entries on success.</returns>
        public FsResult ReadDirectory(string path)
        {
            var full = this.Resolve(path);
            try
            {
                var names = Directory.GetFileSystemEntries(full)
                    .Select(Path.GetFileName)
                    .OfType<string>()
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();
                var entries = new FsDirEntry[names.Length];
                for (var index = 0; index < names.Length; index++)
                {
                    var child = Path.Combine(full, names[index]);
                    var isSymlink = Directory.ResolveLinkTarget(child, true) is not null;
                    var isDirectory = new DirectoryInfo(child).Exists;
                    var isFile = new FileInfo(child).Exists;
                    entries[index] = new FsDirEntry(names[index], isFile, isDirectory, isSymlink);
                }

                return FsResult.Directory(names, entries);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("scandir", full, error, "ENOTDIR");
            }
        }

        /// <summary>Creates a directory.</summary>
        /// <param name="path">The directory to create.</param>
        /// <param name="recursive">Whether missing parents are created.</param>
        /// <returns>The result, with <see cref="FsResult.Existed"/> set when the directory was already there.</returns>
        public FsResult MakeDirectory(string path, bool recursive)
        {
            var full = this.Resolve(path);
            try
            {
                var existed = Directory.Exists(full);
                Directory.CreateDirectory(full);
                return existed ? FsResult.Existing() : FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("mkdir", full, error, recursive ? "EIO" : "EEXIST");
            }
        }

        /// <summary>Truncates or extends a file by path.</summary>
        /// <param name="path">The file to resize.</param>
        /// <param name="length">The new length, or <c>0</c> when the length is omitted.</param>
        /// <returns>The result, which is successful when the file was resized.</returns>
        public FsResult TruncateFile(string path, long length)
        {
            var full = this.Resolve(path);
            try
            {
                if (!File.Exists(full))
                    throw new FileNotFoundException("File not found.", full);
                using var stream = new FileStream(full, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                stream.SetLength(length);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("truncate", full, error, "EIO");
            }
        }

        /// <summary>Applies Unix permission bits. Windows hosts accept the call and ignore it.</summary>
        /// <param name="path">The file to change.</param>
        /// <param name="mode">The permission bits.</param>
        /// <returns>The result, which is successful on Unix and on Windows, where the call is ignored.</returns>
        public FsResult ChangeMode(string path, int mode)
        {
            var full = this.Resolve(path);
            if (OperatingSystem.IsWindows())
                return FsResult.Success();
            try
            {
                var current = File.GetUnixFileMode(full);
                var updated = current;
                updated = ApplyMode(updated, mode, UnixFileMode.UserRead, 0b100_000_000, UnixFileMode.UserWrite, 0b010_000_000, UnixFileMode.UserExecute, 0b001_000_000);
                updated = ApplyMode(updated, mode, UnixFileMode.GroupRead, 0b000_100_000, UnixFileMode.GroupWrite, 0b000_010_000, UnixFileMode.GroupExecute, 0b000_001_000);
                updated = ApplyMode(updated, mode, UnixFileMode.OtherRead, 0b000_000_100, UnixFileMode.OtherWrite, 0b000_000_010, UnixFileMode.OtherExecute, 0b000_000_001);
                File.SetUnixFileMode(full, updated);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("chmod", full, error, "EPERM");
            }
        }

        /// <summary>Records a change-ownership request. Ownership changes are not supported.</summary>
        /// <param name="path">The file to change.</param>
        /// <param name="uid">The requested user identifier, or <c>-1</c> to keep the owner.</param>
        /// <param name="gid">The requested group identifier, or <c>-1</c> to keep the group.</param>
        /// <returns>The result, which reports <c>EPERM</c> for any ownership change this host does not perform.</returns>
        public FsResult ChangeOwner(string path, int uid, int gid)
        {
            var full = this.Resolve(path);
            try
            {
                if (!File.Exists(full) && !Directory.Exists(full))
                    throw new FileNotFoundException("File not found.", full);
                return uid < 0 && gid < 0 ? FsResult.Success() : FsResult.Failure("chown", full, new UnauthorizedAccessException("Changing ownership is not supported by this host."), "EPERM");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("chown", full, error, "EPERM");
            }
        }

        /// <summary>Creates a hard link.</summary>
        /// <param name="from">The existing path.</param>
        /// <param name="to">The new link path.</param>
        /// <returns>The result, which is successful on Unix and reports <c>ENOSYS</c> on Windows.</returns>
        public FsResult CreateHardLink(string from, string to)
        {
            var source = this.Resolve(from);
            var target = this.Resolve(to);
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    return FsResult.Failure(
                        "link",
                        source,
                        new NotSupportedException("Hard links are not supported on this host."),
                        "ENOSYS");
                }

                if (PInvoke.Link(source, target) != 0)
                {
                    return FsResult.Failure("link", source, new IOException("link failed"), "EEXIST");
                }

                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("link", source, error, "EXDEV");
            }
        }

        /// <summary>Updates access and modification times.</summary>
        /// <param name="path">The file to change.</param>
        /// <param name="accessMs">The access time in milliseconds since the Unix epoch.</param>
        /// <param name="modifiedMs">The modification time in milliseconds since the Unix epoch.</param>
        /// <returns>The result, which is successful when both timestamps were written.</returns>
        public FsResult SetTimes(string path, double accessMs, double modifiedMs)
        {
            var full = this.Resolve(path);
            try
            {
                File.SetLastWriteTimeUtc(full, DateTime.UnixEpoch.AddMilliseconds(modifiedMs));
                if (accessMs >= 0)
                    File.SetLastAccessTimeUtc(full, DateTime.UnixEpoch.AddMilliseconds(accessMs));
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("utimes", full, error, "EPERM");
            }
        }

        /// <summary>Removes a file.</summary>
        /// <param name="path">The file to remove.</param>
        /// <returns>The result, which is successful when the file was removed or was not there.</returns>
        public FsResult RemoveFile(string path)
        {
            var full = this.Resolve(path);
            try
            {
                File.Delete(full);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("unlink", full, error, "EISDIR");
            }
        }

        /// <summary>Removes a file or directory.</summary>
        /// <param name="path">The entry to remove.</param>
        /// <param name="recursive">Whether directories are removed recursively.</param>
        /// <param name="force">Whether a missing entry is treated as success.</param>
        /// <returns>The result, which is successful when the entry was removed or, when <c>force</c> is set, was absent.</returns>
        public FsResult Remove(string path, bool recursive, bool force)
        {
            var full = this.Resolve(path);
            try
            {
                if (Directory.Exists(full))
                {
                    if (!recursive)
                        Directory.Delete(full, false);
                    else
                        Directory.Delete(full, true);
                    return FsResult.Success();
                }

                if (File.Exists(full))
                {
                    File.Delete(full);
                    return FsResult.Success();
                }

                if (force)
                    return FsResult.Success();
                throw new FileNotFoundException("File not found.", full);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("rm", full, error, "ENOTEMPTY");
            }
        }

        /// <summary>Renames or moves a path.</summary>
        /// <param name="from">The source path.</param>
        /// <param name="to">The destination path.</param>
        /// <returns>The result, which is successful when the entry was moved.</returns>
        public FsResult Rename(string from, string to)
        {
            var source = this.Resolve(from);
            var target = this.Resolve(to);
            try
            {
                if (Directory.Exists(source))
                    Directory.Move(source, target);
                else
                    File.Move(source, target, true);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("rename", source, error, "EXDEV");
            }
        }

        /// <summary>Copies a file.</summary>
        /// <param name="from">The source file.</param>
        /// <param name="to">The destination file.</param>
        /// <param name="overwrite">Whether an existing destination is replaced.</param>
        /// <returns>The result, which is successful when the file was copied.</returns>
        public FsResult CopyFile(string from, string to, bool overwrite)
        {
            var source = this.Resolve(from);
            var target = this.Resolve(to);
            try
            {
                File.Copy(source, target, overwrite);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("copyFile", source, error, "EXDEV");
            }
        }

        /// <summary>Reads metadata for a path.</summary>
        /// <param name="path">The path to inspect.</param>
        /// <param name="followLinks">Whether symbolic links are followed.</param>
        /// <returns>The result, carrying the stat information on success.</returns>
        public FsResult Stat(string path, bool followLinks)
        {
            var full = this.Resolve(path);
            if (NativeFileStatusReader.IsSupported)
            {
                var code = followLinks
                    ? NativeFileStatusReader.TryStat(full, out var status)
                    : NativeFileStatusReader.TryLStat(full, out status);
                if (code == 0)
                    return FsResult.StatEntry(FromNative(status));
                if (code == NativeErrno.ENOENT)
                    throw new FileNotFoundException("File not found.", full);
                if (code == NativeErrno.EACCES)
                    throw new UnauthorizedAccessException(full);
            }

            try
            {
                var linkTarget = Directory.ResolveLinkTarget(full, true);
                var isSymlink = linkTarget is not null;
                var effective = isSymlink && followLinks ? linkTarget?.FullName ?? full : full;
                if (Directory.Exists(effective))
                    return FsResult.StatEntry(DescribeDirectory(new DirectoryInfo(effective), isSymlink));
                var file = new FileInfo(effective);
                if (!file.Exists)
                    throw new FileNotFoundException("File not found.", full);
                return FsResult.StatEntry(DescribeFile(file, isSymlink));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("stat", full, error, "EIO");
            }
        }

        /// <summary>Resolves symbolic links in a path.</summary>
        /// <param name="path">The path to resolve.</param>
        /// <returns>The result, carrying the resolved path on success.</returns>
        public FsResult RealPath(string path)
        {
            var full = this.Resolve(path);
            try
            {
                var target = Directory.ResolveLinkTarget(full, true);
                return FsResult.TextOf(target?.FullName ?? full);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("realpath", full, error, "ENOENT");
            }
        }

        /// <summary>
        /// Creates a symbolic link, storing the target literally.
        ///
        /// The target is not resolved, so a relative link behaves the way it does on Node and
        /// reads back through <see cref="ReadLink"/> unchanged.
        /// </summary>
        /// <param name="target">The link target, stored as given.</param>
        /// <param name="path">The link path.</param>
        /// <returns>The result, which is successful when the link was created.</returns>
        public FsResult CreateSymlink(string target, string path)
        {
            var full = this.Resolve(path);
            try
            {
                Directory.CreateSymbolicLink(full, target);
                return FsResult.Success();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("symlink", full, error, "EEXIST");
            }
        }

        /// <summary>
        /// Reads the target of a symbolic link exactly as it was stored.
        ///
        /// Node returns the literal target, which may be relative, and raises <c>EINVAL</c> when the
        /// path is not a symbolic link. The stored target is used rather than a resolved path so a
        /// relative link reads back identically.
        /// </summary>
        /// <param name="path">The link path.</param>
        /// <returns>The result, carrying the stored target, or <c>EINVAL</c> when the path is not a link.</returns>
        public FsResult ReadLink(string path)
        {
            var full = this.Resolve(path);
            try
            {
                var target = Directory.Exists(full)
                    ? new DirectoryInfo(full).LinkTarget
                    : new FileInfo(full).LinkTarget;
                if (target is null)
                {
                    return FsResult.Failure(
                        "readlink",
                        full,
                        new ArgumentException("The path is not a symbolic link.", nameof(path)),
                        "EINVAL");
                }

                return FsResult.TextOf(target);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("readlink", full, error, "EINVAL");
            }
        }

        /// <summary>Creates a uniquely named temporary directory.</summary>
        /// <param name="prefix">The directory name prefix.</param>
        /// <returns>The result, carrying the path of the new directory on success.</returns>
        public FsResult MakeTempDirectory(string prefix)
        {
            try
            {
                var path = Path.Combine(this.workingDirectory, $"{prefix}{Guid.NewGuid():N}");
                Directory.CreateDirectory(path);
                return FsResult.TextOf(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return FsResult.Failure("mkdtemp", this.workingDirectory, error, "EIO");
            }
        }

        /// <summary>Builds a status record for hosts that cannot report the Unix fields.</summary>
        /// <param name="isFile">Whether the entry is a regular file.</param>
        /// <param name="isDirectory">Whether the entry is a directory.</param>
        /// <param name="isSymlink">Whether the entry is a symbolic link.</param>
        /// <param name="size">The size in bytes.</param>
        /// <param name="atimeMs">The last access time in milliseconds since the Unix epoch.</param>
        /// <param name="mtimeMs">The last write time in milliseconds since the Unix epoch.</param>
        /// <param name="ctimeMs">The metadata change time in milliseconds since the Unix epoch.</param>
        /// <param name="birthtimeMs">The creation time in milliseconds since the Unix epoch.</param>
        /// <returns>
        /// A record whose Unix identity fields are <c>-1</c> and whose mode is <c>0</c>, so a
        /// consumer can tell an unknown value from a real zero.
        /// </returns>
        private static FsStat Unknown(
            bool isFile,
            bool isDirectory,
            bool isSymlink,
            long size,
            double atimeMs,
            double mtimeMs,
            double ctimeMs,
            double birthtimeMs) =>
            new(
                isFile,
                isDirectory,
                isSymlink,
                isBlockDevice: false,
                isCharacterDevice: false,
                isFifo: false,
                isSocket: false,
                size,
                mode: 0,
                dev: -1,
                ino: -1,
                uid: -1,
                gid: -1,
                nlink: -1,
                rdev: -1,
                blksize: -1,
                blocks: -1,
                atimeMs,
                mtimeMs,
                ctimeMs,
                birthtimeMs);

        /// <summary>Builds the result for a handle that is not open.</summary>
        /// <param name="syscall">The name of the operation the caller attempted.</param>
        /// <returns>A failed result carrying the <c>EBADF</c> code.</returns>
        private static FsResult Closed(string syscall) =>
            new(false, "EBADF", syscall, null, "Bad file descriptor");

        /// <summary>Converts native status into the reported shape, including the file type.</summary>
        /// <param name="status">The value returned by <c>stat(2)</c>.</param>
        /// <returns>The stat information in the shape the shim reports.</returns>
        private static FsStat FromNative(NativeFileStatus status)
        {
            const int ifmt = 0xF000;
            var type = status.Mode & ifmt;
            var birthtimeMs = status.BirthTime > 0
                ? Nanoseconds(status.BirthTime, status.BirthTimeNsec)
                : Nanoseconds(status.CTime, status.CTimeNsec);

            // The 120-byte status record has no link count, block size, or block count, so those
            // three stay unknown rather than being a plausible-looking default. Two hard links are
            // still distinguishable through a shared inode.
            return new FsStat(
                isFile: type == 0x8000,
                isDirectory: type == 0x4000,
                isSymlink: type == 0xA000,
                isBlockDevice: type == 0x6000,
                isCharacterDevice: type == 0x2000,
                isFifo: type == 0x1000,
                isSocket: type == 0xC000,
                size: status.Size,
                mode: status.Mode,
                dev: status.Dev,
                ino: status.Ino,
                uid: (int)status.Uid,
                gid: (int)status.Gid,
                nlink: -1,
                rdev: -1,
                blksize: -1,
                blocks: -1,
                atimeMs: Nanoseconds(status.ATime, status.ATimeNsec),
                mtimeMs: Nanoseconds(status.MTime, status.MTimeNsec),
                ctimeMs: Nanoseconds(status.CTime, status.CTimeNsec),
                birthtimeMs);
        }

        /// <summary>Combines a Unix timestamp and its nanosecond remainder into milliseconds.</summary>
        /// <param name="seconds">The whole seconds since the Unix epoch.</param>
        /// <param name="nanoseconds">The nanosecond remainder.</param>
        /// <returns>The value in milliseconds since the Unix epoch.</returns>
        private static double Nanoseconds(long seconds, long nanoseconds) =>
            (seconds * 1000d) + (nanoseconds / 1_000_000d);

        /// <summary>Applies one group of permission bits to a Unix file mode.</summary>
        /// <param name="current">The mode to change.</param>
        /// <param name="mode">The requested mode, in the same <c>chmod</c> layout Node uses.</param>
        /// <param name="read">The read bit to set or clear.</param>
        /// <param name="readBit">The read bit's position in <paramref name="mode"/>.</param>
        /// <param name="write">The write bit to set or clear.</param>
        /// <param name="writeBit">The write bit's position in <paramref name="mode"/>.</param>
        /// <param name="execute">The execute bit to set or clear.</param>
        /// <param name="executeBit">The execute bit's position in <paramref name="mode"/>.</param>
        /// <returns>The mode with those three bits applied.</returns>
        private static UnixFileMode ApplyMode(
            UnixFileMode current,
            int mode,
            UnixFileMode read,
            int readBit,
            UnixFileMode write,
            int writeBit,
            UnixFileMode execute,
            int executeBit)
        {
            var updated = current;
            if ((mode & readBit) != 0)
                updated |= read;
            else
                updated &= ~read;
            if ((mode & writeBit) != 0)
                updated |= write;
            else
                updated &= ~write;
            if ((mode & executeBit) != 0)
                updated |= execute;
            else
                updated &= ~execute;
            return updated;
        }

        /// <summary>Describes a file from the metadata <see cref="FileInfo"/> can report.</summary>
        /// <param name="file">The file to describe.</param>
        /// <param name="isSymlink">Whether the entry the caller asked about is a symbolic link.</param>
        /// <returns>The stat information, with the Unix identity fields unknown.</returns>
        private static FsStat DescribeFile(FileInfo file, bool isSymlink) =>
            Unknown(
                file.Exists,
                isDirectory: false,
                isSymlink,
                file.Exists ? file.Length : 0,
                Milliseconds(file.Exists ? file.LastAccessTimeUtc : DateTime.MinValue),
                Milliseconds(file.Exists ? file.LastWriteTimeUtc : DateTime.MinValue),
                Milliseconds(file.Exists ? file.LastWriteTimeUtc : DateTime.MinValue),
                Milliseconds(file.Exists ? file.CreationTimeUtc : DateTime.MinValue))
            with
            {
                Mode = ModeOf(file),
            };

        /// <summary>Describes a directory from the metadata <see cref="DirectoryInfo"/> can report.</summary>
        /// <param name="directory">The directory to describe.</param>
        /// <param name="isSymlink">Whether the entry the caller asked about is a symbolic link.</param>
        /// <returns>The stat information, with the Unix identity fields unknown.</returns>
        private static FsStat DescribeDirectory(DirectoryInfo directory, bool isSymlink) =>
            Unknown(
                isFile: false,
                isDirectory: directory.Exists,
                isSymlink,
                size: 0,
                Milliseconds(directory.Exists ? directory.LastAccessTimeUtc : DateTime.MinValue),
                Milliseconds(directory.Exists ? directory.LastWriteTimeUtc : DateTime.MinValue),
                Milliseconds(directory.Exists ? directory.LastWriteTimeUtc : DateTime.MinValue),
                Milliseconds(directory.Exists ? directory.CreationTimeUtc : DateTime.MinValue))
            with
            {
                Mode = ModeOf(directory),
            };

        /// <summary>Reads the Unix permission bits of an entry, or <c>0</c> when the host has none.</summary>
        /// <param name="info">The entry to read.</param>
        /// <returns>The permission bits in the <c>chmod</c> layout, or <c>0</c> on Windows.</returns>
        private static int ModeOf(FileSystemInfo info)
        {
            if (OperatingSystem.IsWindows())
                return 0;
            try
            {
                var mode = File.GetUnixFileMode(info.FullName);
                var value = 0;
                if (mode.HasFlag(UnixFileMode.UserRead))
                    value |= 0b100_000_000;
                if (mode.HasFlag(UnixFileMode.UserWrite))
                    value |= 0b010_000_000;
                if (mode.HasFlag(UnixFileMode.UserExecute))
                    value |= 0b001_000_000;
                if (mode.HasFlag(UnixFileMode.GroupRead))
                    value |= 0b000_100_000;
                if (mode.HasFlag(UnixFileMode.GroupWrite))
                    value |= 0b000_010_000;
                if (mode.HasFlag(UnixFileMode.GroupExecute))
                    value |= 0b000_001_000;
                if (mode.HasFlag(UnixFileMode.OtherRead))
                    value |= 0b000_000_100;
                if (mode.HasFlag(UnixFileMode.OtherWrite))
                    value |= 0b000_000_010;
                if (mode.HasFlag(UnixFileMode.OtherExecute))
                    value |= 0b000_000_001;
                return value;
            }
            catch (IOException)
            {
                return 0;
            }
            catch (UnauthorizedAccessException)
            {
                return 0;
            }
        }

        /// <summary>Converts a UTC timestamp into milliseconds since the Unix epoch.</summary>
        /// <param name="value">The timestamp, or <see cref="DateTime.MinValue"/> when there is none.</param>
        /// <returns>The milliseconds, or <c>0</c> when the value is <see cref="DateTime.MinValue"/>.</returns>
        private static double Milliseconds(DateTime value) =>
            value == DateTime.MinValue ? 0 : (value - DateTime.UnixEpoch).TotalMilliseconds;
    }
}
