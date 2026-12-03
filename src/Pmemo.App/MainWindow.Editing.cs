// 役割: メイン画面から開く、文章・写真の編集ダイアログ。
using System.Windows;
using Pmemo.Core.History;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class MainWindow
{
    private void EditText(BlockModel block)
    {
        // 文章の編集履歴は、オブジェクトごとに別に持つ（紙面全体の履歴とは分ける）
        if (!_textHistories.TryGetValue(block.Id, out var textHistory))
            _textHistories[block.Id] = textHistory = new UndoManager();

        var dialog = new TextEditorWindow(
            RichTextCodec.CreateDocument(block.RichTextXaml, block.Text), block, textHistory,
            _caretOffsets.GetValueOrDefault(block.Id, int.MaxValue)) { Owner = this };
        var accepted = dialog.ShowDialog() == true;
        _caretOffsets[block.Id] = dialog.CaretOffset;
        if (!accepted) return;

        block.RichTextXaml = dialog.RichTextXaml;
        block.Text = dialog.PlainText;
        RenderBlocks();
    }

    private void EditImage(BlockModel block)
    {
        try
        {
            var bitmap = ImageLoader.FromBlock(block);
            var dialog = new ImageCropWindow(bitmap, block.Width, block.Height, block.Crop?.ToInt32Rect()) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.SelectedCrop is not Int32Rect crop) return;

            _editor.SetCrop(block, crop.ToPixelRect());
            RenderBlocks();
            Select(block.Id);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"画像トリミング編集を開けませんでした。\n{ex.Message}",
                "画像編集エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
