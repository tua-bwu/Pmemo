namespace Pmemo.App.Models;

public sealed class DocumentModel
{
    public string Orientation { get; set; } = "Portrait";
    public List<BlockModel> Blocks { get; set; } = [];
}

public sealed class BlockModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "Text";
    public double X { get; set; } = 20;
    public double Y { get; set; } = 20;
    public double Width { get; set; } = 220;
    public double Height { get; set; } = 100;
    public string Text { get; set; } = "";
    public string RichTextXaml { get; set; } = "";
    public string? ImageBase64 { get; set; }
    // 元画像は保持し、トリミング範囲のみを元画像のピクセル座標で保存する。
    public int? CropX { get; set; }
    public int? CropY { get; set; }
    public int? CropWidth { get; set; }
    public int? CropHeight { get; set; }
    public double FontSize { get; set; } = 18;
    public bool Bold { get; set; }
    public string TextColor { get; set; } = "#202020";
    public string Alignment { get; set; } = "Left";
}
