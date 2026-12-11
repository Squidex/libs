// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Options;

namespace Squidex.Assets;

public class FolderAssetStoreTests : AssetStoreTests, IClassFixture<FolderAssetStoreFixture>
{
    private readonly FolderAssetStoreFixture fixture;
    private readonly string folder = Guid.NewGuid().ToString();
    private readonly string path;
    private readonly BlockingStream source = new BlockingStream([0x1, 0x2, 0x3, 0x4]);

    public FolderAssetStoreTests(FolderAssetStoreFixture fixture)
    {
        this.fixture = fixture;

        path = $"{folder}/{Guid.NewGuid()}";
    }

    public override Task<IAssetStore> CreateSutAsync()
    {
        return Task.FromResult<IAssetStore>(fixture.Store);
    }

    [Fact]
    public async Task Should_throw_when_creating_directory_failed()
    {
        var options = Options.Create(new FolderAssetOptions
        {
            Path = CreateInvalidPath(),
        });

        await Assert.ThrowsAsync<AssetStoreException>(() => new FolderAssetStore(options, A.Dummy<ILogger<FolderAssetStore>>()).InitializeAsync(default));
    }

    [Fact]
    public void Should_create_directory_when_connecting()
    {
        Assert.True(Directory.Exists(fixture.TestFolder));
    }

    [Fact]
    public void Should_calculate_source_url()
    {
        var url = ((IAssetStore)fixture.Store).GeneratePublicUrl(FileName);

        Assert.Null(url);
    }

    [Fact]
    public async Task Should_not_expose_file_while_uploading()
    {
        var upload = fixture.Store.UploadAsync(path, source);

        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // The upload is in progress, therefore readers must not see a locked or partial file.
        await Assert.ThrowsAsync<AssetNotFoundException>(() => fixture.Store.DownloadAsync(path, new MemoryStream()));

        source.Continue.SetResult();
        await upload;

        var readData = new MemoryStream();
        await fixture.Store.DownloadAsync(path, readData);

        Assert.Equal([0x1, 0x2, 0x3, 0x4], readData.ToArray());
    }

    [Fact]
    public async Task Should_delete_temporary_file_if_upload_failed()
    {
        var upload = fixture.Store.UploadAsync(path, source);

        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        source.Continue.SetException(new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => upload);
        Assert.Empty(Directory.GetFiles(Path.Combine(fixture.TestFolder, folder)));
    }

    [Fact]
    public async Task Should_overwrite_file_with_temporary_file()
    {
        await fixture.Store.UploadAsync(path, new MemoryStream([0x1, 0x2]));
        await fixture.Store.UploadAsync(path, new MemoryStream([0x3, 0x4, 0x5]), true);

        var readData = new MemoryStream();
        await fixture.Store.DownloadAsync(path, readData);

        Assert.Equal([0x3, 0x4, 0x5], readData.ToArray());
        Assert.Single(Directory.GetFiles(Path.Combine(fixture.TestFolder, folder)));
    }

    private static string CreateInvalidPath()
    {
        var windir = Environment.GetEnvironmentVariable("windir");

        return !string.IsNullOrWhiteSpace(windir) ? "Z://invalid" : "/proc/invalid";
    }

    private sealed class BlockingStream(byte[] data) : Stream
    {
        private bool isFirstRead = true;

        public TaskCompletionSource Started { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Continue { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            // Return the data with the first read and block the second read until the test continues.
            if (isFirstRead)
            {
                isFirstRead = false;

                data.CopyTo(buffer);
                return data.Length;
            }

            Started.TrySetResult();
            await Continue.Task;

            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override void Flush()
        {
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
            throw new NotSupportedException();
        }
    }
}
