using Pmemo.Core.Imaging;
using Xunit;

namespace Pmemo.Core.Tests;

public class CropMathTests
{
    [Fact]
    public void TopLeftCrop_WideSourceKeepsFullHeight()
    {
        Assert.Equal(new PixelRect(0, 0, 500, 500), CropMath.TopLeftCrop(1000, 500, 100, 100));
    }

    [Fact]
    public void TopLeftCrop_TallSourceKeepsFullWidth()
    {
        Assert.Equal(new PixelRect(0, 0, 500, 500), CropMath.TopLeftCrop(500, 1000, 100, 100));
    }

    [Fact]
    public void Normalize_ClampsIntoSource()
    {
        Assert.Equal(new PixelRect(0, 0, 100, 50), CropMath.Normalize(new PixelRect(-5, -5, 5000, 5000), 100, 50));
    }

    [Fact]
    public void IsInside_RejectsRectOutsideSource()
    {
        Assert.True(CropMath.IsInside(new PixelRect(0, 0, 100, 50), 100, 50));
        Assert.False(CropMath.IsInside(new PixelRect(1, 0, 100, 50), 100, 50));
        Assert.False(CropMath.IsInside(new PixelRect(-1, 0, 10, 10), 100, 50));
    }

    [Fact]
    public void MinScale_CoversFrameInBothDirections()
    {
        Assert.Equal(0.2, CropMath.MinScale(1000, 500, 200, 100), 9);
        Assert.Equal(0.4, CropMath.MinScale(1000, 500, 200, 200), 9);
    }

    [Fact]
    public void ScaleFor_FillsFrameWithCrop()
    {
        Assert.Equal(0.2, CropMath.ScaleFor(new PixelRect(0, 0, 500, 500), 100, 100), 9);
    }

    [Fact]
    public void ClampImagePosition_KeepsFrameInsideImage()
    {
        // 画像（長さ300）が枠（開始50・長さ100）を覆う範囲は -150 .. 50
        Assert.Equal(10, CropMath.ClampImagePosition(10, 50, 100, 300));
        Assert.Equal(50, CropMath.ClampImagePosition(100, 50, 100, 300));
        Assert.Equal(-150, CropMath.ClampImagePosition(-500, 50, 100, 300));
    }

    [Fact]
    public void ClampImagePosition_ToleratesImageSlightlySmallerThanFrame()
    {
        Assert.Equal(50, CropMath.ClampImagePosition(0, 50, 100, 99.9999999));
    }

    [Fact]
    public void FromView_WholeImageWhenScaleIsMinimum()
    {
        Assert.Equal(new PixelRect(0, 0, 1000, 500), CropMath.FromView(1000, 500, 200, 100, 0.2, 0, 0));
    }

    [Fact]
    public void FromView_OffsetMovesTheVisibleRange()
    {
        // 拡大率0.5・枠200x100 → 画像上では400x200の範囲。左上の差(100,50)DIP = 画像上の(200,100)。
        Assert.Equal(new PixelRect(200, 100, 400, 200), CropMath.FromView(1000, 500, 200, 100, 0.5, 100, 50));
    }
}
