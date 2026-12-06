// 役割: 文字サイズ（ポイント）の一覧、拡大・縮小ボタンの刻み、入力文字列の読み取り。画面に依存しない。
using System.Globalization;

namespace Pmemo.Core.Text;

public static class FontSizeSteps
{
    public const double Min = 1;
    public const double Max = 1638;

    /// <summary>サイズ欄の一覧（Word 2003 と同じ）。</summary>
    public static IReadOnlyList<double> Standard { get; } =
        [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>
    /// 拡大・縮小ボタンで次になるサイズ。一覧の次の値へ進み、一覧の範囲外では
    /// 拡大は +10、縮小は −1 ずつ（Word と同じ）。
    /// </summary>
    public static double Next(double current, bool larger)
    {
        if (larger)
        {
            foreach (var size in Standard)
                if (size > current + 0.01) return size;
            return Math.Min(Max, current + 10);
        }
        if (current <= Standard[0] + 0.01) return Math.Max(Min, current - 1);
        for (var i = Standard.Count - 1; i >= 0; i--)
            if (Standard[i] < current - 0.01) return Standard[i];
        return Standard[0];
    }

    /// <summary>サイズ欄に入力された文字列を読む。「10.5」「10,5」どちらも可。範囲外は丸める。</summary>
    public static bool TryParse(string? text, out double points)
    {
        points = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalized = text.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value) || value <= 0)
            return false;
        points = Math.Clamp(value, Min, Max);
        return true;
    }
}
