using System.Diagnostics;
using System.Text;

namespace NvUnlocker.Core;

/// <summary>
/// 制盘与拷盘执行器。调用官方 make-usbroot 脚本，强制显式传 AssetsExe/BootEfi。
/// </summary>
public class UsbMaker
{
    private readonly Action<string> _log;

    public UsbMaker(Action<string> log)
    {
        _log = log;
    }

    /// <summary>
    /// 16/20 系（Turing）开核需要盘根 tx.ini 里的 tpc_unlock = all-off。
    /// 官方 make-usbroot 脚本的交互菜单不包含这一项，所以由本软件自动写入。
    /// 30 系官方不支持自动模式，40 系不适用，都不能写。
    /// </summary>
    public static bool UsesTpcUnlock(GpuFamily family) =>
        family == GpuFamily.G16 || family == GpuFamily.G20;

    /// <summary>
    /// 执行 make-usbroot 制盘。返回生成的 usbroot 目录。
    /// </summary>
    public async Task<string> MakeUsbRootAsync(
        ReleaseDownloadResult release, GpuFamily family,
        string workDir, CancellationToken ct)
    {
        if (release == null) throw new ArgumentNullException(nameof(release));
        if (family == GpuFamily.Unknown) throw new Exception("未确定显卡代际，无法制盘。");

        var makeScript = release.MakeUsbRootPath;
        var isPs1 = makeScript.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase);

        // 关键校验：必须显式传 AssetsExe/BootEfi，避免使用过期内置副本
        if (string.IsNullOrWhiteSpace(release.AssetsExePath) || !File.Exists(release.AssetsExePath))
            throw new Exception("未找到 assets 工具（assets.exe/assets），无法制盘。release 包可能不完整。");
        if (string.IsNullOrWhiteSpace(release.LoaderEfiPath) || !File.Exists(release.LoaderEfiPath))
            throw new Exception("未找到 loader.efi，无法制盘。release 包可能不完整。");

        _log($"开始制盘：目标代际 {family.DisplayName()}（-Family {((int)family)}）");

        var familyArg = ((int)family).ToString();
        // 脚本所在目录作为工作目录，usbroot 会生成在那里
        var scriptDir = Path.GetDirectoryName(makeScript);

        if (isPs1)
        {
            // Windows PowerShell 调用
            var args = BuildPowerShellArgs(makeScript, familyArg,
                release.AssetsExePath, release.LoaderEfiPath);
            await RunProcessAsync("powershell.exe", args, scriptDir, ct);
        }
        else
        {
            // Linux / Git Bash（Windows 上一般走不到，但保留）
            var args = $"--family {familyArg} --assets \"{release.AssetsExePath}\" --boot-efi \"{release.LoaderEfiPath}\" --no-install-prompt --no-marker-prompt --auto-run off";
            await RunProcessAsync("bash", args, scriptDir, ct);
        }

        // 定位 usbroot 目录（脚本在工作目录生成）
        var usbRoot = Directory.GetDirectories(scriptDir, "usbroot", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (usbRoot == null)
            usbRoot = Directory.GetDirectories(release.ExtractDir, "usbroot", SearchOption.AllDirectories).FirstOrDefault();

        if (usbRoot == null)
            throw new Exception("制盘脚本执行结束，但未找到 usbroot 目录。请检查上面的日志。");

        // 在复制到 U 盘之前自动补好 tx.ini，用户不需要手动编辑
        ApplyTxIniConfig(usbRoot, family);

        _log($"制盘完成：{usbRoot}");
        return usbRoot;
    }

    /// <summary>
    /// 为 16/20 系自动生成或更新 usbroot 根目录的 tx.ini，写入 tpc_unlock = all-off。
    /// 保留已有的其它配置和注释；若已存在 tpc_unlock，则统一改成 all-off 并去掉重复键
    /// （官方解析器遇到重复键会拒绝引导）。
    /// </summary>
    public void ApplyTxIniConfig(string usbRootDir, GpuFamily family)
    {
        if (string.IsNullOrWhiteSpace(usbRootDir) || !Directory.Exists(usbRootDir))
            throw new Exception("未找到 usbroot 目录，无法写入 tx.ini。");

        if (!UsesTpcUnlock(family))
        {
            _log($"{family.DisplayName()} 不需要 tpc_unlock，tx.ini 保持官方默认（未修改）。");
            return;
        }

        var iniPath = Path.Combine(usbRootDir, "tx.ini");
        var existed = File.Exists(iniPath);
        var original = new List<string>();
        if (existed)
        {
            try
            {
                original.AddRange(File.ReadAllLines(iniPath));
            }
            catch (Exception ex)
            {
                throw new Exception($"读取 tx.ini 失败：{ex.Message}", ex);
            }
        }

        const string key = "tpc_unlock";
        const string wanted = "tpc_unlock = all-off";
        bool alreadySet = false;
        bool replaced = false;
        var result = new List<string>();

        foreach (var line in original)
        {
            var trimmed = line.Trim();
            // 整行注释或空行原样保留
            if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith(";"))
            {
                result.Add(line);
                continue;
            }

            var keyPart = trimmed;
            var eq = trimmed.IndexOf('=');
            if (eq >= 0) keyPart = trimmed.Substring(0, eq).Trim();

            if (string.Equals(keyPart, key, StringComparison.OrdinalIgnoreCase))
            {
                // 只保留一行，统一规范成 all-off；多出来的同名键直接删掉，避免 INI-REFUSED
                if (!alreadySet)
                {
                    result.Add(wanted);
                    alreadySet = true;
                    replaced = true;
                }
                continue;
            }

            result.Add(line);
        }

        if (!alreadySet)
        {
            // 新建文件时写一个注释头，方便用户在 U 盘里认出这是本软件生成的配置
            if (!existed || result.All(string.IsNullOrWhiteSpace))
            {
                result.Clear();
                result.Add("# tx.ini - 由 NVIDIA 一键开核工具自动生成（官方 tx.ini 格式）");
            }
            result.Add(wanted);
        }

        var text = string.Join("\r\n", result) + "\r\n";
        try
        {
            // 官方只接受 UTF-8（带不带 BOM 均可）或 ANSI，UTF-16 会被拒绝；这里统一写 UTF-8 无 BOM
            File.WriteAllText(iniPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            throw new Exception($"写入 tx.ini 失败：{ex.Message}", ex);
        }

        if (replaced)
            _log("已自动更新 tx.ini：tpc_unlock = all-off（开核用，无需手动修改）。");
        else
            _log("已自动生成 tx.ini：tpc_unlock = all-off（开核用，无需手动修改）。");
    }

    private static string BuildPowerShellArgs(string scriptPath, string family,
        string assets, string bootEfi)
    {
        // -ExecutionPolicy Bypass 保证脚本能运行；-NoProfile 避免用户配置干扰
        // -NoInstallPrompt / -NoMarkerPrompt / -AutoRun off：跳过脚本里的所有交互式提问，
        // 否则隐藏进程会卡在提问上（默认保留 loader 的 30 秒按键确认行为）。
        return $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" " +
               $"-Family {family} -AssetsExe \"{assets}\" -BootEfi \"{bootEfi}\" " +
               "-NoInstallPrompt -NoMarkerPrompt -AutoRun off";
    }

    private async Task RunProcessAsync(
        string fileName, string args, string workDir, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            WorkingDirectory = workDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };

        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) _log(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) _log("[stderr] " + e.Data); };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        // 等待，支持取消
        using var reg = ct.Register(() => { try { proc.Kill(entireProcessTree: true); } catch { } });
        try
        {
            await Task.Run(() => proc.WaitForExit(), ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        // 取消时进程是被强制结束的（WaitForExit 正常返回），必须在这里确认取消并抛出，
        // 否则会拿半成品 usbroot 继续往下复制到 U 盘
        ct.ThrowIfCancellationRequested();
        if (proc.ExitCode != 0)
            _log($"[制盘脚本] 退出码：{proc.ExitCode}");
    }

    /// <summary>
    /// 把 usbroot 目录的内容复制到 U 盘根目录（只拷内容，不拷目录本身）。
    /// </summary>
    public void CopyToUsb(string usbRootDir, char driveLetter, IProgress<string> progress, CancellationToken ct)
    {
        var targetRoot = $"{driveLetter}:\\";
        if (!Directory.Exists(targetRoot))
            throw new Exception($"U 盘 {targetRoot} 不存在或未就绪。");

        var files = Directory.GetFiles(usbRootDir, "*", SearchOption.AllDirectories);
        var dirs = Directory.GetDirectories(usbRootDir, "*", SearchOption.AllDirectories);

        _log($"准备复制到 {targetRoot}（{files.Length} 个文件）");

        // 先建目录
        foreach (var dir in dirs)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(usbRootDir, dir);
            var target = Path.Combine(targetRoot, rel);
            Directory.CreateDirectory(target);
        }

        // 再拷文件
        int done = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(usbRootDir, file);
            var target = Path.Combine(targetRoot, rel);
            File.Copy(file, target, overwrite: true);
            done++;
            progress?.Report($"正在复制 {done}/{files.Length}：{rel}");
        }

        _log($"复制完成，共 {done} 个文件。");
    }
}
