using Microsoft.Win32;
using NvUnlocker.Core;

namespace NvUnlocker;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // 提权 worker 模式：由主界面以管理员身份启动，仅运行 ssdiag 并落盘输出，不创建窗口。
        if (args.Length >= 3 && args[0] == "--ssdiag-worker")
            return SsdiagRunner.RunWorker(args[1], args[2]);
        if (args.Length >= 3 && args[0] == "--ps-worker")
            return SsdiagRunner.RunPowerShellWorker(args[1], args[2]);
        // 诊断用：仅释放/校验内置的 ssdiag 测试工具，并把路径写入 outFile
        if (args.Length >= 2 && args[0] == "--extract-ssdiag")
            return SsdiagRunner.ExtractToolForDiagnostics(args[1]);

        EnableBrowserEmulation();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    /// <summary>
    /// 让 WinForms 的 WebBrowser 控件使用 IE11 内核，
    /// 否则帮助页内嵌的 SVG 示意图无法正常渲染。
    /// </summary>
    private static void EnableBrowserEmulation()
    {
        try
        {
            var exe = Path.GetFileName(Environment.ProcessPath ?? "NvUnlocker.exe");
            using var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION");
            key?.SetValue(exe, 11001, RegistryValueKind.DWord);
        }
        catch
        {
            // 写注册表失败不阻塞启动，帮助页退化为纯文字
        }
    }
}
