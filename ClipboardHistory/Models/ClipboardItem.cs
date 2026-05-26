namespace ClipboardHistory.Models;

/// <summary>
/// 剪贴板历史记录项
/// </summary>
public class ClipboardItem
{
    public long Id { get; set; }
    public string ContentType { get; set; } = "Text";
    public string? TextContent { get; set; }
    public string? ImagePath { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public bool IsPinned { get; set; }
    public string ContentHash { get; set; } = "";

    public string DisplayTime => Timestamp.ToString("MM/dd HH:mm:ss");
    
    public string PreviewText
    {
        get
        {
            if (ContentType == "Image")
                return "[图片]";
            if (string.IsNullOrEmpty(TextContent))
                return "(空)";
            return TextContent.Length > 100 ? TextContent[..100] + "..." : TextContent;
        }
    }
}
