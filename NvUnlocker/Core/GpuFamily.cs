namespace NvUnlocker.Core;

/// <summary>
/// 显卡代际枚举。数字即 make-usbroot 的 -Family 参数值。
/// </summary>
public enum GpuFamily
{
    Unknown = 0,
    /// <summary>GTX 16 系（Turing TU116/TU117）</summary>
    G16 = 16,
    /// <summary>RTX 20 系（Turing TU102/TU104/TU106）</summary>
    G20 = 20,
    /// <summary>RTX 30 系（Ampere GA10x）</summary>
    G30 = 30,
    /// <summary>RTX 40 系（Ada AD10x）</summary>
    G40 = 40,
}

public static class GpuFamilyUtil
{
    public static string DisplayName(this GpuFamily f) => f switch
    {
        GpuFamily.G16 => "GTX 16 系",
        GpuFamily.G20 => "RTX 20 系",
        GpuFamily.G30 => "RTX 30 系",
        GpuFamily.G40 => "RTX 40 系",
        _ => "未知",
    };
}
