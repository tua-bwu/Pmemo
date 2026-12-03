// 役割: 保存対象の文書データ。JSONのプロパティ名・列挙名は保存形式なので変更しない。
using System.Text.Json.Serialization;

namespace Pmemo.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PageOrientation { Portrait, Landscape }

public sealed class DocumentModel
{
    public PageOrientation Orientation { get; set; } = PageOrientation.Portrait;
    public List<BlockModel> Blocks { get; set; } = [];
}
