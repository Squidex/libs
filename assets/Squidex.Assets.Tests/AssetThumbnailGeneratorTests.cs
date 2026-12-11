// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Squidex.Assets;

public abstract class AssetThumbnailGeneratorTests
{
#pragma warning disable SA1304 // Non-private readonly fields should begin with upper-case letter
#pragma warning disable SA1401 // Fields should be private
    protected readonly IAssetThumbnailGenerator sut;
#pragma warning restore SA1401 // Fields should be private
#pragma warning restore SA1304 // Non-private readonly fields should begin with upper-case letter

    public static TheoryData<ImageFormat, ImageFormat> GetConversions()
    {
        var result = new TheoryData<ImageFormat, ImageFormat>();

        var allFormats = Enum.GetValues(typeof(ImageFormat)).OfType<ImageFormat>();

        foreach (var source in allFormats)
        {
            foreach (var target in allFormats)
            {
                if (!Equals(target, source))
                {
                    result.Add(target, source);
                }
            }
        }

        return result;
    }

    protected AssetThumbnailGeneratorTests()
    {
#pragma warning disable RECS0021 // Warns about calls to virtual member functions occuring in the constructor
#pragma warning disable MA0056 // Do not call overridable members in constructor
        sut = CreateSut();
#pragma warning restore MA0056 // Do not call overridable members in constructor
#pragma warning restore RECS0021 // Warns about calls to virtual member functions occuring in the constructor
    }

    protected abstract IAssetThumbnailGenerator CreateSut();

    protected abstract string Name();

    protected virtual HashSet<ImageFormat> SupportedFormats => Enum.GetValues<ImageFormat>().ToHashSet();

    protected virtual bool SupportsBlurHash => true;

    [Theory]
    [MemberData(nameof(GetConversions))]
    public async Task Should_convert_between_formats(ImageFormat sourceFormat, ImageFormat targetFormat)
    {
        if (SupportedFormats?.Contains(sourceFormat) == false)
        {
            return;
        }

        if (SupportedFormats?.Contains(targetFormat) == false)
        {
            return;
        }

        await using var testImage = GetImage(sourceFormat);
        await using (var target = GetOutputStream($"transform.{sourceFormat.ToString().ToLowerInvariant()}", targetFormat.ToString().ToLowerInvariant()))
        {
            var options = new ResizeOptions { Format = targetFormat };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, targetFormat.ToMimeType()!);

            Assert.Equal(targetFormat, imageInfo?.Format);
        }
    }

    [Fact]
    public async Task Should_return_same_image_if_no_size_and_quality_is_passed_for_thumbnail()
    {
        await using var testImage = GetImage(ImageFormat.PNG);
        await using (var target = GetOutputStream("resize-copy"))
        {
            var options = new ResizeOptions();

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.Equal(target.Length, testImage.Length);
        }
    }

    [Fact]
    public async Task Should_return_same_image_if_no_target_format_is_same_as_source_type()
    {
        await using var testImage = GetImage(ImageFormat.PNG);
        await using (var target = GetOutputStream("resize-copy"))
        {
            var options = new ResizeOptions { Format = ImageFormat.PNG };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.Equal(target.Length, testImage.Length);
        }
    }

    [Fact]
    public async Task Should_upsize_image_to_target()
    {
        await using var testImage = GetImage(ImageFormat.PNG);
        await using (var target = GetOutputStream("upsize"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 1000,
                TargetHeight = 1000,
                Mode = ResizeMode.Stretch,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.True(target.Length > testImage.Length);
        }
    }

    [Fact]
    public async Task Should_downsize_image_to_target()
    {
        await using var testImage = GetImage(ImageFormat.PNG);
        await using (var target = GetOutputStream("downsize"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 100,
                TargetHeight = 100,
                Mode = ResizeMode.Stretch,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.True(target.Length < testImage.Length);
        }
    }

    [Fact]
    public async Task Should_change_jpeg_quality_and_write_to_target()
    {
        await using var testImage = GetImage(ImageFormat.JPEG);
        await using (var target = GetOutputStream("quality", "jpg"))
        {
            var options = new ResizeOptions { Quality = 10 };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.True(target.Length < testImage.Length);
        }
    }

    [Fact]
    public async Task Should_change_png_quality_and_write_to_target()
    {
        await using var testImage = GetImage(ImageFormat.PNG);
        await using (var target = GetOutputStream("quality", "png"))
        {
            var options = new ResizeOptions { Quality = 10, Format = ImageFormat.JPEG };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            Assert.True(target.Length < testImage.Length);
        }
    }

    [Fact]
    public async Task Should_resize_pad_with_transparent_background()
    {
        await Resize("pad.transparent", null, ResizeMode.Pad);
    }

    [Fact]
    public async Task Should_resize_pad_with_colored_background()
    {
        await Resize("pad.colored", "red", ResizeMode.Pad);
    }

    [Fact]
    public async Task Should_resize_boxpad_with_transparent_background()
    {
        await Resize("boxpad.transparent", null, ResizeMode.BoxPad);
    }

    [Fact]
    public async Task Should_resize_boxpad_with_colored_background()
    {
        await Resize("boxpad.colored", "red", ResizeMode.BoxPad);
    }

    [Fact]
    public void Should_be_resizable_if_resizing()
    {
        var result = sut.IsResizable("image/png", new ResizeOptions { TargetWidth = 100 }, out var destimationMimeType);

        Assert.True(result);
        Assert.Equal("image/png", destimationMimeType);
    }

    [Fact]
    public void Should_be_resizable_if_format_does_not_match()
    {
        var result = sut.IsResizable("image/png", new ResizeOptions { Format = ImageFormat.WEBP }, out var destimationMimeType);

        Assert.True(result);
        Assert.Equal("image/webp", destimationMimeType);
    }

    [Fact]
    public void Should_not_be_resizable_if_format_does_match()
    {
        var result = sut.IsResizable("image/png", new ResizeOptions { Format = ImageFormat.PNG }, out var destimationMimeType);

        Assert.False(result);
        Assert.Null(destimationMimeType);
    }

    [Fact]
    public void Should_not_be_resizable_if_format_not_supported()
    {
        var result = sut.IsResizable("image/png", new ResizeOptions { Format = (ImageFormat)123 }, out var destimationMimeType);

        Assert.False(result);
        Assert.Null(destimationMimeType);
    }

    [Fact]
    public void Should_not_be_resizable_if_no_format_given()
    {
        var result = sut.IsResizable("image/png", new ResizeOptions(), out var destimationMimeType);

        Assert.False(result);
        Assert.Null(destimationMimeType);
    }

    private async Task Resize(string name, string? color, ResizeMode mode)
    {
        await using var testImage = GetImage("logo.png");
        await using (var target = GetOutputStream(name))
        {
            const int w = 1500;
            const int h = 1500;

            var options = new ResizeOptions
            {
                Background = color,
                TargetWidth = w,
                TargetHeight = h,
                Mode = mode,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var image = await Image.LoadAsync<Rgba32>(target);

            Assert.Equal(w, image.Width);
            Assert.Equal(h, image.Height);

            var expected = Color.Parse(color ?? "transparent").ToPixel<Rgba32>();

            Assert.Equal(expected, image[0, 0]);
            Assert.Equal(expected, image[0, image.Height - 1]);
            Assert.Equal(expected, image[image.Width - 1, 0]);
            Assert.Equal(expected, image[image.Width - 1, image.Height - 1]);
        }
    }

    [Fact]
    public async Task Should_auto_orient_image()
    {
        await using var testImage = GetRotatedJpeg();

        await using (var target = GetOutputStream("oriented", "jpeg"))
        {
            await sut.FixAsync(testImage.Stream, testImage.MimeType, target);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, testImage.MimeType);

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 600,
                    PixelHeight: 135,
                    ImageOrientation.None,
                    false),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_stretch()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.stretch"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 1000,
                TargetHeight = 200,
                Mode = ResizeMode.Stretch,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/webp");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 1000,
                    PixelHeight: 200,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_max()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.max"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 400,
                TargetHeight = 0,
                Mode = ResizeMode.Max,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/png");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 400,
                    PixelHeight: 300,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_min()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.min"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 100,
                TargetHeight = 0,
                Mode = ResizeMode.Min,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/png");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 100,
                    PixelHeight: 75,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_boxpad()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.boxpad"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 300,
                TargetHeight = 300,
                Mode = ResizeMode.BoxPad,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/png");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 300,
                    PixelHeight: 300,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_crop()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.crop"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 100,
                TargetHeight = 100,
                Mode = ResizeMode.Crop,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/png");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 100,
                    PixelHeight: 100,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_crop_upsize()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.cropup"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 600,
                TargetHeight = 600,
                Mode = ResizeMode.CropUpsize,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/webp");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 600,
                    PixelHeight: 600,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Fact]
    public async Task Should_resize_landscape_pad()
    {
        await using var testImage = GetImage("landscape.jpeg");
        await using (var target = GetOutputStream("landscape.pad"))
        {
            var options = new ResizeOptions
            {
                TargetWidth = 50,
                TargetHeight = 0,
                Mode = ResizeMode.Pad,
            };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/jpeg");

            Assert.Equal(
                new ImageInfo(
                    ImageFormat.JPEG,
                    PixelWidth: 50,
                    PixelHeight: 38,
                    ImageOrientation.TopLeft,
                    true),
                imageInfo!);
        }
    }

    [Theory]
    [InlineData("buggy1.jpeg", "buggy_converted1")]
    [InlineData("buggy2.jpeg", "buggy_converted2")]
    [InlineData("buggy3.jpeg", "buggy_converted3")]
    public async Task Should_convert_buggy_images(string fileName, string output)
    {
        await using var testImage = GetImage(fileName);
        await using (var target = GetOutputStream(output, "webp"))
        {
            var options = new ResizeOptions { Format = ImageFormat.WEBP };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/jpeg");

            Assert.Equal(ImageFormat.WEBP, imageInfo?.Format);
        }
    }

    [Theory]
    [InlineData("buggy1.jpeg", "buggy_resized1")]
    [InlineData("buggy2.jpeg", "buggy_resized2")]
    [InlineData("buggy3.jpeg", "buggy_resized3")]
    public async Task Should_resize_buggy_images(string fileName, string output)
    {
        await using var testImage = GetImage(fileName);
        await using (var target = GetOutputStream(output, "jpeg"))
        {
            var options = new ResizeOptions { TargetHeight = 300 };

            await sut.CreateThumbnailAsync(testImage.Stream, testImage.MimeType, target, options);

            target.Position = 0;
            var imageInfo = await sut.GetImageInfoAsync(target, "image/jpeg");

            Assert.Equal(300, imageInfo?.PixelHeight);
        }
    }

    [Fact]
    public async Task Should_return_image_information_if_image_is_valid()
    {
        await using var testImage = GetImage(ImageFormat.PNG);

        var imageInfo = await sut.GetImageInfoAsync(testImage.Stream, testImage.MimeType);

        Assert.Equal(
            new ImageInfo(
                ImageFormat.PNG,
                PixelWidth: 600,
                PixelHeight: 600,
                ImageOrientation.None,
                false),
            imageInfo!);
    }

    [Fact]
    public async Task Should_return_image_information_if_rotated()
    {
        await using var testImage = GetRotatedJpeg();

        var imageInfo = await sut.GetImageInfoAsync(testImage.Stream, testImage.MimeType);

        Assert.Equal(
            new ImageInfo(
                ImageFormat.JPEG,
                PixelWidth: 135,
                PixelHeight: 600,
                ImageOrientation.LeftBottom,
                true),
            imageInfo!);
    }

    [Fact]
    public async Task Should_compute_blur_hash_from_jpg()
    {
        await using var testImage = GetImage(ImageFormat.JPEG);

        var blurHash = await sut.ComputeBlurHashAsync(testImage.Stream, testImage.MimeType, new BlurOptions());

        Assert.True(SupportsBlurHash ? blurHash != null : blurHash == null);
    }

    [Fact]
    public async Task Should_compute_blur_hash_from_png()
    {
        await using var testImage = GetImage(ImageFormat.PNG);

        var blurHash = await sut.ComputeBlurHashAsync(testImage.Stream, testImage.MimeType, new BlurOptions());

        Assert.True(SupportsBlurHash ? blurHash != null : blurHash == null);
    }

    [Fact]
    public async Task Should_compute_blur_hash_from_webp()
    {
        await using var testImage = GetImage(ImageFormat.WEBP);

        var blurHash = await sut.ComputeBlurHashAsync(testImage.Stream, testImage.MimeType, new BlurOptions());

        Assert.True(SupportsBlurHash ? blurHash != null : blurHash == null);
    }

    [Fact]
    public async Task Should_return_null_if_stream_is_not_an_image()
    {
        var source = new MemoryStream(Convert.FromBase64String("YXNkc2Fk"));

        var imageInfo = await sut.GetImageInfoAsync(source, "binary/plain");

        Assert.Null(imageInfo);
    }

    [Fact]
    public async Task Should_return_null_if_stream_is_an_pdf()
    {
        await using var testImage = GetImage("sample.pdf");

        var imageInfo = await sut.GetImageInfoAsync(testImage.Stream, testImage.MimeType);

        Assert.Null(imageInfo);
    }

    protected FileStream GetOutputStream(string prefix, string? extension = null)
    {
        Directory.CreateDirectory("images/out");

        return new FileStream($"images/out/{prefix}.{Name()}.{extension ?? "png"}", FileMode.Create);
    }

    protected TestImage GetImage(ImageFormat format)
    {
        return GetImage($"logo.{format.ToString().ToLowerInvariant()}");
    }

    protected TestImage GetRotatedJpeg()
    {
        return GetImage("logo-wide-rotated.jpeg");
    }

    protected TestImage GetImage(string fileName)
    {
        static string GetMimeType(string fileName)
        {
            var extension = fileName.Split('.')[^1];

            var mimeType = $"image/{extension}";

            if (string.Equals(extension, "tga", StringComparison.OrdinalIgnoreCase))
            {
                mimeType = "image/x-tga";
            }

            return mimeType;
        }

        var filePath = Path.Combine("Images", fileName);
        var fileType = GetMimeType(fileName);

        return new TestImage(fileType, new FileStream(filePath, FileMode.Open));
    }

#pragma warning disable SA1313 // Parameter names should begin with lower-case letter
    protected sealed record TestImage(string MimeType, Stream Stream) : IAsyncDisposable
#pragma warning restore SA1313 // Parameter names should begin with lower-case letter
    {
        public long Length => Stream.Length;

        public ValueTask DisposeAsync()
        {
            return Stream.DisposeAsync();
        }
    }
}
