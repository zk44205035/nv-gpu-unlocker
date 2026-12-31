namespace NvUnlocker.Core;

/// <summary>
/// 帮助指导：一个操作步骤。
/// </summary>
public class GuideStep
{
    public int Number { get; set; }
    public string Title { get; init; }
    /// <summary>自然语言详细说明，支持多行。</summary>
    public string Description { get; init; }
    /// <summary>图片资源名（Assets/images/ 下的文件名），可为空。</summary>
    public string ImageFile { get; init; }
    /// <summary>图片说明文字。</summary>
    public string ImageCaption { get; init; }
    /// <summary>注意事项/提醒（自然语言）。</summary>
    public string Warning { get; init; }
}

/// <summary>
/// 某个显卡代际的完整指导。
/// </summary>
public class FamilyGuide
{
    public GpuFamily Family { get; init; }
    public string Intro { get; init; }
    public List<GuideStep> Steps { get; init; } = new();
}
