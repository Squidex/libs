// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Options;
using Squidex.AI.Implementation.OpenAI;
using Squidex.Assets;

namespace Squidex.AI;

public class DallEAssetStoreTests
{
    private readonly MemoryAssetStore assetStore = new MemoryAssetStore();

    [Fact]
    public async Task Should_upload_image_with_default_pattern()
    {
        var sut = CreateSut();

        var path = await sut.UploadAsync(CreateStream("image"));

        Assert.StartsWith("dall-e/", path, StringComparison.Ordinal);
        Assert.True(Guid.TryParseExact(path["dall-e/".Length..], "D", out _));
        Assert.Equal("image", await DownloadAsync(sut, path));
    }

    [Fact]
    public async Task Should_upload_image_with_custom_pattern()
    {
        var sut = CreateSut("ai/images/{IMAGE_ID}.webp");

        var path = await sut.UploadAsync(CreateStream("image"));

        Assert.Matches("^ai/images/[0-9a-f-]{36}\\.webp$", path);
        Assert.Equal("image", await DownloadAsync(sut, path));
    }

    [Fact]
    public async Task Should_delete_uploaded_image()
    {
        var sut = CreateSut();

        var path = await sut.UploadAsync(CreateStream("image"));

        await sut.DeleteAsync(path);

        await Assert.ThrowsAsync<AssetNotFoundException>(() => assetStore.DownloadAsync(path, new MemoryStream()));
    }

    [Fact]
    public async Task Should_throw_exception_if_path_is_empty()
    {
        var sut = CreateSut();

        await Assert.ThrowsAsync<ArgumentException>(() => sut.DownloadAsync(string.Empty, new MemoryStream()));
        await Assert.ThrowsAsync<ArgumentException>(() => sut.DeleteAsync(string.Empty));
    }

    [Theory]
    [InlineData("dall-e/")]
    [InlineData("dall-e/invalid")]
    [InlineData("dall-e/7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3")]
    [InlineData("dall-e/7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c.webp")]
    [InlineData("dall-e/7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c/../secret")]
    [InlineData("dall-e/../7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c")]
    [InlineData("other/7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c")]
    [InlineData("/dall-e/7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c")]
    [InlineData("7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c_0")]
    [InlineData("diagnostics/gcdump/2026-12-14-03-00-00.gcdump")]
    public async Task Should_not_download_or_delete_other_files(string path)
    {
        var innerStore = A.Fake<IAssetStore>();

        var sut = new DallEAssetStore(innerStore, Options.Create(new DallEOptions()));

        await Assert.ThrowsAsync<AssetNotFoundException>(() => sut.DownloadAsync(path, new MemoryStream()));
        await Assert.ThrowsAsync<AssetNotFoundException>(() => sut.DeleteAsync(path));

        A.CallTo(innerStore)
            .MustNotHaveHappened();
    }

    [Theory]
    [InlineData("7a2f3b1c-0d4e-4f5a-9b6c-8d7e6f5a4b3c_0")]
    [InlineData("diagnostics/gcdump/2026-12-14-03-00-00.gcdump")]
    public async Task Should_not_delete_other_files(string path)
    {
        var sut = CreateSut();

        await assetStore.UploadAsync(path, CreateStream("secret"), true);

        await Assert.ThrowsAsync<AssetNotFoundException>(() => sut.DeleteAsync(path));
        Assert.Equal("secret", await DownloadAsync(assetStore, path));
    }

    private DallEAssetStore CreateSut(string? pattern = null)
    {
        var options = new DallEOptions();

        if (pattern != null)
        {
            options.ImagePathPattern = pattern;
        }

        return new DallEAssetStore(assetStore, Options.Create(options));
    }

    private static MemoryStream CreateStream(string text)
    {
        return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
    }

    private static async Task<string> DownloadAsync(IAIAssetStore store, string path)
    {
        var stream = new MemoryStream();

        await store.DownloadAsync(path, stream);

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static async Task<string> DownloadAsync(IAssetStore store, string path)
    {
        var stream = new MemoryStream();

        await store.DownloadAsync(path, stream);

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
