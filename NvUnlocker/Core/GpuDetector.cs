using System.Management;

namespace NvUnlocker.Core;

/// <summary>
/// 显卡信息与代际检测。
/// </summary>
public class GpuInfo
{
    public string Name { get; init; }
    public GpuFamily Family { get; init; }

    public override string ToString() => $"{Name}（{Family.DisplayName()}）";
}

public static class GpuDetector
{
    /// <summary>
    /// 通过 WMI 枚举所有 NVIDIA 显卡，映射到代际。
    /// </summary>
    public static List<GpuInfo> Detect()
    {
        var result = new List<GpuInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name FROM Win32_VideoController");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = obj["Name"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;
                var fam = MatchFamily(name);
                // 只关心能识别的 NVIDIA 卡
                if (fam != GpuFamily.Unknown || IsNvidia(name))
                {
                    result.Add(new GpuInfo { Name = name.Trim(), Family = fam });
                }
            }
        }
        catch
        {
            // WMI 不可用时返回空，交由上层处理
        }
        return result;
    }

    public static bool IsNvidia(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("nvidia") || n.Contains("geforce") || n.Contains("rtx")
            || n.Contains("gtx") || n.Contains("quadro") || n.Contains("cmp");
    }

    /// <summary>
    /// 根据显卡名称推断代际。规则按名称中的型号关键字匹配。
    /// 支持：GTX 16xx / RTX 20xx / RTX 30xx / RTX 40xx，以及 CMP 矿卡、Quadro 对应代际。
    /// </summary>
    public static GpuFamily MatchFamily(string name)
    {
        var n = name.ToLowerInvariant();

        // 40 系：RTX 40xx / RTX 4050/4060/4070/4080/4090 / Laptop 同
        if (n.Contains("rtx 40") || n.Contains("rtx 4050") || n.Contains("rtx 4060")
            || n.Contains("rtx 4070") || n.Contains("rtx 4080") || n.Contains("rtx 4090")
            || Regex40().IsMatch(n))
            return GpuFamily.G40;

        // 30 系（CMP 90HX 是 GA102；CMP 40HX/50HX 是 TU106，属于 20 系，见下）
        if (n.Contains("rtx 30") || Regex30().IsMatch(n) || n.Contains("cmp 90hx"))
            return GpuFamily.G30;

        // 20 系（RTX 20xx + CMP 40HX/50HX 都是 Turing TU10x，对应 -Family 20）
        if (n.Contains("rtx 20") || Regex20().IsMatch(n)
            || n.Contains("cmp 40hx") || n.Contains("cmp 50hx"))
            return GpuFamily.G20;

        // 16 系（CMP 30HX 是 TU116，属于 tu11x，对应 -Family 16）
        if (n.Contains("gtx 16") || Regex16().IsMatch(n) || n.Contains("cmp 30hx"))
            return GpuFamily.G16;

        // Quadro 按型号归属（RTX 架构的 Quadro）
        if (n.Contains("quadro rtx 4000") || n.Contains("quadro rtx 5000")
            || n.Contains("quadro rtx 6000") || n.Contains("quadro rtx 8000")
            || n.Contains("rtx a") || n.Contains("quadro t"))
            return GpuFamily.G20;

        if (n.Contains("quadro rtx a4000") || n.Contains("quadro rtx a5000")
            || n.Contains("quadro rtx a6000") || n.Contains("rtx a2")
            || n.Contains("rtx a4") || n.Contains("rtx a5"))
            return GpuFamily.G30;

        if (n.Contains("rtx a6000 ada") || n.Contains("rtx a") && n.Contains("ada")
            || n.Contains("l40"))
            return GpuFamily.G40;

        return GpuFamily.Unknown;
    }

    private static System.Text.RegularExpressions.Regex Regex40() =>
        new(@"rtx\s?4\d{3}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static System.Text.RegularExpressions.Regex Regex30() =>
        new(@"rtx\s?3\d{3}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static System.Text.RegularExpressions.Regex Regex20() =>
        new(@"rtx\s?2\d{3}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static System.Text.RegularExpressions.Regex Regex16() =>
        new(@"gtx\s?16\d{2}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}
