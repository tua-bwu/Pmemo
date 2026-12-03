// 役割: 画像データ（バイト列・写真オブジェクト）をWPFのBitmapImageに読み込む。
using System.IO;
using System.Windows.Media.Imaging;
using Pmemo.Core.Models;

namespace Pmemo.App;

internal static class ImageLoader
{
    public static BitmapImage FromBytes(byte[] bytes)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = new MemoryStream(bytes);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapImage FromBlock(BlockModel block)
    {
        if (string.IsNullOrWhiteSpace(block.ImageBase64))
            throw new InvalidDataException("画像データがありません。");
        return FromBytes(Convert.FromBase64String(block.ImageBase64));
    }
}
