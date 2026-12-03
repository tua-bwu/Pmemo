// 役割: メイン画面の入口（起動、ボタン操作、キー操作）。
// 同じクラスを次のファイルに分けている:
//   MainWindow.Blocks.cs  … オブジェクトの表示と選択
//   MainWindow.Drag.cs    … ドラッグ移動とサイズ変更
//   MainWindow.Editing.cs … 文章・写真の編集ダイアログ
//   MainWindow.File.cs    … 保存と読み込み
// 文書の変更と履歴は DocumentEditor（Pmemo.Core）が担当し、ここでは描き直しだけを行う。
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Pmemo.Core.Editing;
using Pmemo.Core.History;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class MainWindow : Window
{
    private readonly DocumentEditor _editor = new();
    private readonly Dictionary<Guid, FrameworkElement> _views = new();
    private readonly Dictionary<Guid, int> _caretOffsets = new();
    private readonly Dictionary<Guid, UndoManager> _textHistories = new();
    private Guid? _selectedId;

    private DocumentModel Document => _editor.Document;

    public MainWindow()
    {
        InitializeComponent();
        SetPageSize();
        StatusText.Text = "配置オブジェクトを選択して移動・編集できます";
        RenderBlocks();
    }

    private void SetPageSize()
    {
        var page = _editor.PageSize;
        var portrait = Document.Orientation == PageOrientation.Portrait;
        PortraitButton.IsChecked = portrait;
        LandscapeButton.IsChecked = !portrait;
        Paper.Width = page.Width;
        Paper.Height = page.Height;
        PageCanvas.Width = page.Width;
        PageCanvas.Height = page.Height;
        Workspace.Width = page.Width;
        Workspace.Height = page.Height;
    }

    private void AddPhoto_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "写真を選択", Filter = "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif|すべてのファイル|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var bytes = File.ReadAllBytes(dialog.FileName);
            var bitmap = ImageLoader.FromBytes(bytes);
            var scale = Math.Min(BlockDefaults.PhotoMaxWidth / bitmap.PixelWidth, BlockDefaults.PhotoMaxHeight / bitmap.PixelHeight);
            var block = new BlockModel
            {
                Kind = BlockKind.Image,
                Width = bitmap.PixelWidth * scale,
                Height = bitmap.PixelHeight * scale,
                ImageBase64 = Convert.ToBase64String(bytes)
            };
            if (!TryPlace(block, BlockDefaults.PhotoOrigin, BlockDefaults.PhotoOrigin)) return;
            _editor.AddBlock(block);
            Select(block.Id);
            RenderBlocks();
        }
        catch (Exception ex) { MessageBox.Show($"写真を読み込めませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        var block = new BlockModel { Width = BlockDefaults.TextWidth, Height = BlockDefaults.TextHeight };
        if (!TryPlace(block, BlockDefaults.TextOrigin, BlockDefaults.TextOrigin)) return;
        _editor.AddBlock(block);
        RenderBlocks();
        Select(block.Id);
        EditText(block);
    }

    // 重ならない位置を探して配置する。空きがなければ案内を出して false を返す。
    private bool TryPlace(BlockModel block, double wantedX, double wantedY)
    {
        if (_editor.Layout.FindNearestFreePosition(block, wantedX, wantedY) is not { } position)
        {
            MessageBox.Show("紙面に配置できる空き領域がありません。", "配置できません", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        block.X = position.X;
        block.Y = position.Y;
        return true;
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => StepHistory(undo: true);
    private void Redo_Click(object sender, RoutedEventArgs e) => StepHistory(undo: false);

    private void StepHistory(bool undo)
    {
        if (!(undo ? _editor.Undo() : _editor.Redo())) return;
        SetPageSize(); // 用紙方向の変更も履歴の対象
        RenderBlocks();
    }

    private void Portrait_Click(object sender, RoutedEventArgs e) => ChangeOrientation(PageOrientation.Portrait);
    private void Landscape_Click(object sender, RoutedEventArgs e) => ChangeOrientation(PageOrientation.Landscape);

    private void ChangeOrientation(PageOrientation orientation)
    {
        _editor.ChangeOrientation(orientation);
        SetPageSize();
        RenderBlocks();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (IsTextEditing())
        {
            base.OnPreviewKeyDown(e);
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z) { StepHistory(undo: true); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) { StepHistory(undo: false); e.Handled = true; }
        else if (e.Key == Key.Delete && _selectedId is Guid id)
        {
            _editor.RemoveBlock(FindBlock(id));
            _selectedId = null;
            RenderBlocks();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private bool IsTextEditing() => Keyboard.FocusedElement is TextBoxBase;
}
