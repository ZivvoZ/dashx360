using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace XboxMetroLauncher.Services;

public sealed class JsonStore : IJsonStore
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileLocks =
        new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _rootPath;

    public JsonStore(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("A storage root is required.", nameof(rootPath));
        }

        _rootPath = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<T?> ReadAsync<T>(string fileName, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(fileName);
        SemaphoreSlim fileLock = GetFileLock(path);
        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (!File.Exists(path))
            {
                return default;
            }

            try
            {
                await using FileStream stream = new FileStream(
                    path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

                return await JsonSerializer.DeserializeAsync<T>(
                    stream, SerializerOptions, cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException) when (File.Exists(path + ".bak"))
            {
                await using FileStream backup = new FileStream(
                    path + ".bak", FileMode.Open, FileAccess.Read, FileShare.Read,
                    81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                return await JsonSerializer.DeserializeAsync<T>(
                    backup, SerializerOptions, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            fileLock.Release();
        }
    }

    public async Task WriteAsync<T>(
        string fileName,
        T value,
        CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(fileName);
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException("The storage path has no parent directory.");
        }

        Directory.CreateDirectory(directory);
        SemaphoreSlim fileLock = GetFileLock(path);
        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (FileStream stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(
                    stream, value, SerializerOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(path))
            {
                bool currentFileIsValid = false;
                try
                {
                    await using FileStream current = new FileStream(
                        path, FileMode.Open, FileAccess.Read, FileShare.Read,
                        81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    _ = await JsonSerializer.DeserializeAsync<T>(
                        current, SerializerOptions, cancellationToken).ConfigureAwait(false);
                    currentFileIsValid = true;
                }
                catch (JsonException)
                {
                    // Keep an existing known-good backup; do not replace it with corruption.
                }

                if (currentFileIsValid)
                {
                    File.Copy(path, path + ".bak", overwrite: true);
                }

                File.Replace(tempPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            finally
            {
                fileLock.Release();
            }
        }
    }

    private string ResolvePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || Path.IsPathRooted(fileName))
        {
            throw new ArgumentException("A relative storage file name is required.", nameof(fileName));
        }

        string path = Path.GetFullPath(Path.Combine(_rootPath, fileName));
        string relative = Path.GetRelativePath(_rootPath, path);
        if (relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
        {
            throw new ArgumentException("The storage path must remain inside the configured root.", nameof(fileName));
        }

        return path;
    }

    private static SemaphoreSlim GetFileLock(string path)
    {
        return FileLocks.GetOrAdd(
            Path.GetFullPath(path),
            _ => new SemaphoreSlim(1, 1));
    }
}
