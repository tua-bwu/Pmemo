// 役割: 文章編集のフォント一覧。日本語Windowsでの表示名（ＭＳ 明朝、游ゴシックなど）で並べる。
using System.Windows.Markup;
using System.Windows.Media;

namespace Pmemo.App;

internal sealed record FontItem(string Name, FontFamily Family);

internal static class FontCatalog
{
    private static readonly Lazy<IReadOnlyList<FontItem>> Cache = new(Load);

    public static IReadOnlyList<FontItem> All => Cache.Value;

    /// <summary>文書中のフォントに対応する一覧の項目。見つからなければ null。</summary>
    public static FontItem? Find(IEnumerable<FontItem> fonts, FontFamily? family) =>
        family is null ? null : fonts.FirstOrDefault(f =>
            f.Family.FamilyNames.Values.Contains(family.Source, StringComparer.OrdinalIgnoreCase)
            || string.Equals(f.Family.Source, family.Source, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<FontItem> Load()
    {
        var japanese = XmlLanguage.GetLanguage("ja-jp");
        return Fonts.SystemFontFamilies
            .Select(f => new FontItem(f.FamilyNames.TryGetValue(japanese, out var name) ? name : f.Source, f))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
