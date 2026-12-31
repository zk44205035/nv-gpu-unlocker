using System.IO.Compression;

namespace NvUnlocker.Core;

/// <summary>
/// release 下载结果。
/// </summary>
public class ReleaseDownloadResult
{
    public string ExtractDir { get; init; }
    public string MakeUsbRootPath { get; init; }   // make-usbroot.ps1 或 .sh 的完整路径
    public string LoaderEfiPath { get; init; }      // loader.efi / BOOTX64.EFI 路径
    public string AssetsExePath { get; init; }      // assets.exe / assets 路径
    public string Version { get; init; }
}

public class ReleaseDownloader
{
    // 始终从原作者仓库获取最新正式 release
    private const string Repo = "physicsdolphin/nv-uefi-unlocker";

    // 镜像前缀（ghproxy 类），失败时兜底
    private static readonly string[] MirrorPrefixes = new[]
    {
        "https://mirror.ghproxy.com/",
        "https://ghproxy.net/",
        "https://gh-proxy.com/",
    };

    private readonly HttpClient _http;
    private readonly Action<string> _log;

    /// <summary>最近一次查询到的最新版本号（如 v2.2.1）。</summary>
    public string LatestTag { get; private set; }

    public ReleaseDownloader(Action<string> log)
    {
        _log = log;
        _http = new HttpClient();
        _http.Timeout = TimeSpan.FromMinutes(10);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("NvUnlocker/1.0");
    }

    /// <summary>
    /// 从 GitHub 查询原作者仓库最新 release（含预发布版，如 v2.3.0-rc7）的 zip 下载直链。
    /// 新版 16/20 系开核依赖 tpc_unlock（2026-12-25 起只在 rc 预发布版中提供），
    /// 所以这里按版本号取最新（同号时正式版优先于预发布版），而不是只看 /releases/latest。
    /// 查询过程不写入运行日志，只在失败时抛出异常由界面提示。
    /// </summary>
    public async Task<string> ResolveLatestAssetUrlAsync(CancellationToken ct)
    {
        // 首选：列出最近发布，按版本号挑最新（包含预发布版）
        try
        {
            var api = $"https://api.github.com/repos/{Repo}/releases?per_page=100";
            var json = await _http.GetStringAsync(api, ct);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            string bestTag = null, bestUrl = null;
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;
                var tag = rel.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(tag)) continue;
                if (!rel.TryGetProperty("assets", out var assets)) continue;

                var url = PickZipAssetUrl(assets);
                if (url == null) continue; // 没 zip 资产的 tag（例如只发了 ssdiag 的 release）跳过

                if (bestUrl == null || CompareTags(tag, bestTag) > 0)
                {
                    bestTag = tag;
                    bestUrl = url;
                }
            }
            if (bestUrl != null)
            {
                LatestTag = bestTag;
                return bestUrl;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 列表接口失败时退回 /releases/latest
        }

        var latestApi = $"https://api.github.com/repos/{Repo}/releases/latest";
        var latestJson = await _http.GetStringAsync(latestApi, ct);
        using var latestDoc = System.Text.Json.JsonDocument.Parse(latestJson);
        var latestRoot = latestDoc.RootElement;
        LatestTag = latestRoot.GetProperty("tag_name").GetString() ?? "latest";

        if (!latestRoot.TryGetProperty("assets", out var latestAssets))
            throw new Exception($"{Repo} 的最新 release（{LatestTag}）中没有找到可下载的 zip 压缩包。");

        var latestUrl = PickZipAssetUrl(latestAssets);
        if (latestUrl != null) return latestUrl;
        throw new Exception($"{Repo} 的最新 release（{LatestTag}）中没有找到可下载的 zip 压缩包。");
    }

    /// <summary>优先取名称含 nv-uefi-unlocker 的 zip，其次任意 zip。</summary>
    private static string PickZipAssetUrl(System.Text.Json.JsonElement assets)
    {
        string fallback = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Contains("nv-uefi-unlocker", StringComparison.OrdinalIgnoreCase))
                return url;
            fallback ??= url;
        }
        return fallback;
    }

    /// <summary>
    /// 比较 release tag 版本号：v2.3.0-rc7 &gt; v2.3.0-rc6 &gt; v2.2.1；
    /// 同主版本时正式版（2.3.0）高于预发布版（2.3.0-rc7）。
    /// </summary>
    internal static int CompareTags(string a, string b)
    {
        var (numA, preA) = ParseTag(a);
        var (numB, preB) = ParseTag(b);
        int len = Math.Max(numA.Length, numB.Length);
        for (int i = 0; i < len; i++)
        {
            int x = i < numA.Length ? numA[i] : 0;
            int y = i < numB.Length ? numB[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        // 主版本相同：正式版 > 预发布版
        bool stableA = string.IsNullOrEmpty(preA), stableB = string.IsNullOrEmpty(preB);
        if (stableA != stableB) return stableA ? 1 : -1;
        if (stableA) return 0;
        return CompareNatural(preA, preB);
    }

    private static (int[] nums, string pre) ParseTag(string tag)
    {
        var s = (tag ?? "").Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
        int dash = s.IndexOf('-');
        var core = dash >= 0 ? s.Substring(0, dash) : s;
        var pre = dash >= 0 ? s.Substring(dash + 1) : "";
        var parts = core.Split('.');
        var nums = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            // 允许 2.3.0.rc1 之类写法：只取前导数字
            var p = parts[i];
            int end = 0;
            while (end < p.Length && char.IsDigit(p[end])) end++;
            nums[i] = end > 0 && int.TryParse(p.Substring(0, end), out var n) ? n : 0;
        }
        return (nums, pre);
    }

    private static int CompareNatural(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var sa = a.Substring(si, i - si).TrimStart('0');
                var sb = b.Substring(sj, j - sj).TrimStart('0');
                if (sa.Length != sb.Length) return sa.Length.CompareTo(sb.Length);
                int cmp = string.CompareOrdinal(sa, sb);
                if (cmp != 0) return cmp;
            }
            else
            {
                int cmp = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (cmp != 0) return cmp;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    /// <summary>
    /// 下载 release 压缩包（直连 → 镜像兜底），解压到目标目录。
    /// </summary>
    public async Task<ReleaseDownloadResult> DownloadAndExtractAsync(
        string assetUrl, string destRoot, IProgress<(int percent, string msg)> progress,
        CancellationToken ct)
    {
        Directory.CreateDirectory(destRoot);
        var archivePath = Path.Combine(destRoot, "release-download.zip");

        // 依次尝试直连和各镜像
        var candidates = new List<string> { assetUrl };
        foreach (var prefix in MirrorPrefixes)
        {
            candidates.Add(prefix + assetUrl);
        }

        string lastError = null;
        foreach (var url in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                _log($"下载：{url}");
                await DownloadFileAsync(url, archivePath, progress, ct);
                lastError = null;
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex.Message;
                _log($"该来源失败：{ex.Message}");
            }
        }

        if (lastError != null)
            throw new Exception($"所有下载源均失败。最后错误：{lastError}。可改用「本地已下载包」方式。");

        // 解压
        var extractDir = Path.Combine(destRoot, "extracted");
        if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
        Directory.CreateDirectory(extractDir);

        _log("正在解压…");
        ZipFile.ExtractToDirectory(archivePath, extractDir);

        return LocateArtifacts(extractDir);
    }

    /// <summary>
    /// 处理用户手动指定的本地 release 压缩包。
    /// </summary>
    public ReleaseDownloadResult UseLocalPackage(string archivePath, string destRoot)
    {
        var extractDir = Path.Combine(destRoot, "extracted");
        if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
        Directory.CreateDirectory(extractDir);

        _log("正在解压本地包…");
        ZipFile.ExtractToDirectory(archivePath, extractDir);
        return LocateArtifacts(extractDir);
    }

    private async Task DownloadFileAsync(string url, string dest,
        IProgress<(int percent, string msg)> progress, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var total = resp.Content.Headers.ContentLength ?? -1;
        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var file = File.Create(dest);
        var buffer = new byte[81920];
        long read = 0;
        int n;
        while ((n = await stream.ReadAsync(buffer, ct)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, n), ct);
            read += n;
            if (total > 0)
            {
                var pct = (int)(read * 100 / total);
                progress?.Report((pct, $"{FormatSize(read)} / {FormatSize(total)}"));
            }
            else
            {
                progress?.Report((-1, $"{FormatSize(read)} 已下载"));
            }
        }
        progress?.Report((100, "下载完成"));
    }

    /// <summary>
    /// 在解压目录中定位关键产物：make-usbroot 脚本、loader.efi、assets.exe。
    /// </summary>
    private ReleaseDownloadResult LocateArtifacts(string extractDir)
    {
        // release 包可能套了一层或多层目录，先找 make-usbroot 脚本
        var scripts = Directory.GetFiles(extractDir, "make-usbroot.ps1", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(extractDir, "make-usbroot.sh", SearchOption.AllDirectories))
            .ToList();

        if (scripts.Count == 0)
            throw new Exception("解压目录中未找到 make-usbroot 脚本，release 包结构可能已变化。");

        var makeUsbRoot = scripts[0];
        var baseDir = Path.GetDirectoryName(makeUsbRoot);

        var loaderEfi = Directory.GetFiles(extractDir, "loader.efi", SearchOption.AllDirectories)
            .FirstOrDefault();
        if (loaderEfi == null)
            loaderEfi = Directory.GetFiles(extractDir, "BOOTX64.EFI", SearchOption.AllDirectories)
                .FirstOrDefault();

        // release 包中的 assets 工具实际文件名可能是 assets-x86_64-windows.exe / assets-x86_64-linux
        var assetsExe = Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories)
            .Where(f =>
            {
                var n = Path.GetFileName(f);
                return (n.StartsWith("assets", StringComparison.OrdinalIgnoreCase)
                        && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    || string.Equals(n, "assets", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "assets.exe", StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(f => Path.GetFileName(f).EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        _log($"定位到制盘脚本：{makeUsbRoot}");
        _log($"定位到 EFI：{(loaderEfi ?? "(未找到，将使用脚本内置)")}");
        _log($"定位到 assets：{(assetsExe ?? "(未找到，将使用脚本内置)")}");

        return new ReleaseDownloadResult
        {
            ExtractDir = extractDir,
            MakeUsbRootPath = makeUsbRoot,
            LoaderEfiPath = loaderEfi,
            AssetsExePath = assetsExe,
            Version = LatestTag ?? "latest",
        };
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1024.0 / 1024:F1} MB";
        return $"{bytes / 1024.0 / 1024 / 1024:F2} GB";
    }
}
