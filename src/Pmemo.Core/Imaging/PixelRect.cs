// 役割: 元画像のピクセル座標での矩形。
namespace Pmemo.Core.Imaging;

public readonly record struct PixelRect(int X, int Y, int Width, int Height);
