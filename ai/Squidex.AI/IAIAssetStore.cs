// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Squidex.Assets;

namespace Squidex.AI;

public interface IAIAssetStore
{
    Task<string> UploadAsync(Stream stream,
        CancellationToken ct = default);

    Task DownloadAsync(string path, Stream stream, BytesRange range = default,
        CancellationToken ct = default);

    Task DeleteAsync(string path,
        CancellationToken ct = default);
}
