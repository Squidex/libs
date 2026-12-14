// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Options;
using Squidex.Assets;

namespace Squidex.AI.Implementation.OpenAI;

public sealed class DallEAssetStore(IAssetStore assetStore, IOptions<DallEOptions> options) : IAIAssetStore
{
    private const string Placeholder = "{IMAGE_ID}";
    private readonly string pattern = options.Value.ImagePathPattern;

    public async Task<string> UploadAsync(Stream stream,
        CancellationToken ct = default)
    {
        var path = pattern.Replace(Placeholder, Guid.NewGuid().ToString(), StringComparison.Ordinal);

        await assetStore.UploadAsync(path, stream, true, ct);
        return path;
    }

    public Task DownloadAsync(string path, Stream stream, BytesRange range = default,
        CancellationToken ct = default)
    {
        EnsureValidPath(path);

        return assetStore.DownloadAsync(path, stream, range, ct);
    }

    public Task DeleteAsync(string path,
        CancellationToken ct = default)
    {
        EnsureValidPath(path);

        return assetStore.DeleteAsync(path, ct);
    }

    private void EnsureValidPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!IsValidPath(path))
        {
            // Never touch files from the underlying store that have not been created by this class.
            throw new AssetNotFoundException(path);
        }
    }

    private bool IsValidPath(string path)
    {
        var idStart = pattern.IndexOf(Placeholder, StringComparison.Ordinal);
        if (idStart < 0)
        {
            return string.Equals(path, pattern, StringComparison.Ordinal);
        }

        var idLength = Guid.Empty.ToString().Length;
        if (path.Length < idStart + idLength)
        {
            return false;
        }

        var id = path.Substring(idStart, idLength);
        if (!Guid.TryParseExact(id, "D", out _))
        {
            return false;
        }

        // Compare the full path, so that no other characters can be added before or after the ID.
        var expected = pattern.Replace(Placeholder, id, StringComparison.Ordinal);

        return string.Equals(path, expected, StringComparison.Ordinal);
    }
}
