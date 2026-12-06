using Pmemo.Core.History;
using Pmemo.Core.Text;
using Xunit;

namespace Pmemo.Core.Tests;

public class TextToolsTests
{
    [Theory]
    [InlineData(10, true, 10.5)]
    [InlineData(10.5, true, 11)]
    [InlineData(13, true, 14)]
    [InlineData(72, true, 82)]
    [InlineData(8, true, 9)]
    [InlineData(12, false, 11)]
    [InlineData(13, false, 12)]
    [InlineData(8, false, 7)]
    [InlineData(1, false, 1)]
    [InlineData(100, false, 72)]
    public void Next_StepsLikeWord(double current, bool larger, double expected) =>
        Assert.Equal(expected, FontSizeSteps.Next(current, larger));

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" 10.5 ", 10.5)]
    [InlineData("10,5", 10.5)]
    [InlineData("0.2", 1)]
    [InlineData("99999", 1638)]
    public void TryParse_AcceptsAndClamps(string text, double expected)
    {
        Assert.True(FontSizeSteps.TryParse(text, out var points));
        Assert.Equal(expected, points);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("0")]
    public void TryParse_RejectsInvalid(string text) => Assert.False(FontSizeSteps.TryParse(text, out _));

    [Theory]
    [InlineData("abc", "abcdef", 6)]     // 末尾に入力 → 入力の後ろ
    [InlineData("abcdef", "abc", 3)]     // その入力を元に戻す → 削除された位置
    [InlineData("abXdef", "abcdef", 3)]  // 削除を元に戻す → 復元された文字の後ろ
    [InlineData("abcdef", "abdef", 2)]
    [InlineData("aaa", "aaaa", 4)]
    [InlineData("", "abc", 3)]
    public void ChangedRegionEnd_PointsAfterChange(string before, string after, int expected) =>
        Assert.Equal(expected, TextDiff.ChangedRegionEnd(before, after));

    [Fact]
    public void ReplaceLast_KeepsSingleEntryAndUndoesOnce()
    {
        var manager = new UndoManager();
        var log = new List<string>();
        manager.Record(new DelegateCommand("a", () => log.Add("undo a"), () => { }));
        manager.Record(new DelegateCommand("b", () => log.Add("undo b"), () => { }));
        manager.ReplaceLast(new DelegateCommand("b2", () => log.Add("undo b2"), () => { }));
        Assert.Equal(2, manager.UndoCount);
        manager.Undo();
        Assert.Equal(new[] { "undo b2" }, log);
    }
}
