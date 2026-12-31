using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace NvUnlocker.Core;

/// <summary>测试失败的原因分类（用于给出针对性的中文提示）。</summary>
public enum SsdiagFailureKind
{
    None,
    UserCancelledUac,
    BlockedBySecuritySoftware,
    SecureBootBlocked,
    NotElevated,
    NoGpu,
    Other,
}

/// <summary>ssdiag 一次运行的结果（原始输出与进程信息）。</summary>
public class SsdiagRun
{
    public string ExePath { get; set; } = "";
    public bool Launched { get; set; }
    public bool Elevated { get; set; }
    public int ExitCode { get; set; }
    public string Output { get; set; } = "";
    public int LaunchErrorCode { get; set; }
    public string LaunchError { get; set; }
}

/// <summary>脚本运行结果（enable-turing-unlock.ps1 / disable-rtd3.ps1 等）。</summary>
public class ScriptRunResult
{
    public string ScriptPath { get; set; } = "";
    public bool Launched { get; set; }
    public bool Success { get; set; }
    public int ExitCode { get; set; }
    public string Output { get; set; } = "";
    public int LaunchErrorCode { get; set; }
    public string LaunchError { get; set; }
}

/// <summary>单张显卡的测试判定。</summary>
public class GpuTestResult
{
    public string Name { get; set; } = "";
    public string FamilyText { get; set; } = "";
    public GpuFamily Family { get; set; }
    public bool InScope { get; set; }
    public UnlockVerdict Verdict { get; set; } = UnlockVerdict.Unknown;
    public string Summary { get; set; } = "";
}

/// <summary>能否开核的总体判定。</summary>
public enum UnlockVerdict
{
    Unknown,
    CanUnlockCores,
    AdaOvr,
    ComputeOnly,
    CannotUnlock,
}

/// <summary>测试总结果，供界面展示与流程门控使用。</summary>
public class SsdiagTestOutcome
{
    public SsdiagFailureKind Failure { get; set; } = SsdiagFailureKind.None;
    public UnlockVerdict Verdict { get; set; } = UnlockVerdict.Unknown;
    public string Headline { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Output { get; set; } = "";
    public List<GpuTestResult> Gpus { get; set; } = new();
    public bool? IsUnlocked { get; set; }

    /// <summary>测试通过且显卡可解锁（含仅算力解锁 / 有条件开核）时，才允许进行后续制盘步骤。</summary>
    public bool CanContinue =>
        Failure == SsdiagFailureKind.None &&
        (Verdict == UnlockVerdict.CanUnlockCores ||
         Verdict == UnlockVerdict.AdaOvr ||
         Verdict == UnlockVerdict.ComputeOnly);
}

/// <summary>ssdiag 更新检查结果。</summary>
public class SsdiagUpdateInfo
{
    public string CurrentVersion { get; set; } = "";
    public string LatestVersion { get; set; } = "";
    public string ReleaseTag { get; set; } = "";
    public string AssetName { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    /// <summary>GitHub API 返回的资产摘要（形如 sha256:...），可能为空。</summary>
    public string Sha256Digest { get; set; } = "";
    public bool HasUpdate { get; set; }
}

/// <summary>
/// ssdiag 测试工具（ssdiag-x86_64-windows-0.9.12.exe）的集成：
/// 定位/下载工具、以管理员身份运行、捕获输出、判定能否开核。
/// </summary>
public class SsdiagRunner
{
    public const string SsdiagVersion = "0.9.12";
    public const string SsdiagFileName = "ssdiag-x86_64-windows-0.9.12.exe";
    public const string SsdiagSha256 = "2de4295620d1a6f2280f6566b07f9bc256f888e2a81d45ee239effecea57be1f";
    private const string EmbeddedResourceName = "NvUnlocker.ssdiag.exe";

    // 0.9.12 位于上游预发布 tag v2.3.0-rc-ampere-diag 的 assets 中
    private const string DownloadUrl =
        "https://github.com/physicsdolphin/nv-uefi-unlocker/releases/download/v2.3.0-rc-ampere-diag/ssdiag-x86_64-windows-0.9.12.exe";

    private static readonly string[] MirrorPrefixes =
    {
        "https://mirror.ghproxy.com/",
        "https://ghproxy.net/",
        "https://gh-proxy.com/",
    };

    // 官方文档披露的 pmxdrv.sys 指纹：火绒「漏洞驱动拦截」需以此放行
    public const string PmxdrvSha1 = "9E5FCAEA33C9A181C56F7D0E4D9C42F8EDEAD252";
    public const string PmxdrvSha256 = "B1A8EE1222EEA5F199028D90B9B77C2ACF46D6D84A9E125403B2888C6F681C72";

    private readonly string _workDir;
    private static readonly HttpClient Http = CreateHttp();

    public SsdiagRunner(string workDir)
    {
        _workDir = workDir;
    }

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NvUnlocker/1.0");
        return http;
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 获取可运行的 ssdiag 0.9.12 路径：优先把内嵌在程序里的官方副本释放到工作目录，
    /// 其次使用外置副本（Assets/tools），都缺失时从 GitHub（含镜像）下载兜底。
    /// </summary>
    public async Task<string> EnsureToolAsync(Action<string> log, CancellationToken ct)
    {
        var toolsDir = Path.Combine(_workDir, "tools");
        Directory.CreateDirectory(toolsDir);
        var target = Path.Combine(toolsDir, SsdiagFileName);

        // 0) 工作目录中已有可用副本（内置释放的 0.9.12，或用户点「检测更新」下载的新版本），
        //    取版本号最高的那一份直接使用
        var newest = GetInstalledToolPath();
        if (newest != null)
        {
            var v = ParseVersionFromAssetName(Path.GetFileName(newest));
            log($"使用测试工具 ssdiag {(v != null ? v.ToString() : SsdiagVersion)}：{newest}");
            return newest;
        }

        // 1) 内嵌在程序内的官方副本（单文件发布时也随 exe 一起走，离线可用）
        try
        {
            using var res = typeof(SsdiagRunner).Assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (res != null)
            {
                var tmp = target + ".tmp";
                await using (var fs = File.Create(tmp))
                {
                    await res.CopyToAsync(fs, ct);
                }
                if (ct.IsCancellationRequested)
                {
                    try { File.Delete(tmp); } catch { }
                    ct.ThrowIfCancellationRequested();
                }
                File.Move(tmp, target, overwrite: true);
                if (IsOfficialCopy(target))
                {
                    log($"已释放内置测试工具：{target}");
                    return target;
                }
                log("内置测试工具校验失败，尝试其他来源。");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            log($"释放内置测试工具失败（{ex.Message}），尝试其他来源。");
        }

        // 2) 外置副本（Assets/tools 或程序目录）
        var bundled = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "tools", SsdiagFileName),
            Path.Combine(AppContext.BaseDirectory, SsdiagFileName),
        }.FirstOrDefault(File.Exists);

        if (bundled != null)
        {
            if (IsOfficialCopy(bundled))
            {
                try
                {
                    File.Copy(bundled, target, overwrite: true);
                    log($"已准备测试工具：{target}");
                    return target;
                }
                catch (Exception ex)
                {
                    log($"复制内置测试工具失败（{ex.Message}），将直接使用内置路径运行。");
                    return bundled;
                }
            }
            log("外置测试工具副本校验失败（可能被篡改），将重新下载官方版本。");
        }

        // 3) 联网下载（直连 → 镜像兜底）
        log($"未找到内置测试工具，正在从 GitHub 下载 ssdiag {SsdiagVersion} …");
        var candidates = new List<string> { DownloadUrl };
        foreach (var prefix in MirrorPrefixes) candidates.Add(prefix + DownloadUrl);

        string lastError = null;
        foreach (var url in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                log($"下载：{url}");
                await DownloadFileAsync(url, target, ct);
                if (IsOfficialCopy(target))
                {
                    log("测试工具下载完成（SHA-256 校验通过）。");
                    return target;
                }
                log("下载的文件未通过官方 SHA-256 校验，已丢弃。");
                try { File.Delete(target); } catch { }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                log($"该来源失败：{ex.Message}");
            }
        }

        throw new Exception(
            $"下载测试工具 ssdiag {SsdiagVersion} 失败：{lastError}\n" +
            $"请检查网络连接，或手动下载 {SsdiagFileName} 放到：\n{target}");
    }

    /// <summary>
    /// 工作目录 tools 中版本号最高且通过校验的 ssdiag（没有则返回 null，表示只有内置版本可用）。
    /// </summary>
    public string GetInstalledToolPath()
    {
        var toolsDir = Path.Combine(_workDir, "tools");
        if (!Directory.Exists(toolsDir)) return null;

        string bestPath = null;
        Version bestVer = null;
        foreach (var f in Directory.GetFiles(toolsDir, "ssdiag-x86_64-windows-*.exe"))
        {
            var v = ParseVersionFromAssetName(Path.GetFileName(f));
            if (v == null) continue;
            if (!IsUsableSsdiagFile(f, null)) continue;
            if (bestVer == null || v > bestVer)
            {
                bestVer = v;
                bestPath = f;
            }
        }
        return bestPath;
    }

    /// <summary>当前实际会使用的 ssdiag 版本号：优先已下载的新版，否则为内置 0.9.12。</summary>
    public string GetInstalledVersion()
    {
        var path = GetInstalledToolPath();
        if (path != null)
        {
            var v = ParseVersionFromAssetName(Path.GetFileName(path));
            if (v != null) return v.ToString();
        }
        return SsdiagVersion;
    }

    private static Version ParseVersionFromAssetName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        var m = Regex.Match(fileName, @"^ssdiag-x86_64-windows-(\d+(?:\.\d+){1,3})\.exe$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return Version.TryParse(m.Groups[1].Value, out var v) ? v : null;
    }

    /// <summary>
    /// 校验 ssdiag 可执行文件：内置 0.9.12 必须与官方 SHA-256 一致；更新下载的文件
    /// 优先用 GitHub API 给出的 sha256 摘要校验，没有摘要时至少检查是合法 PE 文件。
    /// </summary>
    private static bool IsUsableSsdiagFile(string path, string sha256Digest)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            var fi = new FileInfo(path);
            if (fi.Length < 100_000) return false;

            if (string.Equals(fi.Name, SsdiagFileName, StringComparison.OrdinalIgnoreCase))
                return IsOfficialCopy(path);

            if (!string.IsNullOrEmpty(sha256Digest))
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                using var fs = File.OpenRead(path);
                var hash = Convert.ToHexString(sha.ComputeHash(fs));
                if (sha256Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    sha256Digest = sha256Digest.Substring("sha256:".Length);
                return hash.Equals(sha256Digest, StringComparison.OrdinalIgnoreCase);
            }

            // 没有摘要：检查 MZ 头和 PE 签名，避免把错误页面/损坏文件当工具用
            using var s = File.OpenRead(path);
            var head = new byte[0x40];
            if (s.Read(head, 0, head.Length) < head.Length) return false;
            if (head[0] != (byte)'M' || head[1] != (byte)'Z') return false;
            int peOffset = BitConverter.ToInt32(head, 0x3C);
            if (peOffset <= 0 || peOffset > fi.Length - 4) return false;
            s.Seek(peOffset, SeekOrigin.Begin);
            var sig = new byte[4];
            if (s.Read(sig, 0, 4) < 4) return false;
            return sig[0] == (byte)'P' && sig[1] == (byte)'E' && sig[2] == 0 && sig[3] == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 查询原作者仓库（含预发布 release）里最新的 ssdiag Windows 版本，与当前版本比较。
    /// </summary>
    public async Task<SsdiagUpdateInfo> CheckForUpdateAsync(string currentVersion, CancellationToken ct)
    {
        var info = new SsdiagUpdateInfo { CurrentVersion = currentVersion };
        var api = "https://api.github.com/repos/physicsdolphin/nv-uefi-unlocker/releases?per_page=100";
        using var req = new HttpRequestMessage(HttpMethod.Get, api);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resp = await Http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"查询 GitHub 失败：HTTP {(int)resp.StatusCode}（匿名接口每小时限 60 次，可稍后再试）。");
        var json = await resp.Content.ReadAsStringAsync(ct);

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            throw new Exception("GitHub 返回数据格式异常。");

        Version best = null;
        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            var tag = rel.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            if (!rel.TryGetProperty("assets", out var assets)) continue;
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var v = ParseVersionFromAssetName(name);
                if (v == null) continue;
                if (best != null && v <= best) continue;

                best = v;
                info.LatestVersion = v.ToString();
                info.AssetName = name;
                info.ReleaseTag = tag;
                info.DownloadUrl = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                info.Sha256Digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            }
        }

        if (best == null || string.IsNullOrEmpty(info.DownloadUrl))
            throw new Exception("原作者仓库的 release 中没有找到 ssdiag 的 Windows 版本。");

        Version cur = null;
        Version.TryParse(currentVersion, out cur);
        info.HasUpdate = cur == null || best > cur;
        return info;
    }

    /// <summary>
    /// 下载最新版 ssdiag 到工作目录 tools，校验通过后返回文件路径。
    /// </summary>
    public async Task<string> DownloadUpdateAsync(SsdiagUpdateInfo info, Action<string> log, CancellationToken ct)
    {
        if (info == null || string.IsNullOrEmpty(info.DownloadUrl) || string.IsNullOrEmpty(info.AssetName))
            throw new Exception("更新信息不完整，无法下载。");

        var toolsDir = Path.Combine(_workDir, "tools");
        Directory.CreateDirectory(toolsDir);
        var target = Path.Combine(toolsDir, info.AssetName);
        var tmp = target + ".part";

        var candidates = new List<string> { info.DownloadUrl };
        foreach (var prefix in MirrorPrefixes) candidates.Add(prefix + info.DownloadUrl);

        string lastError = null;
        foreach (var url in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                log($"下载：{url}");
                await DownloadFileAsync(url, tmp, ct);
                if (!IsUsableSsdiagFile(tmp, info.Sha256Digest))
                {
                    lastError = "下载的文件未通过校验";
                    log("下载的文件未通过校验，已丢弃，尝试下一个来源。");
                    try { File.Delete(tmp); } catch { }
                    continue;
                }
                File.Move(tmp, target, overwrite: true);
                log($"ssdiag {info.LatestVersion} 下载完成并校验通过：{target}");
                return target;
            }
            catch (OperationCanceledException)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                log($"该来源失败：{ex.Message}");
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        throw new Exception(
            $"下载 ssdiag {info.LatestVersion} 失败：{lastError}\n" +
            $"可稍后重试，或手动下载 {info.AssetName} 放到：\n{toolsDir}");
    }

    /// <summary>诊断入口：把内置 ssdiag 释放到默认工作目录并写结果到 outFile。</summary>
    public static int ExtractToolForDiagnostics(string outFile)
    {
        try
        {
            var work = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NvUnlocker", "work");
            Directory.CreateDirectory(work);
            var runner = new SsdiagRunner(work);
            var path = runner.EnsureToolAsync(_ => { }, CancellationToken.None).GetAwaiter().GetResult();
            var ok = IsOfficialCopy(path);
            File.WriteAllText(outFile, $"{path}\nSHA256_OK={ok}\n", new UTF8Encoding(false));
            return ok ? 0 : 2;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(outFile, "ERROR: " + ex + "\n", new UTF8Encoding(false)); } catch { }
            return 1;
        }
    }

    private static bool IsOfficialCopy(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || new FileInfo(path).Length < 100_000) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var fs = File.OpenRead(path);
            var hash = Convert.ToHexString(sha.ComputeHash(fs));
            return hash.Equals(SsdiagSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static async Task DownloadFileAsync(string url, string dest, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        await using var file = File.Create(dest);
        await stream.CopyToAsync(file, ct);
    }

    /// <summary>
    /// 以管理员权限运行 ssdiag（无参数 = 完整只读诊断，输出包含家族判定与 TPC 拓扑）。
    /// 当前进程已是管理员则直接运行；否则通过提权启动本程序的 worker 模式来运行并落盘输出。
    /// </summary>
    public async Task<SsdiagRun> RunAsync(string exePath, Action<string> log, CancellationToken ct)
    {
        if (!File.Exists(exePath))
            throw new FileNotFoundException("找不到测试工具 ssdiag。", exePath);

        var result = new SsdiagRun { ExePath = exePath };

        if (IsAdministrator())
        {
            // 已是管理员：直接运行（输出先收集，由主界面按 ANSI 颜色回显）
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
            };
            ApplyColorEnv(psi);

            var sb = new StringBuilder();
            using var directProc = new Process { StartInfo = psi };
            directProc.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (sb) sb.AppendLine(e.Data);
            };
            directProc.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (sb) sb.AppendLine(e.Data);
            };

            try
            {
                directProc.Start();
            }
            catch (Win32Exception ex)
            {
                result.LaunchErrorCode = ex.NativeErrorCode;
                result.LaunchError = ex.Message;
                return result;
            }

            result.Launched = true;
            result.Elevated = true;
            directProc.BeginOutputReadLine();
            directProc.BeginErrorReadLine();

            using var reg = ct.Register(() => { try { if (!directProc.HasExited) directProc.Kill(true); } catch { } });
            try
            {
                await Task.Run(() => directProc.WaitForExit(), ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }

            result.ExitCode = directProc.ExitCode;
            result.Output = sb.ToString();
            return result;
        }

        // 非管理员：runas 提权启动自身 worker，由 worker 运行 ssdiag 并把输出写入临时文件
        var outFile = Path.Combine(_workDir, $"ssdiag-output-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.txt");
        try { if (File.Exists(outFile)) File.Delete(outFile); } catch { }

        var self = Environment.ProcessPath;
        if (string.IsNullOrEmpty(self))
            throw new Exception("无法定位本程序路径，无法以管理员身份启动测试工具。");

        var workerPsi = new ProcessStartInfo
        {
            FileName = self,
            Arguments = $"--ssdiag-worker \"{exePath}\" \"{outFile}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        Process proc;
        try
        {
            proc = Process.Start(workerPsi);
        }
        catch (Win32Exception ex)
        {
            result.LaunchErrorCode = ex.NativeErrorCode;
            result.LaunchError = ex.Message;
            return result;
        }

        if (proc == null)
        {
            result.LaunchError = "无法启动管理员进程。";
            return result;
        }

        using (proc)
        {
            result.Launched = true;
            result.Elevated = true;
            using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
            try
            {
                await Task.Run(() => proc.WaitForExit(), ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            result.ExitCode = proc.ExitCode;
        }

        if (File.Exists(outFile))
        {
            // 保留原始 ANSI 颜色序列，由主界面日志框按 cmd 配色渲染；解析器内部自行剥离
            result.Output = File.ReadAllText(outFile, Encoding.UTF8);
        }

        return result;
    }

    /// <summary>以管理员权限运行官方 PowerShell 辅助脚本（如 enable-turing-unlock.ps1 / disable-rtd3.ps1）。</summary>
    public async Task<ScriptRunResult> RunPowerShellScriptElevatedAsync(string scriptPath, Action<string> log, CancellationToken ct)
    {
        if (!File.Exists(scriptPath))
            throw new FileNotFoundException("找不到脚本。", scriptPath);

        var result = new ScriptRunResult { ScriptPath = scriptPath };

        if (IsAdministrator())
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                WorkingDirectory = Path.GetDirectoryName(scriptPath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            var sb = new StringBuilder();
            using var directProc = new Process { StartInfo = psi };
            directProc.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (sb) sb.AppendLine(e.Data);
                log(SsdiagVerdictParser.StripAnsi(e.Data));
            };
            directProc.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (sb) sb.AppendLine(e.Data);
                log("[stderr] " + SsdiagVerdictParser.StripAnsi(e.Data));
            };

            try { directProc.Start(); }
            catch (Win32Exception ex)
            {
                result.LaunchErrorCode = ex.NativeErrorCode;
                result.LaunchError = ex.Message;
                return result;
            }

            result.Launched = true;
            directProc.BeginOutputReadLine();
            directProc.BeginErrorReadLine();

            using var reg = ct.Register(() => { try { if (!directProc.HasExited) directProc.Kill(true); } catch { } });
            try { await Task.Run(() => directProc.WaitForExit(), ct); }
            catch (OperationCanceledException) { throw; }

            result.ExitCode = directProc.ExitCode;
            result.Output = sb.ToString();
            result.Success = directProc.ExitCode == 0;
            return result;
        }

        var outFile = Path.Combine(_workDir, $"script-output-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.txt");
        try { if (File.Exists(outFile)) File.Delete(outFile); } catch { }

        var self = Environment.ProcessPath;
        if (string.IsNullOrEmpty(self))
            throw new Exception("无法定位本程序路径，无法以管理员身份运行脚本。");

        var workerPsi = new ProcessStartInfo
        {
            FileName = self,
            Arguments = $"--ps-worker \"{scriptPath}\" \"{outFile}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        Process proc;
        try { proc = Process.Start(workerPsi); }
        catch (Win32Exception ex)
        {
            result.LaunchErrorCode = ex.NativeErrorCode;
            result.LaunchError = ex.Message;
            return result;
        }
        if (proc == null)
        {
            result.LaunchError = "无法启动管理员进程。";
            return result;
        }

        using (proc)
        {
            result.Launched = true;
            using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
            try { await Task.Run(() => proc.WaitForExit(), ct); }
            catch (OperationCanceledException) { throw; }
            result.ExitCode = proc.ExitCode;
        }

        if (File.Exists(outFile))
        {
            result.Output = File.ReadAllText(outFile, Encoding.UTF8);
            foreach (var line in result.Output.Split('\n'))
            {
                var t = SsdiagVerdictParser.StripAnsi(line.TrimEnd('\r'));
                if (t.Length > 0) log(t);
            }
        }
        result.Success = result.ExitCode == 0 && !string.IsNullOrWhiteSpace(result.Output);
        return result;
    }

    /// <summary>提权 worker：运行 PowerShell 脚本并把输出落盘。</summary>
    public static int RunPowerShellWorker(string scriptPath, string outFile)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                WorkingDirectory = Path.GetDirectoryName(scriptPath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            using var proc = new Process { StartInfo = psi };
            proc.Start();
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            var text = outTask.GetAwaiter().GetResult() + errTask.GetAwaiter().GetResult();
            File.WriteAllText(outFile, text, new UTF8Encoding(false));
            return proc.ExitCode;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(outFile, $"__WORKER_ERROR__:0:{ex.Message}\n", new UTF8Encoding(false)); } catch { }
            return 1;
        }
    }

    /// <summary>
    /// 提权 worker 入口（由 Program.Main 在 --ssdiag-worker 参数下调用）。
    /// 运行 ssdiag，把标准输出/错误写入 outFile，返回值作为退出码。
    /// </summary>
    /// <summary>
    /// ssdiag 只在真实控制台才输出 ANSI 颜色；输出被重定向（worker 写文件 / 管道）时
    /// 用官方开关 SSDIAG_COLOR=force 强制上色，并清掉可能存在的 NO_COLOR。
    /// </summary>
    private static void ApplyColorEnv(ProcessStartInfo psi)
    {
        try
        {
            psi.Environment.Remove("NO_COLOR");
            psi.Environment["SSDIAG_COLOR"] = "force";
        }
        catch { }
    }

    public static int RunWorker(string exePath, string outFile)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
            };
            // 输出被重定向时 ssdiag 默认不上色，用官方开关强制输出 ANSI 颜色，
            // 这样日志框才能像 cmd 窗口一样显示多种颜色。
            ApplyColorEnv(psi);

            using var proc = new Process { StartInfo = psi };
            proc.Start();
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            var text = outTask.GetAwaiter().GetResult() + errTask.GetAwaiter().GetResult();
            File.WriteAllText(outFile, text, new UTF8Encoding(false));
            return proc.ExitCode;
        }
        catch (Win32Exception ex)
        {
            try
            {
                File.WriteAllText(outFile,
                    $"__WORKER_ERROR__:{ex.NativeErrorCode}:{ex.Message}\n", new UTF8Encoding(false));
            }
            catch { }
            return ex.NativeErrorCode;
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(outFile, $"__WORKER_ERROR__:0:{ex.Message}\n", new UTF8Encoding(false));
            }
            catch { }
            return 1;
        }
    }
}

/// <summary>
/// 解析 ssdiag 输出并给出「能否开核」的结论。
/// 判定依据（全部来自 ssdiag 0.9.12 实际输出格式）：
///   - GPU n family: ... - IN-SCOPE (unlock transaction family) / OUT-OF-SCOPE
///   - verdict: full die active - N/N TPC = M/M SM; no TPC cut
///   - verdict: A/F TPC active = X/Y SM; P fuse/OFF, Q RECONF, R DEF (protected)
///   - candidate note / experimentability: 可回收候选数量
/// 结合官方兼容性矩阵给出每一代的真实能力：
///   16/20 系可 tpc_unlock 开核；30 系无法回收核心（仅算力解锁）；40 系仅 plain RECONF 可经 OVR 开核。
/// </summary>
public static class SsdiagVerdictParser
{
    private static readonly Regex AnsiRx = new(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

    public static string StripAnsi(string s)
        => string.IsNullOrEmpty(s) ? s : AnsiRx.Replace(s, "");

    private sealed class Topology
    {
        public bool Known;
        public bool TpcsKnown;
        public bool FullDieActive;
        public int ActiveTpcs, FullTpcs, ActiveSms, FullSms;
        public int FuseOff, ReconfOff, Defect, Candidates;
    }

    public static SsdiagTestOutcome Evaluate(SsdiagRun run)
    {
        var outcome = new SsdiagTestOutcome();
        var output = StripAnsi(run?.Output ?? "");
        outcome.Output = output;

        outcome.Failure = DetectFailure(run, output);

        if (outcome.Failure != SsdiagFailureKind.None)
        {
            outcome.Verdict = UnlockVerdict.Unknown;
            outcome.Headline = "⚠ 测试未完成";
            outcome.Detail = FailureText(outcome.Failure, run);
            return outcome;
        }

        var lines = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var gpus = new List<GpuTestResult>();
        var byIndex = new Dictionary<int, GpuTestResult>();
        var topologies = new List<Topology>();
        var globalNoOvr = false;

        GpuTestResult GetGpu(int idx, string name = null)
        {
            if (!byIndex.TryGetValue(idx, out var g))
            {
                g = new GpuTestResult { Name = name ?? $"GPU {idx}" };
                byIndex[idx] = g;
                gpus.Add(g);
            }
            if (!string.IsNullOrWhiteSpace(name)) g.Name = name;
            return g;
        }

        Topology CurrentTopo()
        {
            if (topologies.Count == 0) topologies.Add(new Topology());
            return topologies[^1];
        }

        // 先把 verdict 行与 experimentability 关联：experimentability 紧跟 verdict 时复用同一个快照
        Topology _pendingTopo = null;
        // 注意：拓扑快照以每张卡的 “--- ... one-shot ...” 段落标题为边界，
        // 后续同一段内的 verdict / total / cuts / experimentability 等行都写入 CurrentTopo()。

        foreach (var raw in lines)
        {
            var line = raw.Trim();

            var m = Regex.Match(line, @"^GPU\s+(\d+):\s+(.+?)\s*$");
            if (m.Success)
            {
                GetGpu(int.Parse(m.Groups[1].Value), m.Groups[2].Value.Trim());
                continue;
            }

            m = Regex.Match(line, @"^GPU\s+(\d+)\s+family:\s+(.+?)\s+-\s+(IN-SCOPE.*|OUT-OF-SCOPE)\s*$");
            if (m.Success)
            {
                var g = GetGpu(int.Parse(m.Groups[1].Value));
                g.FamilyText = m.Groups[2].Value.Trim();
                g.InScope = m.Groups[3].Value.StartsWith("IN-SCOPE", StringComparison.OrdinalIgnoreCase);
                g.Family = MapFamily(g.FamilyText);
                continue;
            }

            // 每张显卡开始扫描时 ssdiag 都会打印一个段落标题（Turing 与 Ampere/Ada 文案不同），
            // 以它作为“一张卡一个拓扑快照”的边界。
            if (line.StartsWith("--- turing one-shot pipeline check", StringComparison.Ordinal) ||
                line.StartsWith("--- ampere/ada/hopper one-shot GPC/TPC check", StringComparison.Ordinal))
            {
                topologies.Add(new Topology());
                _pendingTopo = null;
                continue;
            }

            m = Regex.Match(line,
                @"^verdict:\s*full die active\s*-\s*(\d+)/(\d+)\s*TPC\s*=\s*(\d+)/(\d+)\s*SM;\s*no TPC cut");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.FullDieActive = true;
                t.Candidates = 0;
                t.ActiveTpcs = int.Parse(m.Groups[1].Value);
                t.FullTpcs = int.Parse(m.Groups[2].Value);
                t.ActiveSms = int.Parse(m.Groups[3].Value);
                t.FullSms = int.Parse(m.Groups[4].Value);
                _pendingTopo = t;
                continue;
            }

            m = Regex.Match(line,
                @"^verdict:\s*(\d+)/(\d+)\s*TPC active\s*=\s*(\d+)/(\d+)\s*SM;\s*(\d+)\s*fuse/OFF,\s*(\d+)\s*RECONF,\s*(\d+)\s*DEF");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.ActiveTpcs = int.Parse(m.Groups[1].Value);
                t.FullTpcs = int.Parse(m.Groups[2].Value);
                t.ActiveSms = int.Parse(m.Groups[3].Value);
                t.FullSms = int.Parse(m.Groups[4].Value);
                t.FuseOff = int.Parse(m.Groups[5].Value);
                t.ReconfOff = int.Parse(m.Groups[6].Value);
                t.Defect = int.Parse(m.Groups[7].Value);
                t.Candidates = t.FuseOff + t.ReconfOff;
                _pendingTopo = t;
                continue;
            }

            // Turing 诊断走 print_turing_pipeline_check：没有上面的 verdict 行，改为
            //   [PASS] TPC reverse shadow: active_tpcs=7 active_sms=14 (...; TU116 full-die baseline 36 SM)
            //   total: 7/18 TPC active = 14/36 SM (...)
            //   cuts: 1 fuse/OFF (yellow), 0 RECONF (orange), 0 protected defect DEF
            m = Regex.Match(line, @"TPC reverse shadow:\s*active_tpcs=(\d+)\s+active_sms=(\d+)");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.ActiveTpcs = int.Parse(m.Groups[1].Value);
                t.ActiveSms = int.Parse(m.Groups[2].Value);
                var fb = Regex.Match(line, @"full-die baseline\s+(\d+)\s+SM");
                if (fb.Success)
                {
                    t.FullSms = int.Parse(fb.Groups[1].Value);
                    t.FullTpcs = t.FullSms / 2;
                }
                _pendingTopo = t;
                continue;
            }

            m = Regex.Match(line,
                @"^total:\s*(\d+)/(\d+)\s*TPC active\s*=\s*(\d+)/(\d+)\s*SM");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.ActiveTpcs = int.Parse(m.Groups[1].Value);
                t.FullTpcs = int.Parse(m.Groups[2].Value);
                t.ActiveSms = int.Parse(m.Groups[3].Value);
                t.FullSms = int.Parse(m.Groups[4].Value);
                if (t.FullTpcs > 0 && t.ActiveTpcs >= t.FullTpcs) t.FullDieActive = true;
                _pendingTopo = t;
                continue;
            }

            m = Regex.Match(line,
                @"^cuts:\s*(\d+)\s*fuse/OFF\s*\(yellow\),\s*(\d+)\s*RECONF\s*\(orange\),\s*(\d+)\s*protected defect DEF");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.FuseOff = int.Parse(m.Groups[1].Value);
                t.ReconfOff = int.Parse(m.Groups[2].Value);
                t.Defect = int.Parse(m.Groups[3].Value);
                t.Candidates = t.FuseOff + t.ReconfOff;
                if (t.FullTpcs > 0 && t.ActiveTpcs >= t.FullTpcs) t.FullDieActive = true;
                _pendingTopo = t;
                continue;
            }

            m = Regex.Match(line,
                @"^experimentability:\s*(\d+)\s*OFF candidate\(s\)\s*\[(\d+)\s*fuse/OFF yellow,\s*(\d+)\s*RECONF orange\],\s*(\d+)\s*DEF protected");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.Candidates = int.Parse(m.Groups[1].Value);
                t.FuseOff = int.Parse(m.Groups[2].Value);
                t.ReconfOff = int.Parse(m.Groups[3].Value);
                t.Defect = int.Parse(m.Groups[4].Value);
                _pendingTopo = t;
                continue;
            }

            m = Regex.Match(line,
                @"^candidate note:\s*(\d+)\s*TPC\(s\) are STATUS-off with no DEF/CP marker\s*\((\d+)\s*fuse/OFF yellow,\s*(\d+)\s*RECONF orange\)");
            if (m.Success)
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.Candidates = int.Parse(m.Groups[1].Value);
                t.FuseOff = int.Parse(m.Groups[2].Value);
                t.ReconfOff = int.Parse(m.Groups[3].Value);
                continue;
            }

            if (line.Contains("candidate note: every per-TPC cut carries a DEF/CP marker"))
            {
                var t = CurrentTopo();
                t.Known = true;
                t.TpcsKnown = true;
                t.Candidates = 0;
                continue;
            }

            if (line.Contains("no GPC with a plain stock RECONF cut found"))
            {
                globalNoOvr = true;
                continue;
            }

            if (line.StartsWith("--- ", StringComparison.Ordinal) ||
                line.StartsWith("TPC die:", StringComparison.Ordinal))
            {
            }
        }

        // 把拓扑快照关联到 in-scope 显卡
        var inScope = gpus.Where(g => g.InScope).ToList();
        if (inScope.Count > 0)
        {
            if (topologies.Count == 1)
            {
                foreach (var g in inScope) ApplyVerdict(g, topologies[0], globalNoOvr);
            }
            else if (topologies.Count == inScope.Count)
            {
                for (int i = 0; i < inScope.Count; i++) ApplyVerdict(inScope[i], topologies[i], globalNoOvr);
            }
            else
            {
                var best = topologies.OrderByDescending(t => t.Known).ThenByDescending(t => t.Candidates).FirstOrDefault();
                foreach (var g in inScope) ApplyVerdict(g, best, globalNoOvr);
            }
        }
        foreach (var g in gpus.Where(g => !g.InScope))
            g.Verdict = UnlockVerdict.CannotUnlock;

        outcome.Gpus = gpus;

        // 解析当前系统内解锁状态（如果 ssdiag 打印了 VERDICT 行）
        var vm = Regex.Match(output, @"VERDICT\s*\[[^\]]*\]:\s*(UNLOCKED|NOT_UNLOCKED)", RegexOptions.IgnoreCase);
        if (vm.Success)
            outcome.IsUnlocked = vm.Groups[1].Value.Equals("UNLOCKED", StringComparison.OrdinalIgnoreCase);

        // 没有任何 GPU 信息
        if (gpus.Count == 0)
        {
            if (output.Contains("GPU:     none") || output.Contains("no NVIDIA display adapter"))
            {
                outcome.Verdict = UnlockVerdict.CannotUnlock;
                outcome.Headline = "❌ 测试结果：不能开核，后面的步骤不用做了";
                outcome.Detail = "没有检测到 NVIDIA 显卡，无法开核。";
            }
            else
            {
                outcome.Verdict = UnlockVerdict.Unknown;
                outcome.Headline = "⚠ 测试未完成";
                outcome.Detail = "测试工具已运行，但没有读到显卡信息。请查看下方日志后重新测试。";
            }
            return outcome;
        }

        // 全部显卡都不在支持范围
        if (gpus.All(g => !g.InScope))
        {
            outcome.Verdict = UnlockVerdict.CannotUnlock;
            outcome.Headline = "❌ 测试结果：不能开核，后面的步骤不用做了";
            outcome.Detail = BuildDetail(gpus, topologies, outcome) +
                "\n\n你的显卡不在官方支持范围内（仅支持 GTX 16 / RTX 20 / RTX 30 / RTX 40 系），官方工具无法为它解锁，后面的步骤不用做了。";
            return outcome;
        }

        // 取最好的结论
        var bestGpu = gpus.OrderByDescending(g => Rank(g.Verdict)).First();
        outcome.Verdict = bestGpu.Verdict;
        outcome.Headline = bestGpu.Verdict switch
        {
            UnlockVerdict.CanUnlockCores => "✅ 测试结果：可以开核",
            UnlockVerdict.AdaOvr => "✅ 测试结果：有条件可以开核（需要系统内再做一步）",
            UnlockVerdict.ComputeOnly => "⚠ 测试结果：不能开核，但可以解锁算力",
            UnlockVerdict.CannotUnlock => "❌ 测试结果：不能开核，后面的步骤不用做了",
            _ => "⚠ 测试未完成",
        };

        var detail = BuildDetail(gpus, topologies, outcome);
        if (gpus.Any(g => g.InScope && (g.Family == GpuFamily.G16 || g.Family == GpuFamily.G20)) &&
            output.Contains("Turing adapter in LEGACY driver mode", StringComparison.OrdinalIgnoreCase))
        {
            detail += "\n\n提示：你的 Turing 显卡当前是 legacy 驱动模式。官方最充分验证的是 GSP 模式：可以点主界面上的「开启 Turing GSP 模式」运行官方脚本 enable-turing-unlock.ps1，然后完整重启电脑再继续（不强制，small-WPR 下 legacy 模式官方也已验证可用）。";
        }
        if (gpus.Any(g => g.InScope && g.Family == GpuFamily.G16) &&
            output.Contains("GTX 16 is the die-keyed experimental route", StringComparison.OrdinalIgnoreCase))
        {
            detail += "\n\n提示：官方把 GTX 16 系（tu11x）列为 die-keyed 实验性路线（issue #151），不同批次/型号的成功率不一样，请以实测结果为准。";
        }
        detail += bestGpu.Verdict switch
        {
            UnlockVerdict.CanUnlockCores => "\n\n结论：可以继续下面的步骤制作启动盘。",
            UnlockVerdict.AdaOvr => "\n\n结论：可以继续下面的步骤制作启动盘；做完后再按帮助里的说明运行系统内 OVR 步骤。",
            UnlockVerdict.ComputeOnly => "\n\n结论：不能增加核心，但仍可继续制作「算力解锁盘」。如果你只想开核（增加核心），后面的步骤可以不用做了。",
            UnlockVerdict.CannotUnlock => "\n\n结论：后面的步骤不用做了。",
            _ => "",
        };
        outcome.Detail = detail;
        return outcome;
    }

    private static string BuildDetail(List<GpuTestResult> gpus, List<Topology> topologies, SsdiagTestOutcome outcome)
    {
        var sb = new StringBuilder();
        foreach (var g in gpus)
        {
            if (!string.IsNullOrEmpty(g.Summary)) sb.AppendLine(g.Summary);
            else sb.AppendLine($"{g.Name}（{g.FamilyText}）");
        }

        // 扫描数据摘要（只列第一条已知拓扑，避免多卡重复）
        var t = topologies.FirstOrDefault(x => x.Known && x.TpcsKnown);
        if (t != null)
        {
            sb.Append("扫描数据：");
            sb.Append(t.FullTpcs > 0
                ? $"{t.ActiveTpcs}/{t.FullTpcs} TPC 活跃（{t.ActiveSms}/{t.FullSms} SM）"
                : "已读取核心拓扑");
            if (t.FullDieActive) sb.Append("，核心满血、没有被屏蔽的单元");
            else if (t.Candidates > 0) sb.Append($"，可回收候选 {t.Candidates} 个（fuse/OFF {t.FuseOff}，RECONF {t.ReconfOff}，保护性缺陷 {t.Defect}）");
            else if (t.Defect > 0) sb.Append($"（{t.Defect} 个被屏蔽单元带保护标记，不可回收）");
            sb.AppendLine();
        }

        if (outcome.IsUnlocked.HasValue)
        {
            sb.AppendLine(outcome.IsUnlocked.Value
                ? "当前解锁状态：已解锁（UNLOCKED）"
                : "当前解锁状态：未解锁（NOT_UNLOCKED，说明还没有执行过解锁，属正常）");
        }
        return sb.ToString().TrimEnd();
    }

    private static void ApplyVerdict(GpuTestResult g, Topology t, bool noOvrPlan)
    {
        if (!g.InScope)
        {
            g.Verdict = UnlockVerdict.CannotUnlock;
            g.Summary = $"{g.Name}（{g.FamilyText}）：不在官方支持范围内，不能开核。";
            return;
        }

        switch (g.Family)
        {
            case GpuFamily.G16:
            case GpuFamily.G20:
                if (t == null || !t.Known || !t.TpcsKnown)
                {
                    g.Verdict = UnlockVerdict.Unknown;
                    g.Summary = $"{g.Name}（{g.FamilyText} / {g.Family.DisplayName()}）：属于官方支持开核的系列，" +
                                "但这次测试输出里没有读到核心拓扑扫描结果，暂时无法判断有没有可回收的核心。请重新测试；仍然如此的话请查看下方日志。";
                    return;
                }
                if (t.Candidates <= 0)
                {
                    g.Verdict = UnlockVerdict.ComputeOnly;
                    g.Summary = $"{g.Name}（{g.FamilyText} / {g.Family.DisplayName()}）：" +
                                "检测到核心已是满血（或被硬件保护），没有可回收的屏蔽核心，不能开核增加核心；但可以解锁算力速率（SS0/SS1）。";
                }
                else
                {
                    g.Verdict = UnlockVerdict.CanUnlockCores;
                    g.Summary = $"{g.Name}（{g.FamilyText} / {g.Family.DisplayName()}）：发现 {t.Candidates} 个被屏蔽但健康的运算单元（TPC），" +
                          $"预计可回收约 {t.Candidates * 2} 个 SM；可以开核，同时支持算力解锁。";
                }
                break;

            case GpuFamily.G30:
                g.Verdict = UnlockVerdict.ComputeOnly;
                g.Summary = $"{g.Name}（{g.FamilyText} / RTX 30 系）：RTX 30 系被屏蔽的核心在硬件层面封死，官方目前无法回收，" +
                            "不能开核增加核心；但可以解锁张量算力速率（SS0/SS1，最高约 2 倍）。";
                break;

            case GpuFamily.G40:
                if (t != null && t.ReconfOff > 0 && !noOvrPlan)
                {
                    g.Verdict = UnlockVerdict.AdaOvr;
                    g.Summary = $"{g.Name}（{g.FamilyText} / RTX 40 系）：发现有 {t.ReconfOff} 个 RECONF 屏蔽的运算单元，" +
                                "有条件开核（需要在进入系统后再运行一步 OVR 操作才能生效）；同时支持算力解锁。";
                }
                else
                {
                    g.Verdict = UnlockVerdict.ComputeOnly;
                    g.Summary = $"{g.Name}（{g.FamilyText} / RTX 40 系）：没有发现可回收的 RECONF 屏蔽核心，不能开核增加核心；" +
                                "但可以解锁张量算力（含 FP8，最高约 2 倍）。";
                }
                break;

            default:
                g.Verdict = UnlockVerdict.ComputeOnly;
                g.Summary = $"{g.Name}（{g.FamilyText}）：可以解锁算力，但核心开核情况未识别。";
                break;
        }
    }

    private static GpuFamily MapFamily(string familyText)
    {
        var f = (familyText ?? "").ToLowerInvariant();
        if (f.StartsWith("ad10x")) return GpuFamily.G40;
        if (f.StartsWith("ga10") || f.StartsWith("ga102")) return GpuFamily.G30;
        if (f.StartsWith("tu10x")) return GpuFamily.G20;
        if (f.StartsWith("tu11x")) return GpuFamily.G16;
        return GpuFamily.Unknown;
    }

    private static int Rank(UnlockVerdict v) => v switch
    {
        UnlockVerdict.CanUnlockCores => 4,
        UnlockVerdict.AdaOvr => 3,
        UnlockVerdict.ComputeOnly => 2,
        UnlockVerdict.CannotUnlock => 1,
        _ => 0,
    };

    private static SsdiagFailureKind DetectFailure(SsdiagRun run, string output)
    {
        if (run == null) return SsdiagFailureKind.Other;

        if (run.LaunchErrorCode == 1223) return SsdiagFailureKind.UserCancelledUac;
        if (run.LaunchErrorCode == 225 || run.LaunchErrorCode == 1260)
            return SsdiagFailureKind.BlockedBySecuritySoftware;
        if (!string.IsNullOrEmpty(run.LaunchError)) return SsdiagFailureKind.Other;

        if (output.Contains("__WORKER_ERROR__:"))
        {
            var m = Regex.Match(output, @"__WORKER_ERROR__:(\d+):");
            var code = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            if (code == 1223) return SsdiagFailureKind.UserCancelledUac;
            if (code == 225 || code == 1260) return SsdiagFailureKind.BlockedBySecuritySoftware;
            return SsdiagFailureKind.Other;
        }

        if (output.Contains("OpenSCManager failed (admin required)"))
            return SsdiagFailureKind.NotElevated;

        if (Regex.IsMatch(output, @"win32\s+577\b|ERROR_INVALID_IMAGE_HASH"))
            return SsdiagFailureKind.SecureBootBlocked;

        if (Regex.IsMatch(output, @"StartService failed[^\n]*win32\s+(1450|1275|5|2|3)\b") ||
            output.Contains("ERROR_DRIVER_BLOCKED", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("Huorong", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("security software blocked", StringComparison.OrdinalIgnoreCase))
            return SsdiagFailureKind.BlockedBySecuritySoftware;

        if (output.Contains("GPU:     none") || output.Contains("no NVIDIA display adapter"))
            return SsdiagFailureKind.NoGpu;

        bool driverStarted = output.Contains("driver ready") || output.Contains("TPC die:") ||
                             output.Contains("transport:") || output.Contains("IN-SCOPE") ||
                             output.Contains("OUT-OF-SCOPE");

        if (string.IsNullOrWhiteSpace(output) && !driverStarted)
            return SsdiagFailureKind.BlockedBySecuritySoftware;

        if (!driverStarted && run.ExitCode != 0)
            return SsdiagFailureKind.Other;

        return SsdiagFailureKind.None;
    }

    private static string FailureText(SsdiagFailureKind kind, SsdiagRun run)
    {
        return kind switch
        {
            SsdiagFailureKind.UserCancelledUac =>
                "你取消了管理员授权，测试没有运行。\n测试工具必须以管理员权限运行，请重新点「重新测试」，并在弹出的用户账户控制窗口里点「是」。",
            SsdiagFailureKind.BlockedBySecuritySoftware =>
                "测试工具（ssdiag-x86_64-windows-0.9.12.exe）没有正常运行，很可能被火绒等安全软件拦截了。\n" +
                "请把该工具加入安全软件的信任区/白名单，或临时退出杀毒软件后，再点「重新测试」。\n" +
                "详细步骤请点主界面上的「如何加白名单 / 被拦截怎么办？」。",
            SsdiagFailureKind.SecureBootBlocked =>
                "测试工具需要加载一个小驱动来读取显卡状态，但被系统的「安全启动（Secure Boot）」拦住了（win32 577）。\n" +
                "请先按「帮助指导」里的步骤进入 BIOS 关闭安全启动，保存重启后再测试。\n" +
                "（如果已经关闭安全启动，可能是安全软件拦截，请点「如何加白名单」查看处理办法。）",
            SsdiagFailureKind.NotElevated =>
                "测试没有获得管理员权限。请重新点「重新测试」，在用户账户控制窗口点「是」。",
            SsdiagFailureKind.NoGpu =>
                "没有检测到 NVIDIA 显卡，无法测试是否能开核。",
            SsdiagFailureKind.Other =>
                $"测试工具运行失败（退出码 {run?.ExitCode}）。请查看下方日志后重新测试；若反复失败，可尝试关闭安全软件或换用无安全启动拦截的环境。",
            _ => "",
        };
    }
}
