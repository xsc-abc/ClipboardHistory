namespace ClipboardHistory.Models;

/// <summary>
/// 应用设置
/// </summary>
public class AppSettings
{
    public int StorageDays { get; set; } = 3;      // 默认3天
    public int MaxItems { get; set; } = 150;        // 默认150条
    public bool UseTimeLimit { get; set; } = false; // true=按时间, false=按条数
}
