// 役割: 写真の「枠」「拡大率」「表示位置」と、保存するトリミング範囲の相互変換。
// 画像トリミングの計算はここに集約する。画面に依存しない。
namespace Pmemo.Core.Imaging;

public static class CropMath
{
    /// <summary>マウスホイール1目盛りあたりの拡大縮小の倍率。</summary>
    public const double WheelStep = 1.12;

    /// <summary>拡大率の上限（枠を満たす最小の拡大率に対する倍率）。</summary>
    public const double MaxZoomFactor = 30;

    /// <summary>枠の縦横比に合わせた、画像の左上を起点とする最大のトリミング範囲。</summary>
    public static PixelRect TopLeftCrop(int sourceWidth, int sourceHeight, double frameWidth, double frameHeight)
    {
        var ratio = frameWidth / frameHeight;
        var sourceRatio = (double)sourceWidth / sourceHeight;
        if (sourceRatio > ratio)
            return new PixelRect(0, 0, Math.Max(1, (int)Math.Round(sourceHeight * ratio)), sourceHeight);
        return new PixelRect(0, 0, sourceWidth, Math.Max(1, (int)Math.Round(sourceWidth / ratio)));
    }

    /// <summary>トリミング範囲を元画像の内側に収める。</summary>
    public static PixelRect Normalize(PixelRect rect, int sourceWidth, int sourceHeight)
    {
        var x = Math.Clamp(rect.X, 0, sourceWidth - 1);
        var y = Math.Clamp(rect.Y, 0, sourceHeight - 1);
        return new PixelRect(x, y,
            Math.Clamp(rect.Width, 1, sourceWidth - x),
            Math.Clamp(rect.Height, 1, sourceHeight - y));
    }

    /// <summary>トリミング範囲が元画像の内側に完全に収まっているか。</summary>
    public static bool IsInside(PixelRect crop, int sourceWidth, int sourceHeight) =>
        crop.X >= 0 && crop.Y >= 0 &&
        crop.X + crop.Width <= sourceWidth && crop.Y + crop.Height <= sourceHeight;

    /// <summary>枠を隙間なく満たせる最小の拡大率（元画像1ピクセルあたりのDIP）。</summary>
    public static double MinScale(int sourceWidth, int sourceHeight, double frameWidth, double frameHeight) =>
        Math.Max(frameWidth / sourceWidth, frameHeight / sourceHeight);

    /// <summary>指定のトリミング範囲を枠いっぱいに表示するときの拡大率。</summary>
    public static double ScaleFor(PixelRect crop, double frameWidth, double frameHeight) =>
        Math.Max(frameWidth / crop.Width, frameHeight / crop.Height);

    /// <summary>
    /// 画像の位置を、枠が画像の外へ出ない範囲に収める（1軸分）。
    /// 丸め誤差で画像が枠より極小量だけ小さい場合も例外にならない。
    /// </summary>
    public static double ClampImagePosition(double position, double frameStart, double frameLength, double imageLength)
    {
        var min = Math.Min(frameStart, frameStart + frameLength - imageLength);
        return Math.Clamp(position, min, frameStart);
    }

    /// <summary>
    /// 表示状態からトリミング範囲を求める。
    /// offsetX/offsetY は「枠の左上 − 画像の左上」（DIP）。結果は枠と同じ縦横比になる。
    /// </summary>
    public static PixelRect FromView(int sourceWidth, int sourceHeight, double frameWidth, double frameHeight,
        double scale, double offsetX, double offsetY)
    {
        var x = offsetX / scale;
        var y = offsetY / scale;
        var w = frameWidth / scale;
        var h = frameHeight / scale;
        var left = Math.Clamp((int)Math.Floor(x), 0, sourceWidth - 1);
        var top = Math.Clamp((int)Math.Floor(y), 0, sourceHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling(x + w), left + 1, sourceWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(y + h), top + 1, sourceHeight);
        var cropWidth = right - left;
        var cropHeight = bottom - top;
        var ratio = frameWidth / frameHeight;
        if ((double)cropWidth / cropHeight > ratio) cropWidth = Math.Max(1, (int)Math.Floor(cropHeight * ratio));
        else cropHeight = Math.Max(1, (int)Math.Floor(cropWidth / ratio));
        cropWidth = Math.Min(cropWidth, sourceWidth - left);
        cropHeight = Math.Min(cropHeight, sourceHeight - top);
        return new PixelRect(left, top, Math.Max(1, cropWidth), Math.Max(1, cropHeight));
    }
}
