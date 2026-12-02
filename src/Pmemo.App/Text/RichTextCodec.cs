// 役割: 文章オブジェクトのリッチテキスト（FlowDocument）の生成・保存形式（XAML）との相互変換。
// 初期の書式（ＭＳ 明朝 10.5pt、段落間の余白なし）はここで決める。
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Pmemo.Core;

namespace Pmemo.App;

internal static class RichTextCodec
{
    private const string DefaultFontName = "MS Mincho";

    /// <summary>保存されたXAMLから文書を作る。読めなければプレーンテキストで作る。</summary>
    public static FlowDocument CreateDocument(string? xaml, string? plainText)
    {
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            ColumnWidth = double.PositiveInfinity,
            FontFamily = new FontFamily(DefaultFontName),
            FontSize = Units.PointsToDip(Units.DefaultFontPoints)
        };
        var paragraphStyle = new Style(typeof(Paragraph));
        paragraphStyle.Setters.Add(new Setter(System.Windows.Documents.Block.MarginProperty, new Thickness(0)));
        document.Resources.Add(typeof(Paragraph), paragraphStyle);

        if (!string.IsNullOrWhiteSpace(xaml))
        {
            try
            {
                LoadXaml(document, xaml);
                return document;
            }
            catch { /* 破損データはプレーンテキストで表示 */ }
        }

        document.Blocks.Add(new Paragraph(new Run(plainText ?? "")) { Margin = new Thickness(0) });
        return document;
    }

    public static void LoadXaml(FlowDocument document, string xaml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xaml));
        new TextRange(document.ContentStart, document.ContentEnd).Load(stream, DataFormats.Xaml);
    }

    public static string ToXaml(FlowDocument document)
    {
        using var stream = new MemoryStream();
        new TextRange(document.ContentStart, document.ContentEnd).Save(stream, DataFormats.Xaml);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string ToPlainText(FlowDocument document) =>
        new TextRange(document.ContentStart, document.ContentEnd).Text.TrimEnd('\r', '\n');
}
