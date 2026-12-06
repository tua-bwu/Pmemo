// 役割: 編集前後の文字列の違いから、元に戻す／やり直し後のカーソル位置を求める。画面に依存しない。
namespace Pmemo.Core.Text;

public static class TextDiff
{
    /// <summary>
    /// after の中で、変更された部分の終わりの位置（文字数）。
    /// 入力を元に戻したときは削除された位置、削除を元に戻したときは復元された文字列の直後になる。
    /// </summary>
    public static int ChangedRegionEnd(string before, string after)
    {
        var limit = Math.Min(before.Length, after.Length);
        var prefix = 0;
        while (prefix < limit && before[prefix] == after[prefix]) prefix++;
        var suffix = 0;
        while (suffix < limit - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix]) suffix++;
        return after.Length - suffix;
    }
}
