// 役割: 文書への編集操作（追加・削除・移動・サイズ変更・トリミング・用紙方向）と、その履歴登録。
// 画面側はこのクラスの操作を呼び、結果を描き直すだけにする。画面に依存しない。
using Pmemo.Core.History;
using Pmemo.Core.Imaging;
using Pmemo.Core.Layout;
using Pmemo.Core.Models;

namespace Pmemo.Core.Editing;

public sealed class DocumentEditor
{
    public DocumentModel Document { get; private set; } = new();

    /// <summary>紙面全体の操作履歴。文章編集中の履歴は、画面側がオブジェクトごとに別に持つ。</summary>
    public UndoManager History { get; } = new();

    public PageSize PageSize => Units.PageSizeOf(Document.Orientation);

    /// <summary>現在の紙面に対するレイアウト計算。呼ぶたびに最新のオブジェクト一覧で作る。</summary>
    public PageLayout Layout => new(Document.Blocks, PageSize.Width, PageSize.Height);

    public bool Undo() => History.Undo();
    public bool Redo() => History.Redo();

    /// <summary>文書を差し替える（読み込み）。履歴を消し、重なりを解消する。</summary>
    public void Load(DocumentModel document)
    {
        Document = document;
        History.Clear();
        Layout.ArrangeWithoutOverlap();
    }

    public void AddBlock(BlockModel block)
    {
        Document.Blocks.Add(block);
        History.Record(new DelegateCommand(
            block.Kind == BlockKind.Image ? "写真を追加" : "テキストを追加",
            () => Document.Blocks.Remove(block),
            () => Document.Blocks.Add(block),
            EstimateBytes(block)));
    }

    public void RemoveBlock(BlockModel block)
    {
        var index = Document.Blocks.IndexOf(block);
        if (index < 0) return;
        Document.Blocks.RemoveAt(index);
        History.Record(new DelegateCommand("オブジェクトを削除",
            () => Document.Blocks.Insert(Math.Clamp(index, 0, Document.Blocks.Count), block),
            () => Document.Blocks.Remove(block),
            EstimateBytes(block)));
    }

    /// <summary>移動が終わったときに呼ぶ。動いていなければ記録しない。</summary>
    public void RecordMove(BlockModel block, PagePoint before)
    {
        var after = new PagePoint(block.X, block.Y);
        if (before == after) return;
        History.Record(new DelegateCommand("配置を移動",
            () => SetPosition(block, before),
            () => SetPosition(block, after)));
    }

    /// <summary>サイズ変更が終わったときに呼ぶ。変わっていなければ記録しない。</summary>
    public void RecordResize(BlockModel block, PageSize before)
    {
        var after = new PageSize(block.Width, block.Height);
        if (before == after) return;
        History.Record(new DelegateCommand("サイズ変更",
            () => SetSize(block, before),
            () => SetSize(block, after)));
    }

    public void SetCrop(BlockModel block, PixelRect? crop)
    {
        var before = block.Crop;
        block.Crop = crop;
        History.Record(new DelegateCommand("画像をトリミング",
            () => block.Crop = before,
            () => block.Crop = crop));
    }

    public void ChangeOrientation(PageOrientation orientation)
    {
        if (Document.Orientation == orientation) return;
        var beforeOrientation = Document.Orientation;
        var beforePositions = SnapshotPositions();
        Document.Orientation = orientation;
        Layout.ArrangeWithoutOverlap();
        var afterPositions = SnapshotPositions();
        History.Record(new DelegateCommand("用紙方向を変更",
            () => ApplyLayout(beforeOrientation, beforePositions),
            () => ApplyLayout(orientation, afterPositions)));
    }

    private Dictionary<Guid, PagePoint> SnapshotPositions() =>
        Document.Blocks.ToDictionary(b => b.Id, b => new PagePoint(b.X, b.Y));

    private void ApplyLayout(PageOrientation orientation, Dictionary<Guid, PagePoint> positions)
    {
        Document.Orientation = orientation;
        foreach (var block in Document.Blocks)
            if (positions.TryGetValue(block.Id, out var position))
                SetPosition(block, position);
    }

    private static void SetPosition(BlockModel block, PagePoint position)
    {
        block.X = position.X;
        block.Y = position.Y;
    }

    private static void SetSize(BlockModel block, PageSize size)
    {
        block.Width = size.Width;
        block.Height = size.Height;
    }

    // 履歴が保持するデータ量の目安（画像と文章が大部分）。
    private static long EstimateBytes(BlockModel block) =>
        Math.Max(128, ((long)(block.ImageBase64?.Length ?? 0) + (block.RichTextXaml?.Length ?? 0)) * sizeof(char));
}
