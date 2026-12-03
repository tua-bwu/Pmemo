// 役割: 紙面に置く1個のオブジェクト（写真または文章）のデータ。
// JSONのプロパティ名・列挙名は保存形式なので変更しない。
using System.Text.Json.Serialization;
using Pmemo.Core.Imaging;

namespace Pmemo.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BlockKind { Text, Image }

/// <summary>新規オブジェクトの初期値と、大きさの下限。</summary>
public static class BlockDefaults
{
    public const double MinWidth = 45;
    public const double MinHeight = 35;
    public const double PhotoMaxWidth = 260;
    public const double PhotoMaxHeight = 190;
    public const double PhotoOrigin = 30;
    public const double TextWidth = 260;
    public const double TextHeight = 110;
    public const double TextOrigin = 40;
}

public sealed class BlockModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public BlockKind Kind { get; set; } = BlockKind.Text;
    public double X { get; set; } = 20;
    public double Y { get; set; } = 20;
    public double Width { get; set; } = 220;
    public double Height { get; set; } = 100;

    /// <summary>文章のプレーンテキスト（リッチテキストが読めないときの表示用）。</summary>
    public string Text { get; set; } = "";
    public string RichTextXaml { get; set; } = "";
    public string? ImageBase64 { get; set; }

    // 元画像は保持し、トリミング範囲のみを元画像のピクセル座標で保存する。
    public int? CropX { get; set; }
    public int? CropY { get; set; }
    public int? CropWidth { get; set; }
    public int? CropHeight { get; set; }

    /// <summary>保存されたトリミング範囲。未設定または不正なら null。</summary>
    [JsonIgnore]
    public PixelRect? Crop
    {
        get => CropX is int x && CropY is int y &&
               CropWidth is int width and > 0 && CropHeight is int height and > 0
            ? new PixelRect(x, y, width, height)
            : null;
        set
        {
            CropX = value?.X;
            CropY = value?.Y;
            CropWidth = value?.Width;
            CropHeight = value?.Height;
        }
    }
}
