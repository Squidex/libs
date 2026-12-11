// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Squidex.Hosting;

namespace Squidex.Assets;

public sealed class FolderAssetStore(IOptions<FolderAssetOptions> options, ILogger<FolderAssetStore> log) : IAssetStore, IInitializable
{
    private const int BufferSize = 81920;
    private readonly DirectoryInfo directory = new DirectoryInfo(options.Value.Path);

    public async Task InitializeAsync(
        CancellationToken ct)
    {
        try
        {
            if (options.Value.CreateFolder && !directory.Exists)
            {
                directory.Create();
            }

            await this.UploadTestAssetAsync(ct);
            LogMessages.InitializedWithFolder(log, directory.FullName);
        }
        catch (Exception ex)
        {
            throw new AssetStoreException($"Cannot access directory {directory.FullName}", ex);
        }
    }

    public Task<long> GetSizeAsync(string fileName,
        CancellationToken ct = default)
    {
        var file = GetFile(fileName, nameof(fileName));

        try
        {
            return Task.FromResult(file.Length);
        }
        catch (FileNotFoundException ex)
        {
            throw new AssetNotFoundException(fileName, ex);
        }
    }

    public Task CopyAsync(string sourceFileName, string targetFileName,
        CancellationToken ct = default)
    {
        var targetFile = GetFile(targetFileName, nameof(targetFileName));
        var sourceFile = GetFile(sourceFileName, nameof(sourceFileName));

        try
        {
            Directory.CreateDirectory(targetFile.Directory!.FullName);

            sourceFile.CopyTo(targetFile.FullName);

            return Task.CompletedTask;
        }
        catch (IOException) when (targetFile.Exists)
        {
            throw new AssetAlreadyExistsException(targetFileName);
        }
        catch (FileNotFoundException ex)
        {
            throw new AssetNotFoundException(sourceFileName, ex);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new AssetNotFoundException(sourceFileName, ex);
        }
    }

    public async Task DownloadAsync(string fileName, Stream stream, BytesRange range = default,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var file = GetFile(fileName, nameof(fileName));

        try
        {
            await using (var fileStream = OpenRead(file))
            {
                await fileStream.CopyToAsync(stream, range, ct);
            }
        }
        catch (FileNotFoundException ex)
        {
            throw new AssetNotFoundException(fileName, ex);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new AssetNotFoundException(fileName, ex);
        }
    }

    public async Task<long> UploadAsync(string fileName, Stream stream, bool overwrite = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var file = GetFile(fileName, nameof(fileName));

        Directory.CreateDirectory(file.Directory!.FullName);

        if (!overwrite && file.Exists)
        {
            throw new AssetAlreadyExistsException(file.Name);
        }

        // Write to a temporary file in the same folder and move it afterwards, so that readers never see a partial file.
        var tempPath = Path.Combine(file.Directory.FullName, $".{file.Name}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var fileStream = OpenWrite(tempPath))
            {
                await stream.CopyToAsync(fileStream, BufferSize, ct);
            }

            File.Move(tempPath, file.FullName, overwrite);
        }
        catch (IOException) when (!overwrite && File.Exists(file.FullName))
        {
            throw new AssetAlreadyExistsException(file.Name);
        }
        finally
        {
            // The temporary file only exists here if writing or moving failed.
            File.Delete(tempPath);
        }

        file.Refresh();

        return file.Length;
    }

    public Task DeleteByPrefixAsync(string prefix,
        CancellationToken ct = default)
    {
        var cleanedPrefix = GetFileName(prefix, nameof(prefix));

        if (Delete(GetPath(prefix)))
        {
            return Task.CompletedTask;
        }

        // Enumerate lazily, otherwise the whole directory tree is materialized before the first match.
        foreach (var file in directory.EnumerateFiles("*.*", SearchOption.AllDirectories))
        {
            var relativeName = GetFileName(Path.GetRelativePath(directory.FullName, file.FullName), string.Empty);

            if (relativeName.StartsWith(cleanedPrefix, StringComparison.Ordinal))
            {
                try
                {
                    file.Delete();
                }
                catch (DirectoryNotFoundException)
                {
                    continue;
                }
            }
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string fileName,
        CancellationToken ct = default)
    {
        try
        {
            var file = GetFile(fileName, nameof(fileName));

            if (file.Exists)
            {
                file.Delete();
            }

            return Task.CompletedTask;
        }
        catch (DirectoryNotFoundException)
        {
            return Task.CompletedTask;
        }
    }

    private static bool Delete(string path)
    {
        try
        {
            Directory.Delete(path, true);

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    // FileInfo.OpenRead and FileInfo.Open do not use asynchronous IO, therefore every read and write
    // would block a thread pool thread for the duration of the operation.
    private static FileStream OpenRead(FileInfo file)
    {
        return new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    private static FileStream OpenWrite(string path)
    {
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    private FileInfo GetFile(string fileName, string parameterName)
    {
        var cleaned = GetFileName(fileName, parameterName);

        return new FileInfo(GetPath(cleaned));
    }

    private string GetPath(string name)
    {
        var path = Path.Combine(directory.FullName, name);

        return FilePathHelper.EnsureThatPathIsChildOf(path, directory.FullName);
    }

    private static string GetFileName(string fileName, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName, parameterName);

        return fileName.Replace('\\', '/');
    }
}
