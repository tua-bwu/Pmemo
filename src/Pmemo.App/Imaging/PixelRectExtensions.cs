// 役割: Core の PixelRect と WPF の Int32Rect の相互変換。
using System.Windows;
using Pmemo.Core.Imaging;

namespace Pmemo.App;

internal static class PixelRectExtensions
{
    public static Int32Rect ToInt32Rect(this PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
    public static PixelRect ToPixelRect(this Int32Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}
