using System.Text.Json;
using Pmemo.Core.Imaging;
using Pmemo.Core.Models;
using Xunit;

namespace Pmemo.Core.Tests;

/// <summary>保存形式（JSON）の互換性を守るためのテスト。</summary>
public class SaveFormatTests
{
    private const string LegacyJson = """
        {"Orientation":"Landscape","Blocks":[
          {"Id":"3f2504e0-4f89-11d3-9a0c-0305e82c3301","Kind":"Image","X":1,"Y":2,"Width":3,"Height":4,
           "Text":"","RichTextXaml":"","ImageBase64":"AA==","CropX":1,"CropY":2,"CropWidth":3,"CropHeight":4,
           "FontSize":18,"Bold":false,"TextColor":"#202020","Alignment":"Left"}]}
        """;

    [Fact]
    public void LoadsDocumentsSavedByEarlierVersions()
    {
        var document = JsonSerializer.Deserialize<DocumentModel>(LegacyJson)!;

        Assert.Equal(PageOrientation.Landscape, document.Orientation);
        var block = Assert.Single(document.Blocks);
        Assert.Equal(BlockKind.Image, block.Kind);
        Assert.Equal(new PixelRect(1, 2, 3, 4), block.Crop);
        Assert.Equal("AA==", block.ImageBase64);
    }

    [Fact]
    public void WritesEnumsAsNamesAndOmitsDerivedCrop()
    {
        var document = new DocumentModel { Blocks = [new BlockModel { Kind = BlockKind.Image }] };

        var json = JsonSerializer.Serialize(document);

        Assert.Contains("\"Orientation\":\"Portrait\"", json);
        Assert.Contains("\"Kind\":\"Image\"", json);
        Assert.DoesNotContain("\"Crop\":", json);
    }

    [Fact]
    public void Crop_ReturnsNullUntilAllFieldsAreValid()
    {
        var block = new BlockModel { CropX = 1, CropY = 2, CropWidth = 0, CropHeight = 4 };
        Assert.Null(block.Crop);

        block.Crop = new PixelRect(5, 6, 7, 8);
        Assert.Equal(5, block.CropX);
        Assert.Equal(8, block.CropHeight);

        block.Crop = null;
        Assert.Null(block.CropX);
        Assert.Null(block.CropWidth);
    }
}
