using Majik.Client.Ui.Imaging;

namespace Majik.Client.Ui.Tests;

public class ImagingTests
{
    private static RgbaImage Solid(int w, int h, byte r, byte g, byte b)
    {
        var img = new RgbaImage(w, h);
        img.Fill(0, 0, w, h, (r, g, b, 255));
        return img;
    }

    [Fact]
    public void Png_RoundTrips()
    {
        var img = Solid(37, 21, 10, 20, 30);
        img[5, 7] = (200, 100, 50, 128);
        var back = Png.Decode(Png.Encode(img));
        back.Width.Should().Be(37);
        back.Height.Should().Be(21);
        back.Pixels.Should().Equal(img.Pixels);
    }

    [Fact]
    public void IdenticalImages_HaveNoChange()
    {
        var r = ImageDiff.Compare(Solid(64, 64, 1, 2, 3), Solid(64, 64, 1, 2, 3));
        r.ChangedPixels.Should().Be(0);
        r.Regions.Should().BeEmpty();
        r.Passes(ImageDiff.DefaultThreshold).Should().BeTrue();
    }

    [Fact]
    public void SmallDifferences_AreWithinTolerance() =>
        ImageDiff.Compare(Solid(32, 32, 100, 100, 100), Solid(32, 32, 110, 100, 100)).ChangedPixels.Should().Be(0);

    [Fact]
    public void ChangedBlock_IsCountedAndBoxed()
    {
        var a = Solid(100, 100, 0, 0, 0);
        var b = Solid(100, 100, 0, 0, 0);
        b.Fill(40, 40, 10, 10, (255, 255, 255, 255));
        var r = ImageDiff.Compare(a, b);
        r.ChangedPixels.Should().Be(100);
        r.ChangedFraction.Should().BeApproximately(0.01, 1e-9);
        r.Passes(ImageDiff.DefaultThreshold).Should().BeFalse();
        r.Regions.Should().ContainSingle().Which.X.Should().BeLessThanOrEqualTo(40);
        r.Diff[45, 45].Should().Be(((byte)255, (byte)48, (byte)48, (byte)255));
    }

    [Fact]
    public void DifferentSizes_Fail() =>
        ImageDiff.Compare(Solid(10, 10, 0, 0, 0), Solid(12, 10, 0, 0, 0)).Passes(1).Should().BeFalse();

    [Fact]
    public void Downscale_KeepsAspect()
    {
        var d = Solid(1440, 900, 9, 9, 9).Downscale(480);
        d.Width.Should().Be(480);
        d.Height.Should().Be(300);
        d[10, 10].Should().Be(((byte)9, (byte)9, (byte)9, (byte)255));
    }

    [Fact]
    public void ContactSheet_LaysOutLabelledThumbnails()
    {
        var sheet = ContactSheet.Build([("ONE", Solid(200, 100, 50, 50, 50)), ("TWO", Solid(200, 100, 90, 90, 90))], columns: 2, thumbWidth: 100);
        sheet.Width.Should().Be(2 * 108 + 8);
        TinyFont.Has('a').Should().BeTrue();
    }
}
