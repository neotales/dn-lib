using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Neotales.Docker
{

    /// <summary>
    /// Files copied into <c>contexts/tls/&lt;hash&gt;/docker</c>.
    /// </summary>
    /// <param name="CaFile">
    /// CA certificate file. Stored as <c>ca.pem</c>.
    /// </param>
    /// <param name="CertificateFile">
    /// Client certificate file. Stored as <c>cert.pem</c>.
    /// </param>
    /// <param name="KeyFile">
    /// Client key file. Stored as <c>key.pem</c>.
    /// </param>
    public sealed record DockerContextTlsFiles(
        string? CaFile,
        string? CertificateFile,
        string? KeyFile);

    /// <summary>
    /// Creates, updates, removes, selects, exports, and imports Docker contexts.
    /// </summary>
    /// <remarks>
    /// Metadata is stored at
    /// <c>&lt;config&gt;/contexts/meta/&lt;sha256&gt;/meta.json</c> and TLS
    /// material at <c>&lt;config&gt;/contexts/tls/&lt;sha256&gt;/docker</c>.
    /// The directory name is the lowercase hex SHA-256 of the UTF-8 context
    /// name, matching the Docker CLI. <c>default</c> is not a directory.
    /// Reads go through <see cref="DockerContextResolver"/> so existing
    /// contexts stay loadable.
    /// </remarks>
    public static class DockerContextStore
    {
        private const long MaxArchiveEntryBytes = 10L * 1024L * 1024L;

        private const long MaxArchiveBytes = 50L * 1024L * 1024L;

        private const int MaxArchiveEntries = 1024;

        private static readonly JsonSerializerOptions jsonOptions = new()
        {
            WriteIndented = true,
            NewLine = "\n",
        };

        private static readonly UnixFileMode metaMode =
            UnixFileMode.UserRead
            | UnixFileMode.UserWrite
            | UnixFileMode.GroupRead
            | UnixFileMode.OtherRead;

        private static readonly UnixFileMode tlsFileMode =
            UnixFileMode.UserRead | UnixFileMode.UserWrite;

        private static readonly UnixFileMode tlsDirectoryMode =
            UnixFileMode.UserRead
            | UnixFileMode.UserWrite
            | UnixFileMode.UserExecute;

        /// <summary>
        /// Creates a context. <paramref name="skipTlsVerify"/> is refused so the file is not written
        /// for a context the reader cannot load.
        /// </summary>
        /// <param name="name">
        /// The Compose attribute name, or the name of the resource the value belongs to.
        /// </param>
        /// <param name="endpoint">
        /// The Docker endpoint the context points at, or null to keep the current one.
        /// </param>
        /// <param name="description">
        /// The human-readable description stored with the context.
        /// </param>
        /// <param name="skipTlsVerify">
        /// Whether the context is written without a TLS verification setting, which this overload
        /// refuses so the reader can always load what was written.
        /// </param>
        /// <param name="fromContext">
        /// The context whose Docker credentials are copied, or null to use the default ones.
        /// </param>
        /// <param name="tls">
        /// The TLS material for the context, or null to keep the current one.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        public static void Create(
            string name,
            string? endpoint,
            string? description,
            bool skipTlsVerify,
            string? fromContext,
            DockerContextTlsFiles? tls,
            DockerContextResolverOptions? options = null)
        {
            RequireName(name, allowDefault: false);
            RefuseSkipTls(name, skipTlsVerify);
            RequireTlsSources(tls);
            if (string.IsNullOrWhiteSpace(endpoint))
                endpoint = null;

            if (string.IsNullOrWhiteSpace(fromContext))
                fromContext = null;

            DockerContextResolverOptions resolved = ResolveOptions(options);
            string configDirectory = GetConfigDirectory(resolved);
            if (File.Exists(MetadataPath(configDirectory, name)))
            {
                throw new DockerConfigurationException(
                    $"context \"{name}\" already exists");
            }

            JsonObject metadata = fromContext is null
                ? NewMetadata(name, RequireEndpoint(endpoint), description)
                : CopyMetadata(
                    configDirectory,
                    fromContext,
                    name,
                    endpoint,
                    description);
            try
            {
                WriteJson(MetadataPath(configDirectory, name), metadata);
                if (fromContext is not null)
                    CopyDockerTls(configDirectory, fromContext, name);

                WriteProvidedTls(configDirectory, name, tls);
            }
            catch
            {
                DeleteStorage(configDirectory, name);
                throw;
            }
        }

        /// <summary>
        /// Updates endpoint, description, or TLS material on an existing context. Null arguments are
        /// left unchanged. Skip-TLS remains unsupported.
        /// </summary>
        /// <param name="name">
        /// The Compose attribute name, or the name of the resource the value belongs to.
        /// </param>
        /// <param name="endpoint">
        /// The Docker endpoint the context points at, or null to keep the current one.
        /// </param>
        /// <param name="description">
        /// The human-readable description stored with the context.
        /// </param>
        /// <param name="tls">
        /// The TLS material for the context, or null to keep the current one.
        /// </param>
        /// <param name="skipTlsVerify">
        /// Whether the context is written without a TLS verification setting, which this overload
        /// refuses so the reader can always load what was written.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        public static void Update(
            string name,
            string? endpoint = null,
            string? description = null,
            DockerContextTlsFiles? tls = null,
            bool? skipTlsVerify = null,
            DockerContextResolverOptions? options = null)
        {
            RequireName(name, allowDefault: false);
            if (skipTlsVerify is true)
                RefuseSkipTls(name, skip: true);

            RequireTlsSources(tls);
            if (string.IsNullOrWhiteSpace(endpoint))
                endpoint = null;
            else
                endpoint = RequireEndpoint(endpoint);

            string configDirectory = GetConfigDirectory(ResolveOptions(options));
            string metadataPath = MetadataPath(configDirectory, name);
            if (!File.Exists(metadataPath))
                throw Missing(name);

            if (endpoint is null
                && description is null
                && tls is null
                && skipTlsVerify is null)
            {
                return;
            }

            JsonObject metadata = ReadObject(metadataPath);
            if (endpoint is not null || skipTlsVerify is false)
            {
                JsonObject docker = EnsureDockerEndpoint(metadata);
                if (endpoint is not null)
                    docker["Host"] = endpoint;

                if (skipTlsVerify is false || endpoint is not null)
                    docker["SkipTLSVerify"] = false;
            }

            if (description is not null)
                SetDescription(metadata, description);

            if (RequestsSkipTls(metadata))
                RefuseSkipTls(name, skip: true);

            WriteJson(metadataPath, metadata);
            WriteProvidedTls(configDirectory, name, tls);
        }

        /// <summary>
        /// Deletes the context metadata directory and TLS directory.
        /// <c>default</c> is refused and no config file is deleted.
        /// </summary>
        /// <param name="name">The context name.</param>
        /// <param name="options">Config directory and environment policy.</param>
        public static void Remove(
            string name,
            DockerContextResolverOptions? options = null)
        {
            if (string.Equals(name, "default", StringComparison.Ordinal))
            {
                throw new DockerConfigurationException(
                    "context \"default\" cannot be removed");
            }

            RequireName(name, allowDefault: false);
            string configDirectory = GetConfigDirectory(ResolveOptions(options));
            if (!File.Exists(MetadataPath(configDirectory, name)))
                throw Missing(name);

            DeleteStorage(configDirectory, name);
        }

        /// <summary>
        /// Sets <c>currentContext</c> after the context exists.
        /// <c>default</c> always exists and clears <c>currentContext</c>.
        /// Other keys in <c>config.json</c>, including <c>auths</c>, are kept.
        /// </summary>
        /// <param name="name">The context name.</param>
        /// <param name="options">Config directory and environment policy.</param>
        public static void Use(
            string name,
            DockerContextResolverOptions? options = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new DockerConfigurationException(
                    "Docker context name cannot be empty.");
            }

            DockerContextResolverOptions resolved = ResolveOptions(options);
            string? stored = name;
            if (string.Equals(name, "default", StringComparison.Ordinal))
            {
                stored = null;
            }
            else
            {
                RequireName(name, allowDefault: false);
                DockerContextResolver.Resolve(resolved with
                {
                    ContextName = name,
                });
            }

            SetCurrentContext(GetConfigDirectory(resolved), stored);
        }

        /// <summary>
        /// Writes a bounded tar archive of <c>meta.json</c> and the
        /// <c>tls</c> tree to <paramref name="destination"/>.
        /// </summary>
        /// <param name="name">The context name.</param>
        /// <param name="destination">The destination stream.</param>
        /// <param name="options">Config directory and environment policy.</param>
        public static void Export(
            string name,
            Stream destination,
            DockerContextResolverOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(destination);
            RequireName(name, allowDefault: false);
            string configDirectory = GetConfigDirectory(ResolveOptions(options));
            string metadataPath = MetadataPath(configDirectory, name);
            if (!File.Exists(metadataPath))
                throw Missing(name);

            IReadOnlyList<TlsPath> tlsFiles = ReadTlsFiles(configDirectory, name);
            using BoundedWriteStream output = new(destination, MaxArchiveBytes);
            using TarWriter writer = new(
                output,
                TarEntryFormat.Pax,
                leaveOpen: true);
            WriteTarFile(writer, "meta.json", metadataPath, metaMode);
            WriteTarDirectory(writer, "tls");
            string? endpointDirectory = null;
            foreach (TlsPath file in tlsFiles)
            {
                if (!string.Equals(
                    endpointDirectory,
                    file.Endpoint,
                    StringComparison.Ordinal))
                {
                    endpointDirectory = file.Endpoint;
                    WriteTarDirectory(writer, "tls/" + file.Endpoint);
                }

                WriteTarFile(
                    writer,
                    "tls/" + file.Endpoint + "/" + file.FileName,
                    file.Path,
                    tlsFileMode);
            }
        }

        /// <summary>
        /// Imports a context tar or zip. The archive name is replaced by
        /// <paramref name="name"/>. Paths outside <c>meta.json</c> and
        /// <c>tls/&lt;endpoint&gt;/&lt;file&gt;</c> are rejected.
        /// </summary>
        /// <param name="name">The context name to write.</param>
        /// <param name="archive">A seekable tar or zip archive.</param>
        /// <param name="options">Config directory and environment policy.</param>
        public static void Import(
            string name,
            Stream archive,
            DockerContextResolverOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(archive);
            RequireName(name, allowDefault: false);
            if (!archive.CanSeek)
            {
                throw new DockerConfigurationException(
                    "Docker context import requires a seekable archive.");
            }

            string configDirectory = GetConfigDirectory(ResolveOptions(options));
            if (File.Exists(MetadataPath(configDirectory, name)))
            {
                throw new DockerConfigurationException(
                    $"context \"{name}\" already exists");
            }

            try
            {
                byte[]? archivedMetadata = ReadArchive(
                    archive,
                    configDirectory,
                    name);
                if (archivedMetadata is null)
                {
                    throw new DockerConfigurationException(
                        "Docker context archive has no metadata.");
                }

                JsonObject metadata = PrepareImportedMetadata(archivedMetadata, name);
                WriteJson(MetadataPath(configDirectory, name), metadata);
            }
            catch
            {
                DeleteStorage(configDirectory, name);
                throw;
            }
        }

        private static JsonObject NewMetadata(
            string name,
            string host,
            string? description)
        {
            return new JsonObject
            {
                ["Name"] = name,
                ["Metadata"] = new JsonObject
                {
                    ["Description"] = description ?? string.Empty,
                },
                ["Endpoints"] = new JsonObject
                {
                    ["docker"] = new JsonObject
                    {
                        ["Host"] = host,
                        ["SkipTLSVerify"] = false,
                    },
                },
            };
        }

        private static JsonObject CopyMetadata(
            string configDirectory,
            string fromContext,
            string name,
            string? endpoint,
            string? description)
        {
            RequireName(fromContext, allowDefault: false);
            string sourcePath = MetadataPath(configDirectory, fromContext);
            if (!File.Exists(sourcePath))
                throw Missing(fromContext);

            JsonObject metadata = ReadObject(sourcePath);
            if (RequestsSkipTls(metadata))
                RefuseSkipTls(fromContext, skip: true);

            metadata["Name"] = name;
            JsonObject docker = EnsureDockerEndpoint(metadata);
            string host = endpoint ?? ReadHost(docker, fromContext);
            docker["Host"] = RequireEndpoint(host);
            docker["SkipTLSVerify"] = false;
            if (description is not null)
                SetDescription(metadata, description);

            return metadata;
        }

        private static void SetDescription(JsonObject metadata, string description)
        {
            if (metadata["Metadata"] is not JsonObject details)
            {
                details = new();
                metadata["Metadata"] = details;
            }

            details["Description"] = description;
        }

        private static JsonObject EnsureDockerEndpoint(JsonObject metadata)
        {
            if (metadata["Endpoints"] is not JsonObject endpoints)
            {
                endpoints = new();
                metadata["Endpoints"] = endpoints;
            }

            if (endpoints["docker"] is JsonObject docker)
                return docker;

            docker = new();
            endpoints["docker"] = docker;
            return docker;
        }

        private static string ReadHost(JsonObject docker, string name)
        {
            string? host = ReadHostOrNull(docker);
            if (host is null)
                throw Missing(name);

            return host;
        }

        private static string? ReadHostOrNull(JsonObject docker)
        {
            if (docker["Host"] is not JsonValue value)
                return null;

            if (!value.TryGetValue<string>(out string? host))
                return null;

            if (string.IsNullOrWhiteSpace(host))
                return null;

            return host;
        }

        private static bool RequestsSkipTls(JsonObject metadata)
        {
            if (metadata["Endpoints"] is not JsonObject endpoints)
                return false;

            if (endpoints["docker"] is not JsonObject docker)
                return false;

            if (docker["SkipTLSVerify"] is not JsonValue value)
                return false;

            if (!value.TryGetValue<bool>(out bool skip))
                return false;

            return skip;
        }

        private static void RefuseSkipTls(string name, bool skip)
        {
            if (!skip)
                return;

            throw new DockerConfigurationException(
                $"Docker context '{name}' requests SkipTLSVerify, "
                + "which this client does not support.");
        }

        private static void RequireTlsSources(DockerContextTlsFiles? tls)
        {
            if (tls is null)
                return;

            RequireSourceFile(tls.CaFile, "ca");
            RequireSourceFile(tls.CertificateFile, "cert");
            RequireSourceFile(tls.KeyFile, "key");
        }

        private static void RequireSourceFile(string? path, string label)
        {
            if (path is null)
                return;

            if (path.Length == 0 || !File.Exists(path))
            {
                throw new DockerConfigurationException(
                    $"Docker context TLS {label} file '{path}' was not found.");
            }
        }

        private static void WriteProvidedTls(
            string configDirectory,
            string name,
            DockerContextTlsFiles? tls)
        {
            if (tls is null)
                return;

            string directory = DockerTlsDirectory(configDirectory, name);
            CopyTlsFile(tls.CaFile, directory, "ca.pem");
            CopyTlsFile(tls.CertificateFile, directory, "cert.pem");
            CopyTlsFile(tls.KeyFile, directory, "key.pem");
        }

        private static void CopyTlsFile(
            string? source,
            string directory,
            string fileName)
        {
            if (source is null)
                return;

            Directory.CreateDirectory(directory);
            File.Copy(
                source,
                Path.Combine(directory, fileName),
                overwrite: true);
            RestrictPrivateKeyPermissions(Path.Combine(directory, fileName), fileName);
        }

        private static void CopyDockerTls(
            string configDirectory,
            string fromContext,
            string name)
        {
            string source = DockerTlsDirectory(configDirectory, fromContext);
            if (!Directory.Exists(source))
                return;

            string destination = DockerTlsDirectory(configDirectory, name);
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.EnumerateFiles(source))
            {
                string destinationFile = Path.Combine(
                    destination,
                    Path.GetFileName(file));
                File.Copy(
                    file,
                    destinationFile,
                    overwrite: true);
                RestrictPrivateKeyPermissions(destinationFile, Path.GetFileName(file));
            }
        }

        private static void RestrictPrivateKeyPermissions(string path, string fileName)
        {
            if (!string.Equals(fileName, "key.pem", StringComparison.Ordinal)
                || OperatingSystem.IsWindows())
            {
                return;
            }

            try
            {
                File.SetUnixFileMode(
                    path,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (PlatformNotSupportedException)
            {
            }
        }

        private static void SetCurrentContext(
            string configDirectory,
            string? contextName)
        {
            string path = Path.Combine(configDirectory, "config.json");
            JsonObject root;
            if (File.Exists(path))
            {
                JsonNode? parsed = ParseJson(path);
                if (parsed is not JsonObject obj)
                {
                    throw new DockerConfigurationException(
                        $"Docker config '{path}' is not a JSON object.");
                }

                root = obj;
            }
            else if (contextName is null)
            {
                return;
            }
            else
            {
                root = new();
            }

            if (contextName is null)
            {
                if (!root.ContainsKey("currentContext"))
                    return;

                root.Remove("currentContext");
            }
            else if (SameText(root["currentContext"], contextName))
            {
                return;
            }
            else
            {
                root["currentContext"] = contextName;
            }

            WriteJson(path, root);
        }

        private static bool SameText(JsonNode? node, string text)
        {
            return node is JsonValue value
                && value.TryGetValue<string>(out string? current)
                && string.Equals(current, text, StringComparison.Ordinal);
        }

        private static byte[]? ReadArchive(
            Stream archive,
            string configDirectory,
            string contextName)
        {
            ArchiveReadState state = new();
            archive.Position = 0;
            if (LooksLikeZip(archive))
                return ReadZip(archive, configDirectory, contextName, state);

            archive.Position = 0;
            return ReadTar(archive, configDirectory, contextName, state);
        }

        private static byte[]? ReadTar(
            Stream archive,
            string configDirectory,
            string contextName,
            ArchiveReadState state)
        {
            using TarReader reader = new(archive, leaveOpen: true);
            while (reader.GetNextEntry() is TarEntry entry)
            {
                if (entry.EntryType is TarEntryType.Directory
                    or TarEntryType.ExtendedAttributes
                    or TarEntryType.GlobalExtendedAttributes)
                {
                    continue;
                }

                if (entry.EntryType is not TarEntryType.RegularFile)
                {
                    throw new DockerConfigurationException(
                        $"Docker context archive entry '{entry.Name}' "
                        + "is not a file.");
                }

                using Stream input = entry.DataStream ?? Stream.Null;
                ReadArchiveEntry(
                    input,
                    entry.Length,
                    entry.Name,
                    configDirectory,
                    contextName,
                    state);
            }

            return state.Metadata;
        }

        private static byte[]? ReadZip(
            Stream archive,
            string configDirectory,
            string contextName,
            ArchiveReadState state)
        {
            using ZipArchive zip = new(archive, ZipArchiveMode.Read, leaveOpen: true);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.FullName.EndsWith('/'))
                    continue;

                using Stream input = entry.Open();
                ReadArchiveEntry(
                    input,
                    entry.Length,
                    entry.FullName,
                    configDirectory,
                    contextName,
                    state);
            }

            return state.Metadata;
        }

        private static void ReadArchiveEntry(
            Stream input,
            long declaredLength,
            string name,
            string configDirectory,
            string contextName,
            ArchiveReadState state)
        {
            string path = RequireArchivePath(name);
            state.RequireEntry(declaredLength, name);
            if (string.Equals(path, "meta.json", StringComparison.Ordinal))
            {
                using MemoryStream buffer = new();
                state.CopyEntry(input, buffer, name);
                state.Metadata = buffer.ToArray();
                return;
            }

            string[] parts = path.Split('/');
            string destination = SafeTlsPath(
                configDirectory,
                contextName,
                parts[1],
                parts[2]);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            try
            {
                using FileStream output = new(
                    destination,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None);
                state.CopyEntry(input, output, name);
            }
            finally
            {
                RestrictPrivateKeyPermissions(destination, parts[2]);
            }
        }

        private static string RequireArchivePath(string name)
        {
            if (name.Contains('\\'))
            {
                throw new DockerConfigurationException(
                    $"Docker context archive entry '{name}' is not a safe path.");
            }

            string path = name.Trim();
            if (path.StartsWith('/'))
            {
                throw new DockerConfigurationException(
                    $"Docker context archive entry '{name}' is not a safe path.");
            }

            if (string.Equals(path, "meta.json", StringComparison.Ordinal))
                return path;

            string[] parts = path.Split('/');
            if (parts.Length != 3 || parts[0] != "tls")
            {
                throw new DockerConfigurationException(
                    $"Docker context archive entry '{name}' is not a safe path.");
            }

            if (!IsSafeSegment(parts[1]) || !IsSafeSegment(parts[2]))
            {
                throw new DockerConfigurationException(
                    $"Docker context archive entry '{name}' is not a safe path.");
            }

            return path;
        }

        private static bool IsSafeSegment(string segment)
        {
            if (segment.Length == 0 || segment is "." or "..")
                return false;

            return segment.IndexOfAny(['/', '\\', '\0']) < 0;
        }

        private static JsonObject PrepareImportedMetadata(byte[] metadata, string name)
        {
            JsonNode? parsed;
            try
            {
                parsed = JsonNode.Parse(metadata);
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    "Docker context archive metadata is not valid JSON. "
                    + exception.Message);
            }

            if (parsed is not JsonObject root)
            {
                throw new DockerConfigurationException(
                    "Docker context archive metadata is not a JSON object.");
            }

            Promote(root, "name", "Name");
            Promote(root, "metadata", "Metadata");
            Promote(root, "endpoints", "Endpoints");
            root["Name"] = name;
            JsonObject docker = EnsureDockerEndpoint(root);
            Promote(docker, "host", "Host");
            Promote(docker, "skiptlsverify", "SkipTLSVerify");
            string? endpoint = ReadHostOrNull(docker);
            if (endpoint is null)
            {
                throw new DockerConfigurationException(
                    "Docker context archive has no Docker endpoint.");
            }

            RequireEndpoint(endpoint);

            if (RequestsSkipTls(root))
                RefuseSkipTls(name, skip: true);

            return root;
        }

        private static void Promote(JsonObject obj, string from, string to)
        {
            if (obj.ContainsKey(to))
                return;

            if (!obj.TryGetPropertyValue(from, out JsonNode? node))
                return;

            obj.Remove(from);
            obj[to] = node;
        }

        private static bool LooksLikeZip(Stream archive)
        {
            int first = archive.ReadByte();
            int second = archive.ReadByte();
            int third = archive.ReadByte();
            int fourth = archive.ReadByte();
            archive.Position = 0;
            return first == 0x50
                && second == 0x4B
                && third is 0x03 or 0x05 or 0x07
                && fourth is 0x04 or 0x06 or 0x08;
        }

        private static void WriteTarFile(
            TarWriter writer,
            string name,
            string path,
            UnixFileMode mode)
        {
            if (new FileInfo(path).Length > MaxArchiveEntryBytes)
            {
                throw new DockerConfigurationException(
                    $"Docker context archive entry '{name}' is too large.");
            }

            using FileStream input = new(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            PaxTarEntry entry = new(TarEntryType.RegularFile, name)
            {
                DataStream = input,
                Mode = mode,
            };
            writer.WriteEntry(entry);
        }

        private static void WriteTarDirectory(TarWriter writer, string name)
        {
            PaxTarEntry entry = new(TarEntryType.Directory, name)
            {
                Mode = tlsDirectoryMode,
            };
            writer.WriteEntry(entry);
        }

        private static List<TlsPath> ReadTlsFiles(
            string configDirectory,
            string name)
        {
            List<TlsPath> files = [];
            string root = TlsRoot(configDirectory, name);
            if (!Directory.Exists(root))
                return files;

            long totalBytes = new FileInfo(MetadataPath(configDirectory, name)).Length;
            IEnumerable<string> endpoints = Directory
                .EnumerateDirectories(root)
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal);
            foreach (string endpointDir in endpoints)
            {
                string endpoint = Path.GetFileName(endpointDir);
                IEnumerable<string> paths = Directory
                    .EnumerateFiles(endpointDir)
                    .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal);
                foreach (string path in paths)
                {
                    if (files.Count + 1 > MaxArchiveEntries)
                        RequireArchiveEntryCount(files.Count + 1);

                    long length = new FileInfo(path).Length;
                    if (length > MaxArchiveEntryBytes)
                    {
                        throw new DockerConfigurationException(
                            "Docker context archive entry "
                            + $"'tls/{endpoint}/{Path.GetFileName(path)}' is too large.");
                    }

                    if (totalBytes > MaxArchiveBytes - length)
                    {
                        throw new DockerConfigurationException(
                            "Docker context archive is too large.");
                    }

                    totalBytes += length;
                    files.Add(new TlsPath(endpoint, Path.GetFileName(path), path));
                }
            }

            return files;
        }

        private static string SafeTlsPath(
            string configDirectory,
            string name,
            string endpoint,
            string fileName)
        {
            string root = Path.GetFullPath(TlsRoot(configDirectory, name));
            string destination = Path.GetFullPath(
                Path.Combine(root, endpoint, fileName));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new DockerConfigurationException(
                    "Docker context archive entry escapes the TLS directory.");
            }

            return destination;
        }

        private static void DeleteStorage(string configDirectory, string name)
        {
            DeleteDirectory(MetadataDirectory(configDirectory, name));
            DeleteDirectory(TlsRoot(configDirectory, name));
        }

        private static void DeleteDirectory(string path)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }

        private static JsonObject ReadObject(string path)
        {
            JsonNode? parsed = ParseJson(path);
            if (parsed is not JsonObject obj)
            {
                throw new DockerConfigurationException(
                    $"Docker context metadata '{path}' is not a JSON object.");
            }

            return obj;
        }

        private static JsonNode? ParseJson(string path)
        {
            try
            {
                return JsonNode.Parse(File.ReadAllText(path));
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"Docker config '{path}' is not valid JSON. "
                    + exception.Message);
            }
        }

        private static void WriteJson(string path, JsonNode node)
        {
            string? directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory))
            {
                throw new DockerConfigurationException(
                    $"Docker config path '{path}' has no directory.");
            }

            Directory.CreateDirectory(directory);
            string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(
                    temporary,
                    node.ToJsonString(jsonOptions) + "\n");
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        private static string RequireEndpoint(string? endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                throw new DockerConfigurationException(
                    "Docker endpoint configuration is required.");
            }

            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri)
                || string.IsNullOrEmpty(uri.Scheme))
            {
                throw new DockerConfigurationException(
                    $"The Docker host '{endpoint}' is invalid.");
            }

            if (uri.Scheme.Equals("ssh", StringComparison.OrdinalIgnoreCase))
                DockerTransport.ValidateSshEndpoint(uri);

            return endpoint;
        }

        private static void RequireName(string name, bool allowDefault)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new DockerConfigurationException(
                    "Docker context name cannot be empty.");
            }

            if (string.Equals(name, "default", StringComparison.Ordinal))
            {
                if (allowDefault)
                    return;

                throw new DockerConfigurationException(
                    "\"default\" is a reserved context name.");
            }

            if (!IsValidContextName(name))
            {
                throw new DockerConfigurationException(
                    $"Docker context name '{name}' is invalid. "
                    + "Names must match ^[a-zA-Z0-9][a-zA-Z0-9_.+-]+$.");
            }
        }

        private static bool IsValidContextName(string name)
        {
            if (name.Length < 2 || !IsAlphaNumeric(name[0]))
                return false;

            for (int index = 1; index < name.Length; index++)
            {
                char character = name[index];
                if (IsAlphaNumeric(character))
                    continue;

                if (character is '_' or '.' or '+' or '-')
                    continue;

                return false;
            }

            return true;
        }

        private static bool IsAlphaNumeric(char character)
        {
            if (character is >= 'a' and <= 'z')
                return true;

            if (character is >= 'A' and <= 'Z')
                return true;

            return character is >= '0' and <= '9';
        }

        private static DockerConfigurationException Missing(string name)
        {
            return new DockerConfigurationException(
                $"Docker context '{name}' was not found "
                + "or has no Docker endpoint.");
        }

        private static DockerContextResolverOptions ResolveOptions(
            DockerContextResolverOptions? options)
        {
            return options ?? new DockerContextResolverOptions();
        }

        private static string GetConfigDirectory(DockerContextResolverOptions options)
        {
            if (options.ConfigDirectory is not null)
                return options.ConfigDirectory;

            if (options.UseEnvironment)
            {
                string? configured = Environment.GetEnvironmentVariable(
                    "DOCKER_CONFIG");
                if (configured is not null)
                    return configured;
            }

            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".docker");
        }

        private static string ContextDirectoryName(string name)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string MetadataDirectory(string configDirectory, string name)
        {
            return Path.Combine(
                configDirectory,
                "contexts",
                "meta",
                ContextDirectoryName(name));
        }

        private static string MetadataPath(string configDirectory, string name)
        {
            return Path.Combine(
                MetadataDirectory(configDirectory, name),
                "meta.json");
        }

        private static string TlsRoot(string configDirectory, string name)
        {
            return Path.Combine(
                configDirectory,
                "contexts",
                "tls",
                ContextDirectoryName(name));
        }

        private static string DockerTlsDirectory(
            string configDirectory,
            string name)
        {
            return Path.Combine(TlsRoot(configDirectory, name), "docker");
        }

        private static void RequireArchiveEntryCount(int count)
        {
            if (count > MaxArchiveEntries)
            {
                throw new DockerConfigurationException(
                    "Docker context archive has too many entries.");
            }
        }

        private sealed class ArchiveReadState
        {
            private int entryCount;
            private long totalBytes;

            public byte[]? Metadata
            {
                get; set;
            }

            public void RequireEntry(long declaredLength, string name)
            {
                if (++this.entryCount > MaxArchiveEntries)
                {
                    throw new DockerConfigurationException(
                        "Docker context archive has too many entries.");
                }

                if (declaredLength > MaxArchiveEntryBytes)
                {
                    throw new DockerConfigurationException(
                        $"Docker context archive entry '{name}' is too large.");
                }

                if (this.totalBytes > MaxArchiveBytes - declaredLength)
                {
                    throw new DockerConfigurationException(
                        "Docker context archive is too large.");
                }
            }

            public void CopyEntry(Stream input, Stream output, string name)
            {
                byte[] buffer = new byte[81920];
                long entryBytes = 0;
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        break;

                    if (entryBytes > MaxArchiveEntryBytes - read)
                    {
                        throw new DockerConfigurationException(
                            $"Docker context archive entry '{name}' is too large.");
                    }

                    if (this.totalBytes > MaxArchiveBytes - entryBytes - read)
                    {
                        throw new DockerConfigurationException(
                            "Docker context archive is too large.");
                    }

                    output.Write(buffer, 0, read);
                    entryBytes += read;
                }

                this.totalBytes += entryBytes;
            }
        }

        private sealed class BoundedWriteStream : Stream
        {
            private readonly Stream destination;
            private readonly long maximumBytes;
            private long bytesWritten;

            public BoundedWriteStream(Stream destination, long maximumBytes)
            {
                ArgumentNullException.ThrowIfNull(destination);
                this.destination = destination;
                this.maximumBytes = maximumBytes;
            }

            public override bool CanRead => false;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => this.bytesWritten;

            public override long Position
            {
                get => this.bytesWritten;

                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
                this.destination.Flush();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                this.Write(new ReadOnlySpan<byte>(buffer, offset, count));
            }

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                if (buffer.Length > this.maximumBytes - this.bytesWritten)
                {
                    throw new DockerConfigurationException(
                        "Docker context archive is too large.");
                }

                this.destination.Write(buffer);
                this.bytesWritten += buffer.Length;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    this.destination.Flush();

                base.Dispose(disposing);
            }
        }

        private readonly record struct TlsPath(
            string Endpoint,
            string FileName,
            string Path);
    }
}
