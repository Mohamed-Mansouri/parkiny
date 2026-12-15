using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="LevelImageRules"/> (003 T015; data-model.md <c>LevelImage.ContentType</c>,
/// <c>LevelImage.Bytes</c>, <c>LevelImage.PixelWidth</c>, <c>LevelImage.PixelHeight</c>; research.md R4).
/// </summary>
public sealed class LevelImageRulesTests
{
    [Fact]
    public void A_png_is_recognised_by_its_first_bytes_and_its_size_is_read()
    {
        var check = LevelImageRules.Check(TestImages.Png(640, 480));

        Assert.True(check.IsValid);
        Assert.Equal((LevelImageRules.Png, 640, 480), (check.ContentType, check.PixelWidth, check.PixelHeight));
    }

    [Fact]
    public void A_jpeg_is_recognised_by_its_first_bytes_and_its_size_is_read()
    {
        var check = LevelImageRules.Check(TestImages.Jpeg(1600, 900));

        Assert.True(check.IsValid);
        Assert.Equal((LevelImageRules.Jpeg, 1600, 900), (check.ContentType, check.PixelWidth, check.PixelHeight));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    [InlineData(5, false)]
    [InlineData(8, false)]
    public void Exif_orientations_5_to_8_swap_width_and_height(int orientation, bool bigEndian)
    {
        var check = LevelImageRules.Check(TestImages.Jpeg(1600, 900, orientation, bigEndian));

        var swapped = orientation is >= 5 and <= 8;
        Assert.Equal(swapped ? (900, 1600) : (1600, 900), (check.PixelWidth, check.PixelHeight));
    }

    [Fact]
    public void The_type_comes_from_the_bytes_not_the_name()
    {
        // A text file renamed .png, and a PNG whose bytes are a JPEG's: only the bytes count.
        Assert.Equal(ImageErrors.ImageType, LevelImageRules.Check(TestImages.Text()).Error);
        Assert.Equal(LevelImageRules.Jpeg, LevelImageRules.SniffType(TestImages.Jpeg()));
    }

    [Theory]
    [InlineData("GIF89a")]
    [InlineData("%PDF-1.7")]
    [InlineData("")]
    public void Other_files_are_image_type(string start)
    {
        Assert.Equal(ImageErrors.ImageType, LevelImageRules.Check(System.Text.Encoding.ASCII.GetBytes(start + "0000000000000000000000")).Error);
    }

    [Fact]
    public void A_truncated_header_is_image_type()
    {
        Assert.Equal(ImageErrors.ImageType, LevelImageRules.Check(TestImages.Png()[..20]).Error);
        Assert.Equal(ImageErrors.ImageType, LevelImageRules.Check(TestImages.Jpeg()[..6]).Error);
    }

    [Fact]
    public void Ten_megabytes_is_accepted_and_one_byte_more_is_too_large()
    {
        Assert.True(LevelImageRules.Check(TestImages.PngOfLength(10_485_760)).IsValid);
        Assert.Equal(ImageErrors.ImageTooLarge, LevelImageRules.Check(TestImages.PngOfLength(10_485_761)).Error);
    }
}
