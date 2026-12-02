// 役割: メイン画面の、プロジェクトファイル（JSON）の保存と読み込み。
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class MainWindow
{
    private static readonly JsonSerializerOptions SaveOptions = new() { WriteIndented = true };

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Pmemo プロジェクト (*.pmemo)|*.pmemo|JSON ファイル (*.json)|*.json", DefaultExt = ".pmemo", FileName = "新しい紙面.pmemo" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(Document, SaveOptions));
            StatusText.Text = "保存しました";
        }
        catch (Exception ex) { MessageBox.Show($"保存できませんでした。\n{ex.Message}", "保存エラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Pmemo プロジェクト (*.pmemo;*.json)|*.pmemo;*.json|すべてのファイル|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            Restore(File.ReadAllText(dialog.FileName));
            StatusText.Text = "読み込みました";
        }
        catch (Exception ex) { MessageBox.Show($"開けませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Restore(string json)
    {
        var restored = JsonSerializer.Deserialize<DocumentModel>(json);
        if (restored is null) return;
        _editor.Load(restored); // 履歴を消し、重なりを解消する
        _textHistories.Clear();
        _caretOffsets.Clear();
        _selectedId = null;
        SetPageSize();
        RenderBlocks();
    }
}
