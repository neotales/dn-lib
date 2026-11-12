using System.Security.Cryptography;
using System.Text;

namespace Neotales.Docker.Compose
{
    /// <summary>Creates read-only local mounts under the materializer's authority, retaining generated files until project removal.</summary>
    internal static class ComposeLocalMaterials
    {
        /// <summary>Prepares local config and secret bind mounts.</summary>
        /// <param name="project">The resolved project.</param>
        /// <param name="service">The service being created.</param>
        /// <param name="options">Material source authority and storage settings.</param>
        /// <param name="cancellationToken">Cancels materialization.</param>
        /// <returns>Read-only bind specifications. No secret values enter the specifications.</returns>
        internal static async Task<IReadOnlyList<string>> PrepareAsync(ComposeProject project, ComposeService service, ComposeExecutionOptions options, CancellationToken cancellationToken)
        {
            var binds = new List<string>();
            var root = Path.GetDirectoryName(Path.GetFullPath(service.Span.FilePath))!;
            var policy = options.MaterializationPolicy ?? new ComposeMaterializationPolicy { ApprovedRoots = [root], AllowLocalSecrets = true };
            foreach (var (reference, kind) in service.Secrets.Select(reference => (reference, ComposeMaterialKind.Secret)).Concat(service.Configs.Select(reference => (reference, ComposeMaterialKind.Config))))
            {
                var resources = kind == ComposeMaterialKind.Secret ? project.Secrets : project.Configs;
                if (!resources.TryGetValue(reference.Source, out var resource))
                    throw new DockerConfigurationException("A local Compose material source is not defined.");
                if (resource.External)
                    throw new DockerConfigurationException("External configs and secrets need an explicit local file source for local Compose.");
                if (resource.File is { } relative)
                {
                    var directory = Path.GetDirectoryName(Path.GetFullPath(resource.Span.FilePath))!;
                    var path = Path.GetFullPath(relative, directory);
                    NoLinks(path);
                    resource = resource with
                    {
                        File = path,
                    };
                }

                var material = await ComposeMaterializer.MaterializeAsync(resource, kind, policy, cancellationToken).ConfigureAwait(false);
                if (material.Value is not { } bytes)
                    throw new DockerConfigurationException("A local config or secret needs file, environment, or content material.");
                try
                {
                    var source = resource.File;
                    if (source is null)
                    {
                        var directory = Storage(project, options);
                        NoLinks(directory);
                        Directory.CreateDirectory(directory);
                        if (!OperatingSystem.IsWindows())
                            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                        source = Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}:{reference.Source}"))).ToLowerInvariant());
                        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N"));
                        try
                        {
                            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                            if (!OperatingSystem.IsWindows())
                                File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
                            File.Move(temporary, source, overwrite: true);
                        }
                        finally
                        {
                            File.Delete(temporary);
                        }
                    }

                    binds.Add($"{source}:{reference.Target}:ro");
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }

            return binds;
        }

        /// <summary>Removes only this project's generated mounts after its last container is removed.</summary>
        /// <param name="project">The removed project.</param>
        /// <param name="options">Material storage settings.</param>
        internal static void Cleanup(ComposeProject project, ComposeExecutionOptions options)
        {
            var path = Storage(project, options);
            if (Directory.Exists(path))
            {
                NoLinks(path);
                Directory.Delete(path, recursive: true);
            }
        }

        private static string Storage(ComposeProject project, ComposeExecutionOptions options)
            => Path.Combine(
                options.MaterialDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "neotales", "compose", "materials"),
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(project.Name))).ToLowerInvariant());

        private static void NoLinks(string path)
        {
            for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                if (new FileInfo(current).LinkTarget is not null || new DirectoryInfo(current).LinkTarget is not null)
                    throw new DockerConfigurationException("Local Compose material paths cannot traverse symlinks.");
            }
        }
    }
}
