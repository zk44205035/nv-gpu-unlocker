using System.Net;
using System.Text;
using NvUnlocker.Core;
using DriveEntry = NvUnlocker.Core.DriveInfo;

namespace NvUnlocker;

public class MainForm : Form
{
    // ===== 主流程控件 =====
    private TabControl _tabs;

    // 第 1 步：ssdiag 测试
    private Button _testBtn;
    private Button _ssdiagUpdateBtn;
    private Label _testResultLabel;
    private Label _testDetailLabel;
    private LinkLabel _avHelpLink;

    private Label _gpuLabel;
    private Button _detectBtn;
    private ComboBox _familyCombo;
    private Button _turingGspBtn;

    private Button _downloadBtn;
    private Button _localPkgBtn;
    private ProgressBar _progress;
    private Label _statusLabel;

    private ComboBox _usbCombo;
    private Button _refreshUsbBtn;

    private Button _startBtn;
    private Button _cancelBtn;
    private RichTextBox _logBox;
    private Font _logFont;

    // ===== 帮助页控件 =====
    private ComboBox _helpFamilyCombo;
    private WebBrowser _helpBrowser;

    // ===== 状态 =====
    private readonly string _workDir;
    private readonly ReleaseDownloader _downloader;
    private readonly UsbMaker _usbMaker;
    private readonly SsdiagRunner _ssdiagRunner;
    private ReleaseDownloadResult _release;
    private SsdiagTestOutcome _testOutcome;
    private string _ssdiagExePath;
    private bool _isTuringFamily;
    private CancellationTokenSource _cts;
    private bool _busy;
    private List<FamilyOption> _helpOptions;

    private sealed class FamilyOption
    {
        public GpuFamily Family;
        public string Text;
        public override string ToString() => Text;
    }

    public MainForm()
    {
        _workDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NvUnlocker", "work");
        Directory.CreateDirectory(_workDir);

        _downloader = new ReleaseDownloader(Log);
        _usbMaker = new UsbMaker(Log);
        _ssdiagRunner = new SsdiagRunner(_workDir);

        BuildUi();
        Load += async (_, _) => await InitAsync();
    }

    // ================= UI 构建 =================

    private void BuildUi()
    {
        Text = "NVIDIA 一键开核工具";
        Width = 980;
        Height = 900;
        MinimumSize = new Size(880, 800);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        ApplyAppIcon();

        _tabs = new TabControl { Dock = DockStyle.Fill };
        _tabs.TabPages.Add(BuildMainPage());
        _tabs.TabPages.Add(BuildHelpPage());
        Controls.Add(_tabs);
    }

    /// <summary>设置窗口左上角与任务栏使用的应用图标。</summary>
    private void ApplyAppIcon()
    {
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("NvUnlocker.app.ico");
            if (stream != null)
            {
                Icon = new System.Drawing.Icon(stream, new Size(48, 48));
                return;
            }
        }
        catch
        {
            // 内嵌图标读取失败时退回 exe 自带图标
        }
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
        }
        catch
        {
            // 图标加载失败不影响程序运行
        }
    }

    private TabPage BuildMainPage()
    {
        var page = new TabPage("开始使用");
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

        // --- 第 1 步：测试显卡能不能开核（ssdiag 0.9.12，管理员） ---
        var testBox = new GroupBox
        {
            Text = "第 1 步：先测试显卡能不能开核（官方 ssdiag，默认内置 0.9.12，需要管理员权限）",
            Left = 12, Top = 10, Width = 930, Height = 200,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
        };
        var testTip = new Label
        {
            Left = 14, Top = 22, Width = 900, Height = 42,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Text = "点下面按钮运行官方测试工具 ssdiag（默认内置 0.9.12，可点「检测更新」升级到原作者发布的最新版），它只读取显卡状态并告诉你：这块卡能不能开核。\n" +
                   "测试需要管理员权限（会弹出用户账户控制，请点「是」）；如果测试结果是不能开核，后面的步骤就不用做了。",
        };
        _avHelpLink = new LinkLabel
        {
            Left = 14, Top = 66, Width = 900, Height = 22,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Text = "⚠ 火绒等安全软件可能拦截测试工具，导致测试失败。点这里查看：如何加白名单 / 被拦截怎么办？",
            LinkColor = Color.FromArgb(200, 110, 0),
            ActiveLinkColor = Color.FromArgb(230, 130, 0),
            LinkBehavior = LinkBehavior.HoverUnderline,
        };
        _avHelpLink.Click += (_, _) => ShowSecurityGuideDialog();

        _testBtn = new Button
        {
            Text = "开始测试（管理员）", Left = 14, Top = 94, Width = 164, Height = 36,
            BackColor = Color.FromArgb(41, 98, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
        };
        _testBtn.Click += async (_, _) => await OnTestClickAsync();

        _ssdiagUpdateBtn = new Button
        {
            Text = "检测更新", Left = 186, Top = 94, Width = 96, Height = 36,
        };
        _ssdiagUpdateBtn.Click += async (_, _) => await OnCheckSsdiagUpdateClickAsync();

        _testResultLabel = new Label
        {
            Left = 292, Top = 92, Width = 622, Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold),
            ForeColor = Color.FromArgb(90, 90, 100),
            Text = "尚未测试。",
        };
        _testDetailLabel = new Label
        {
            Left = 14, Top = 138, Width = 900, Height = 56,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = Color.FromArgb(55, 60, 70),
            Text = "测试完成后，这里会显示你的显卡能不能开核，以及扫描到的核心数量。",
        };
        testBox.Controls.AddRange(new Control[] { testTip, _avHelpLink, _testBtn, _ssdiagUpdateBtn, _testResultLabel, _testDetailLabel });

        // --- 第 2 步：确认显卡 ---
        var gpuBox = new GroupBox
        {
            Text = "第 2 步：确认显卡代际（以第 1 步测试结果为准）",
            Left = 12, Top = 218, Width = 930, Height = 96,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
        };
        _gpuLabel = new Label
        {
            Left = 14, Top = 24, Width = 640, Height = 26,
            Text = "尚未检测显卡。",
        };
        _detectBtn = new Button
        {
            Text = "检测显卡", Left = 680, Top = 20, Width = 100, Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        _detectBtn.Click += (_, _) => DetectGpus();
        var famLabel = new Label { Left = 14, Top = 60, Width = 80, Height = 24, Text = "目标代际：" };
        _familyCombo = new ComboBox
        {
            Left = 96, Top = 56, Width = 200, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList,
        };
        _familyCombo.Items.Add(new FamilyOption { Family = GpuFamily.G16, Text = "GTX 16 系（-Family 16）" });
        _familyCombo.Items.Add(new FamilyOption { Family = GpuFamily.G20, Text = "RTX 20 系（-Family 20）" });
        _familyCombo.Items.Add(new FamilyOption { Family = GpuFamily.G30, Text = "RTX 30 系（-Family 30）" });
        _familyCombo.Items.Add(new FamilyOption { Family = GpuFamily.G40, Text = "RTX 40 系（-Family 40）" });
        _turingGspBtn = new Button
        {
            Text = "开启 Turing GSP 模式（16/20 系可选，需重启）",
            Left = 312, Top = 54, Width = 430, Height = 30,
            Visible = false,
        };
        _turingGspBtn.Click += async (_, _) => await OnTuringGspClickAsync();
        gpuBox.Controls.AddRange(new Control[] { _gpuLabel, _detectBtn, famLabel, _familyCombo, _turingGspBtn });

        // --- 第 3 步：下载 ---
        var dlBox = new GroupBox
        {
            Text = "第 3 步：获取官方工具包（联网下载）",
            Left = 12, Top = 322, Width = 930, Height = 112,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
        };
        _downloadBtn = new Button { Text = "下载最新版本", Left = 14, Top = 26, Width = 120, Height = 30 };
        _downloadBtn.Click += async (_, _) => await OnDownloadClickAsync();
        _localPkgBtn = new Button { Text = "使用本地压缩包…", Left = 146, Top = 26, Width = 140, Height = 30 };
        _localPkgBtn.Click += (_, _) => OnLocalPackageClick();
        _progress = new ProgressBar
        {
            Left = 14, Top = 66, Width = 900, Height = 18,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _statusLabel = new Label
        {
            Left = 14, Top = 88, Width = 900, Height = 20,
            Text = "尚未下载。",
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        dlBox.Controls.AddRange(new Control[] { _downloadBtn, _localPkgBtn, _progress, _statusLabel });

        // --- 第 4 步：U 盘 ---
        var usbBox = new GroupBox
        {
            Text = "第 4 步：选择 U 盘（FAT32，内容会被覆盖，请先备份）",
            Left = 12, Top = 442, Width = 930, Height = 86,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
        };
        _usbCombo = new ComboBox
        {
            Left = 14, Top = 30, Width = 670, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _refreshUsbBtn = new Button
        {
            Text = "刷新 U 盘", Left = 700, Top = 28, Width = 110, Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        _refreshUsbBtn.Click += (_, _) => RefreshUsb();
        usbBox.Controls.AddRange(new Control[] { _usbCombo, _refreshUsbBtn });

        // --- 一键制作 ---
        _startBtn = new Button
        {
            Text = "一键开始制作", Left = 12, Top = 538, Width = 180, Height = 40,
            BackColor = Color.FromArgb(39, 174, 96), ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
        };
        _startBtn.Click += async (_, _) => await OnStartClickAsync();
        _cancelBtn = new Button
        {
            Text = "取消", Left = 204, Top = 538, Width = 90, Height = 40, Enabled = false,
        };
        _cancelBtn.Click += (_, _) => { try { _cts?.Cancel(); } catch { } };

        // 「一键开始制作」旁边的醒目提醒：U 盘启动前必须先关掉 BIOS 安全启动
        var secureBootTip = new Label
        {
            Left = 310, Top = 536, Width = 632, Height = 44,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(192, 57, 43),
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "⚠ 制作前请先重启进 BIOS 关闭 Secure Boot（安全启动），否则 U 盘启动会被拦截、无法解锁。",
        };

        // --- 日志 ---
        // 用 RichTextBox 按 ANSI 转义序列着色，配色与 cmd 默认控制台一致：
        // 黑底 #0C0C0C、灰白字 #CCCCCC，ssdiag 的黄色/青色/绿色/红色/橙色原样呈现。
        var logLabel = new Label { Left = 12, Top = 588, Width = 200, Height = 20, Text = "运行日志：" };
        _logFont = new Font("Consolas", 9F);
        _logBox = new RichTextBox
        {
            Left = 12, Top = 612, Width = 930, Height = 230,
            Multiline = true, ReadOnly = true, WordWrap = true, DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            BackColor = AnsiColorizer.DefaultBackground,
            ForeColor = AnsiColorizer.DefaultForeground,
            Font = _logFont,
        };

        panel.Controls.AddRange(new Control[]
        {
            testBox, gpuBox, dlBox, usbBox, _startBtn, _cancelBtn, secureBootTip, logLabel, _logBox
        });

        // 显式响应式布局：主面板在 Dock=Fill 之前尺寸还是 0/默认值，
        // 若依赖 WinForms 的 Right/Bottom 锚点会算出负边距，把控件撑出窗口。
        void ApplyResponsiveLayout()
        {
            var w = panel.ClientSize.Width;
            var h = panel.ClientSize.Height;
            if (w <= 0) return;
            var boxW = Math.Max(600, w - 24);
            testBox.Width = boxW;
            gpuBox.Width = boxW;
            dlBox.Width = boxW;
            usbBox.Width = boxW;
            secureBootTip.Width = Math.Max(360, boxW - secureBootTip.Left);
            _logBox.Width = boxW;
            _logBox.Height = Math.Max(140, h - _logBox.Top - 14);
        }
        panel.Resize += (_, _) => ApplyResponsiveLayout();
        panel.HandleCreated += (_, _) => ApplyResponsiveLayout();

        page.Controls.Add(panel);
        return page;
    }

    private TabPage BuildHelpPage()
    {
        var page = new TabPage("帮助指导");
        var top = new Panel { Dock = DockStyle.Top, Height = 52 };
        var label = new Label { Left = 14, Top = 16, Width = 110, Height = 24, Text = "选择显卡代际：" };
        _helpFamilyCombo = new ComboBox
        {
            Left = 128, Top = 12, Width = 220, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList,
        };
        _helpFamilyCombo.SelectedIndexChanged += (_, _) => RenderHelp();
        top.Controls.AddRange(new Control[] { label, _helpFamilyCombo });

        _helpBrowser = new WebBrowser
        {
            Dock = DockStyle.Fill,
            AllowWebBrowserDrop = false,
            ScriptErrorsSuppressed = true,
            WebBrowserShortcutsEnabled = true,
        };

        page.Controls.Add(_helpBrowser);
        page.Controls.Add(top);
        return page;
    }

    // ================= 初始化 =================

    private async Task InitAsync()
    {
        DetectGpus();
        RefreshUsb();
        BuildHelpFamilyCombo();
        UpdateStepGate();
        Log("欢迎使用。请先完成第 1 步：点「开始测试（管理员）」，用官方 ssdiag 0.9.12 测试显卡能不能开核。");
        Log("提示：如果弹出「用户账户控制」请点「是」；火绒等安全软件可能拦截测试工具，界面上的橙色链接里有处理办法。");

        // 启动时静默尝试联网查询最新版本号（失败不影响使用）
        try
        {
            var url = await _downloader.ResolveLatestAssetUrlAsync(CancellationToken.None);
            if (url != null) SetStatus("已连接 GitHub，可点击「下载最新版本」。");
        }
        catch
        {
            SetStatus("暂未联网或连接 GitHub 失败，可稍后点击「下载最新版本」重试。");
        }
    }

    private void BuildHelpFamilyCombo()
    {
        _helpOptions = new List<FamilyOption>
        {
            new() { Family = GpuFamily.G16, Text = "GTX 16 系" },
            new() { Family = GpuFamily.G20, Text = "RTX 20 系" },
            new() { Family = GpuFamily.G30, Text = "RTX 30 系" },
            new() { Family = GpuFamily.G40, Text = "RTX 40 系" },
        };
        _helpFamilyCombo.Items.Clear();
        foreach (var o in _helpOptions) _helpFamilyCombo.Items.Add(o);
        _helpFamilyCombo.SelectedIndex = 0;
    }

    // ================= 显卡检测 =================

    private void DetectGpus()
    {
        var gpus = GpuDetector.Detect();
        if (gpus.Count == 0)
        {
            _gpuLabel.Text = "未检测到 NVIDIA 显卡（可在下方手动选择目标代际）。";
            Log("未检测到 NVIDIA 显卡，可手动选择代际。");
            return;
        }

        _gpuLabel.Text = "检测到：" + string.Join("  |  ", gpus.Select(g => g.ToString()));

        // 取最高代际作为默认
        var best = gpus.Where(g => g.Family != GpuFamily.Unknown)
            .OrderByDescending(g => (int)g.Family).FirstOrDefault();
        if (best != null)
        {
            for (int i = 0; i < _familyCombo.Items.Count; i++)
            {
                if (_familyCombo.Items[i] is FamilyOption fo && fo.Family == best.Family)
                {
                    _familyCombo.SelectedIndex = i;
                    break;
                }
            }
            Log($"默认目标代际：{best.Family.DisplayName()}（-Family {(int)best.Family}），仅按显卡名称推断，最终以第 1 步测试结果为准。");
        }
        else
        {
            Log("检测到 NVIDIA 显卡，但型号不在支持范围（仅 16/20/30/40 系）。");
        }
    }

    // ================= 第 1 步：ssdiag 测试 =================

    private async Task OnTestClickAsync()
    {
        if (_busy) return;
        _busy = true;
        var oldText = _testBtn.Text;
        _testBtn.Text = "测试中…";
        SetTestResult("⏳ 正在测试…", Color.FromArgb(40, 80, 140),
            $"正在准备官方测试工具 ssdiag {_ssdiagRunner.GetInstalledVersion()} …");
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        _cts = cts;
        UpdateStepGate();

        try
        {
            var exe = await _ssdiagRunner.EnsureToolAsync(Log, cts.Token);
            _ssdiagExePath = exe;
            Log($"测试工具：{exe}");
            Log("正在以管理员身份运行测试工具。如果弹出「用户账户控制」，请点「是」。");
            SetTestResult("⏳ 正在测试…", Color.FromArgb(40, 80, 140),
                "正在读取显卡状态，请稍候……\n如果火绒等安全软件弹出拦截提示，请选择「允许 / 信任」。");

            var run = await _ssdiagRunner.RunAsync(exe, Log, cts.Token);
            if (!string.IsNullOrWhiteSpace(run.Output))
            {
                Log("---------- ssdiag 原始输出 ----------");
                AppendLogAnsi(run.Output.EndsWith("\n") ? run.Output : run.Output + "\n");
                Log("---------- ssdiag 输出结束 ----------");
            }
            var outcome = SsdiagVerdictParser.Evaluate(run);
            Log("\x1b[1;36m================ 测试结论 ================\x1b[0m");
            Log(AnsiLook(outcome));
            if (!string.IsNullOrWhiteSpace(outcome.Detail)) Log(outcome.Detail);
            ApplyTestOutcome(outcome, showPopup: true);
        }
        catch (OperationCanceledException)
        {
            var outcome = new SsdiagTestOutcome
            {
                Failure = SsdiagFailureKind.Other,
                Verdict = UnlockVerdict.Unknown,
                Headline = "⚠ 测试未完成",
                Detail = "测试超时或已取消。请重新点「重新测试（管理员）」；如果一直卡住，检查是否被杀毒软件拦截。",
            };
            ApplyTestOutcome(outcome, showPopup: true);
        }
        catch (Exception ex)
        {
            Log("测试出错：" + ex.Message);
            var outcome = new SsdiagTestOutcome
            {
                Failure = SsdiagFailureKind.Other,
                Verdict = UnlockVerdict.Unknown,
                Headline = "⚠ 测试未完成",
                Detail = "运行测试工具时出错：" + ex.Message + "\n请查看下方日志后重新测试。",
            };
            ApplyTestOutcome(outcome, showPopup: true);
        }
        finally
        {
            _busy = false;
            _cts = null;
            _testBtn.Text = "重新测试（管理员）";
            UpdateStepGate();
        }
    }

    // ================= 第 1 步：ssdiag 检测更新 =================

    private async Task OnCheckSsdiagUpdateClickAsync()
    {
        if (_busy) return;
        _busy = true;
        _ssdiagUpdateBtn.Text = "检测中…";
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        _cts = cts;
        UpdateStepGate();
        try
        {
            var current = _ssdiagRunner.GetInstalledVersion();
            Log($"正在检查 ssdiag 更新（当前版本 {current}）…");
            var info = await _ssdiagRunner.CheckForUpdateAsync(current, cts.Token);
            if (!info.HasUpdate)
            {
                Log($"ssdiag 已是最新版本（{info.LatestVersion}），继续使用当前版本。");
                MessageBox.Show(
                    $"当前已是最新版本：ssdiag {info.LatestVersion}。\n继续使用当前版本即可。",
                    "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Log($"发现新版本 ssdiag {info.LatestVersion}（当前 {current}），正在下载…");
            var path = await _ssdiagRunner.DownloadUpdateAsync(info, Log, cts.Token);
            Log($"ssdiag 已更新到 {info.LatestVersion}：{path}");
            MessageBox.Show(
                $"已下载并校验 ssdiag {info.LatestVersion}。\n下次点「重新测试（管理员）」时会自动使用新版本。",
                "更新完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("检测更新已取消或超时。");
        }
        catch (Exception ex)
        {
            Log("检查 ssdiag 更新失败：" + ex.Message);
            MessageBox.Show(
                ex.Message + "\n\n当前仍可使用已有版本（内置 " + SsdiagRunner.SsdiagVersion + "）。",
                "检查更新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = false;
            _cts = null;
            _ssdiagUpdateBtn.Text = "检测更新";
            UpdateStepGate();
        }
    }

    // 结论标题按含义着色（与 cmd 控制台亮色一致）：可开核=绿，警告/受限=黄，不能/失败=红
    private static string AnsiLook(SsdiagTestOutcome outcome)
    {
        string code;
        if (outcome.Failure != SsdiagFailureKind.None)
        {
            code = outcome.Failure switch
            {
                SsdiagFailureKind.BlockedBySecuritySoftware => "93",
                SsdiagFailureKind.SecureBootBlocked => "93",
                SsdiagFailureKind.UserCancelledUac => "93",
                _ => "91",
            };
        }
        else
        {
            code = outcome.Verdict switch
            {
                UnlockVerdict.CanUnlockCores => "92",
                UnlockVerdict.AdaOvr => "92",
                UnlockVerdict.ComputeOnly => "93",
                UnlockVerdict.CannotUnlock => "91",
                _ => "93",
            };
        }
        return $"\x1b[{code}m{outcome.Headline}\x1b[0m";
    }

    private void ApplyTestOutcome(SsdiagTestOutcome outcome, bool showPopup)
    {
        _testOutcome = outcome;

        // 标题与颜色
        _testResultLabel.Text = outcome.Headline;
        _testResultLabel.ForeColor = outcome.Verdict switch
        {
            UnlockVerdict.CanUnlockCores => Color.FromArgb(20, 140, 60),
            UnlockVerdict.AdaOvr => Color.FromArgb(20, 140, 60),
            UnlockVerdict.ComputeOnly => Color.FromArgb(200, 110, 0),
            UnlockVerdict.CannotUnlock => Color.FromArgb(190, 40, 40),
            _ => Color.FromArgb(160, 90, 0),
        };

        // 摘要两行
        var lines = (outcome.Detail ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        var summary = lines.Length == 0 ? outcome.Headline : string.Join("\n", lines.Take(2));
        if (summary.Length > 220) summary = summary.Substring(0, 220) + "…";
        _testDetailLabel.Text = summary;

        // 同步代际：以 ssdiag 读到的芯片家族为准（能正确处理 TU106 版 GTX 1650 = tu10x）
        var detected = outcome.Gpus.FirstOrDefault(g => g.InScope && g.Family != GpuFamily.Unknown);
        if (detected != null)
        {
            for (int i = 0; i < _familyCombo.Items.Count; i++)
            {
                if (_familyCombo.Items[i] is FamilyOption fo && fo.Family == detected.Family)
                {
                    _familyCombo.SelectedIndex = i;
                    break;
                }
            }
            _isTuringFamily = detected.Family == GpuFamily.G16 || detected.Family == GpuFamily.G20;
            Log($"测试识别的芯片家族：{detected.FamilyText} → {detected.Family.DisplayName()}（-Family {(int)detected.Family}）");
        }
        else if (outcome.Failure != SsdiagFailureKind.None || outcome.Verdict == UnlockVerdict.CannotUnlock)
        {
            _isTuringFamily = false;
        }

        UpdateStepGate();

        if (!showPopup) return;

        if (outcome.Failure != SsdiagFailureKind.None)
        {
            if (outcome.Failure == SsdiagFailureKind.BlockedBySecuritySoftware ||
                outcome.Failure == SsdiagFailureKind.SecureBootBlocked)
            {
                ShowSecurityGuideDialog(outcome.Detail, outcome.Failure == SsdiagFailureKind.SecureBootBlocked);
            }
            else
            {
                MessageBox.Show(outcome.Headline + "\n\n" + outcome.Detail, "测试未完成",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return;
        }

        if (outcome.Verdict == UnlockVerdict.CannotUnlock)
        {
            MessageBox.Show(outcome.Headline + "\n\n" + outcome.Detail, "测试结果：不能开核",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else if (outcome.CanContinue)
        {
            MessageBox.Show(outcome.Headline + "\n\n" + outcome.Detail, "测试结果",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            MessageBox.Show(outcome.Headline + "\n\n" + outcome.Detail, "测试未完成",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SetTestResult(string headline, Color color, string detail)
    {
        if (InvokeRequired) { BeginInvoke(new Action(() => SetTestResult(headline, color, detail))); return; }
        _testResultLabel.Text = headline;
        _testResultLabel.ForeColor = color;
        _testDetailLabel.Text = detail;
    }

    private string BuildSecurityGuideText()
    {
        var toolsDir = Path.Combine(_workDir, "tools");
        var exePath = string.IsNullOrEmpty(_ssdiagExePath)
            ? Path.Combine(toolsDir, SsdiagRunner.SsdiagFileName)
            : _ssdiagExePath;
        var appDir = AppContext.BaseDirectory.TrimEnd('\\');

        return
            "为什么会被拦截？\n" +
            "ssdiag 测试工具在读取显卡状态时，会临时加载一个官方自带的小驱动 pmxdrv.sys（测试结束会自动停止并删除）。\n" +
            "火绒的「漏洞驱动拦截」等防护会把它当成风险驱动拦下来，导致测试失败、没反应或报错。\n\n" +
            "请按下面任意一种方法处理后，回到软件点「重新测试（管理员）」：\n\n" +
            "【方法一：把测试工具加入信任区（推荐）】\n" +
            "1. 打开火绒安全软件 → 点右上角「菜单」（三条横线）→ 进入「信任区」。\n" +
            "2. 点「添加文件」或「添加文件夹」，选择测试工具所在目录：\n" +
            $"   {toolsDir}\n" +
            "   （如果测试工具在别的位置，请把下面这个文件加入信任区：）\n" +
            $"   {exePath}\n" +
            "3. 建议把本软件所在目录也加入信任区：\n" +
            $"   {appDir}\n" +
            "4. 如果火绒弹出拦截提示，请选择「允许」或「信任」。\n\n" +
            "【方法二：火绒仍拦截时，放行驱动指纹】\n" +
            "火绒的「漏洞驱动拦截」可能按驱动指纹拦截（只把 exe 加入信任区不够）。\n" +
            "请在火绒的拦截弹窗/日志里选择信任，或把下面的驱动指纹加入信任/放行名单：\n" +
            $"   SHA-1:   {SsdiagRunner.PmxdrvSha1}\n" +
            $"   SHA-256: {SsdiagRunner.PmxdrvSha256}\n" +
            "（可以点下方「复制驱动放行指纹」按钮直接复制。）\n\n" +
            "【方法三：临时退出安全软件】\n" +
            "1. 在电脑右下角托盘找到火绒图标，右键 → 退出。\n" +
            "2. 如有必要，在 Windows 安全中心 → 病毒和威胁防护 → 暂时关闭「实时保护」。\n" +
            "3. 回到软件重新点「重新测试（管理员）」。\n" +
            "4. 测试完成后，记得把火绒 / 实时保护重新打开。\n\n" +
            "补充：如果测试提示的是「安全启动（Secure Boot）拦截了驱动」，请先按「帮助指导」第 3 步进 BIOS 关闭安全启动，保存重启后再测试。";
    }

    private void ShowSecurityGuideDialog(string prefix = null, bool secureBoot = false)
    {
        var title = secureBoot ? "测试被安全启动拦截" : "火绒等安全软件拦截了测试工具";
        var text = (string.IsNullOrEmpty(prefix) ? "" : prefix.Trim() + "\n\n────────────\n\n");
        if (secureBoot)
        {
            text +=
                "测试工具需要临时加载一个小驱动来读取显卡状态，但被系统的安全启动（Secure Boot）拦住了（错误码 win32 577）。\n\n" +
                "解决办法：\n" +
                "1. 重启电脑，开机时按 Del 或 F2 进入 BIOS/UEFI 设置（不同品牌按键不同）。\n" +
                "2. 在 Security（安全）或 Boot（启动）选项里找到 Secure Boot，改成 Disabled（关闭）。\n" +
                "3. 按 F10 保存并重启电脑。\n" +
                "4. 回到本软件重新点「重新测试（管理员）」。\n\n" +
                "如果已经关闭安全启动仍然报同样的错，请按安全软件的提示处理：\n\n";
        }
        text += BuildSecurityGuideText();
        ShowTextDialog(title, text, withCopyFingerprints: true);
    }

    private void ShowTextDialog(string title, string text, bool withCopyFingerprints)
    {
        using var f = new Form
        {
            Text = title,
            Width = 760,
            Height = 560,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            Font = new Font("Microsoft YaHei UI", 9.5F),
            TopMost = true,
        };
        var tb = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Left = 12, Top = 12, Width = 720, Height = 450,
            // WinForms 多行 TextBox 必须用 \r\n 才会真正换行
            Text = (text ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"),
            BackColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 9F),
        };
        f.Shown += (_, _) =>
        {
            tb.Select(0, 0);
            tb.ScrollToCaret();
        };
        var btnClose = new Button
        {
            Text = "关闭", Left = 642, Top = 474, Width = 90, Height = 34,
            DialogResult = DialogResult.Cancel,
        };
        f.Controls.Add(tb);
        f.Controls.Add(btnClose);
        if (withCopyFingerprints)
        {
            var btnCopy = new Button
            {
                Text = "复制驱动放行指纹", Left = 470, Top = 474, Width = 160, Height = 34,
            };
            btnCopy.Click += (_, _) =>
            {
                try
                {
                    Clipboard.SetText($"SHA-1: {SsdiagRunner.PmxdrvSha1}\nSHA-256: {SsdiagRunner.PmxdrvSha256}");
                    btnCopy.Text = "已复制到剪贴板";
                }
                catch
                {
                    btnCopy.Text = "复制失败，请手动选中";
                }
            };
            f.Controls.Add(btnCopy);
        }
        f.AcceptButton = btnClose;
        f.CancelButton = btnClose;
        f.ShowDialog(this);
    }

    // ================= Turing 专属：开启 GSP 模式（可选） =================

    private async Task OnTuringGspClickAsync()
    {
        if (_busy) return;
        var script = Path.Combine(AppContext.BaseDirectory, "Assets", "tools", "enable-turing-unlock.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show("找不到官方脚本 enable-turing-unlock.ps1。\n请确认程序目录下 Assets\\tools 文件夹完整。",
                "缺少脚本", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var confirm = MessageBox.Show(
            "即将以管理员身份运行官方脚本 enable-turing-unlock.ps1。\n\n" +
            "它只做一件事：把 Turing 架构显卡（GTX 16 系 / RTX 20 系）的驱动模式设置为 GSP（EnableGpuFirmware=1）。\n" +
            "这是官方实机验证最多的解锁前置条件（不强制，默认 small-WPR 下 legacy 模式也能用）。\n\n" +
            "运行完成后，需要你手动「重启」电脑（不是关机再开，也不是休眠恢复）才会生效。\n\n是否继续？",
            "开启 Turing GSP 模式", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        _busy = true;
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        _cts = cts;
        UpdateStepGate();
        try
        {
            Log("正在以管理员身份运行 enable-turing-unlock.ps1 …");
            var res = await _ssdiagRunner.RunPowerShellScriptElevatedAsync(script, Log, cts.Token);
            if (res.LaunchErrorCode == 1223)
            {
                MessageBox.Show("你取消了管理员授权，脚本没有运行。", "已取消", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (res.Success)
            {
                Log("enable-turing-unlock.ps1 执行成功。");
                MessageBox.Show(
                    "已把 Turing 显卡的驱动模式设置为 GSP（EnableGpuFirmware=1）。\n\n" +
                    "请现在完整「重启」电脑（开始菜单 → 重启），重启后再回来继续制作启动盘或使用启动盘。\n" +
                    "注意：不要用休眠恢复代替重启，休眠会沿用旧驱动模式。",
                    "设置成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                Log($"enable-turing-unlock.ps1 执行失败（退出码 {res.ExitCode}）。");
                MessageBox.Show(
                    "脚本执行失败（退出码 " + res.ExitCode + "）。\n" +
                    "请查看下方运行日志；如果提示权限不足，请确认在用户账户控制窗口点了「是」。",
                    "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            Log("GSP 模式设置已取消或超时。");
        }
        catch (Exception ex)
        {
            Log("运行 enable-turing-unlock.ps1 出错：" + ex.Message);
            MessageBox.Show(ex.Message, "出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false; _cts = null; UpdateStepGate();
        }
    }

    // ================= U 盘 =================

    private void RefreshUsb()
    {
        _usbCombo.Items.Clear();
        var drives = UsbDetector.GetRemovableDrives();
        var fixedDrives = UsbDetector.GetFixedDrives();
        var sys = UsbDetector.SystemDriveLetter;

        foreach (var d in drives)
        {
            // 硬拦截：系统盘、固定盘一律拒绝
            if (d.Letter == sys || fixedDrives.Contains(d.Letter)) continue;
            _usbCombo.Items.Add(new DriveOption { Drive = d });
        }

        if (_usbCombo.Items.Count > 0)
        {
            _usbCombo.SelectedIndex = 0;
            Log($"检测到 {_usbCombo.Items.Count} 个可移动 U 盘。");
        }
        else
        {
            Log("未检测到可移动 U 盘，请插上 U 盘后点「刷新 U 盘」。");
        }
    }

    private sealed class DriveOption
    {
        public DriveEntry Drive;
        public override string ToString() => Drive.Display;
    }

    // ================= 下载 =================

    private async Task OnDownloadClickAsync()
    {
        if (_busy) return;
        try
        {
            _busy = true;
            SetBusyUi(true);
            using var cts = new CancellationTokenSource();
            _cts = cts;
            await EnsureReleaseAsync(cts.Token, forceRefresh: true);
            MessageBox.Show("官方工具包已下载并解压完成。", "完成",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("下载已取消。");
        }
        catch (Exception ex)
        {
            Log("下载失败：" + ex.Message);
            MessageBox.Show(ex.Message, "下载失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false; _cts = null; SetBusyUi(false);
        }
    }

    private async Task EnsureReleaseAsync(CancellationToken ct, bool forceRefresh = false)
    {
        if (_release != null && !forceRefresh) return;

        _progress.Value = 0;
        SetStatus("正在查询最新版本…");
        var url = await _downloader.ResolveLatestAssetUrlAsync(ct);
        if (string.IsNullOrEmpty(url))
            throw new Exception("最新 release 中未找到可下载的压缩包（zip）。");
        if (!string.IsNullOrEmpty(_downloader.LatestTag))
            SetStatus($"已找到最新版本 {_downloader.LatestTag}，准备下载…");

        var dest = Path.Combine(_workDir, "release");
        bool downloadDone = false; // Progress 回调会异步派发，完成后到达的旧进度不再覆盖状态
        var progress = new Progress<(int percent, string msg)>(p =>
        {
            if (downloadDone) return;
            if (p.percent >= 0)
            {
                _progress.Value = Math.Min(100, Math.Max(0, p.percent));
                SetStatus($"正在下载：{p.percent}%  {p.msg}");
            }
            else
            {
                SetStatus($"正在下载：{p.msg}");
            }
        });

        _release = await _downloader.DownloadAndExtractAsync(url, dest, progress, ct);
        downloadDone = true;
        // Progress 是异步派发的，最后几个（包括 100%）回调可能在 await 返回之后才到、或被上面的
        // downloadDone 丢弃，导致进度条停在 98%/99%。这里显式把进度条补满。
        _progress.Value = _progress.Maximum;
        SetStatus($"下载并解压完成（{_release.Version}）。");
        Log($"工具包已就绪，版本：{_release.Version}");
    }

    private void OnLocalPackageClick()
    {
        if (_busy) return;
        using var dlg = new OpenFileDialog
        {
            Title = "选择已下载的 nv-uefi-unlocker release 压缩包",
            Filter = "压缩包 (*.zip)|*.zip|所有文件 (*.*)|*.*",
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            _release = _downloader.UseLocalPackage(dlg.FileName, Path.Combine(_workDir, "release"));
            _progress.Value = _progress.Maximum;
            SetStatus("已加载本地压缩包。");
            MessageBox.Show("本地工具包已加载并解压完成。", "完成",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("加载本地包失败：" + ex.Message);
            MessageBox.Show(ex.Message, "加载失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ================= 一键制作 =================

    private async Task OnStartClickAsync()
    {
        if (_busy) return;

        if (_testOutcome == null || !_testOutcome.CanContinue)
        {
            MessageBox.Show("请先完成第 1 步的显卡测试，并确认测试结果允许继续。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var famOpt = _familyCombo.SelectedItem as FamilyOption;
        if (famOpt == null)
        {
            MessageBox.Show("请先检测显卡或在「目标代际」中选择一个。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // 与第 1 步测试识别出的官方家族做交叉校验，防止选错代际导致启动盘不被识别
        var detected = _testOutcome.Gpus.FirstOrDefault(g => g.InScope && g.Family != GpuFamily.Unknown);
        if (detected != null && detected.Family != famOpt.Family)
        {
            var mismatch = MessageBox.Show(
                $"第 1 步测试结果显示你的显卡属于 {detected.Family.DisplayName()}（-Family {(int)detected.Family}），" +
                $"但目标代际选的是 {famOpt.Family.DisplayName()}（-Family {(int)famOpt.Family}）。\n\n" +
                "代际选错会导致制作出的启动盘不被你的显卡识别（loader 启动时会跳过它）。\n\n" +
                "是否仍按所选代际继续？",
                "代际与测试结果不一致", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (mismatch != DialogResult.Yes) return;
        }

        var drvOpt = _usbCombo.SelectedItem as DriveOption;
        if (drvOpt == null)
        {
            MessageBox.Show("请先插上 U 盘并点「刷新 U 盘」，然后选择一个目标 U 盘。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var d = drvOpt.Drive;
        var confirm = MessageBox.Show(
            $"即将把启动盘文件写入 U 盘 {d.Letter}:\\（{d.VolumeLabel}，{d.FileSystem}）。\n\n" +
            "U 盘上同名文件会被覆盖，请确认已备份重要数据。\n\n" +
            "⚠ 请确认已经重启进入 BIOS 关闭 Secure Boot（安全启动），否则做好 U 盘也启动不了。\n\n是否继续？",
            "确认写入 U 盘", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;

        _busy = true;
        SetBusyUi(true);
        using var cts = new CancellationTokenSource();
        _cts = cts;
        // 记录取消时处在哪个阶段，用于说明对 U 盘的影响
        string phase = "download";
        try
        {
            await EnsureReleaseAsync(cts.Token);

            phase = "make";
            _progress.Value = 0;
            SetStatus("正在制盘（调用官方 make-usbroot 脚本）…");
            var usbRoot = await _usbMaker.MakeUsbRootAsync(_release, famOpt.Family, _workDir, cts.Token);

            phase = "copy";
            SetStatus("正在复制到 U 盘…");
            await Task.Run(() =>
            {
                _usbMaker.CopyToUsb(usbRoot, d.Letter,
                    new Progress<string>(s => SetStatus(s)), cts.Token);
            }, cts.Token);

            phase = "done";
            _progress.Value = _progress.Maximum;
            SetStatus("全部完成！");
            Log("================ 制作完成 ================");
            MessageBox.Show(
                "启动 U 盘制作完成！\n\n" +
                (UsbMaker.UsesTpcUnlock(famOpt.Family)
                    ? "已自动在 U 盘根目录写入 tx.ini（tpc_unlock = all-off），不需要你手动修改。\n\n"
                    : "") +
                "接下来：\n" +
                "1. 重启电脑，进 BIOS 关闭 Secure Boot（安全启动）；\n" +
                "2. 按启动菜单键（F12/F11/F8/Esc）选择这个 U 盘启动；\n" +
                "3. 看到版本画面后按空格或回车执行解锁；\n" +
                "4. 等它自动回到系统，用 ssdiag 工具验证。\n\n" +
                "详细图文步骤请看「帮助指导」标签页。",
                "制作完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("操作已取消。");
            if (phase == "copy")
            {
                SetStatus("已取消：U 盘只写入了部分文件，启动盘不完整。");
                MessageBox.Show(
                    $"你取消了复制到 U 盘 {d.Letter}:\\ 的操作。\n\n" +
                    "此时 U 盘上只写入了部分文件，这个 U 盘现在不能用来启动开核。\n" +
                    "不会影响 U 盘以外的磁盘，但 U 盘里会残留不完整的启动文件。\n\n" +
                    "怎么处理：重新完整点一次「一键开始制作」即可（同名文件会被覆盖）；\n" +
                    "如果之前 U 盘里有其他旧文件，建议先备份后格式化 U 盘（FAT32）再重新制作。",
                    "已取消（U 盘不完整）", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (phase == "make")
            {
                SetStatus("已取消制盘（U 盘未被写入）。");
                MessageBox.Show(
                    "已取消制盘。\n\n" +
                    "这个阶段只在电脑本地生成启动盘文件（usbroot），还没有往 U 盘里写任何东西，\n" +
                    "所以 U 盘完全不受影响。需要时重新点「一键开始制作」即可。",
                    "已取消（未写入 U 盘）", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                SetStatus("已取消下载（U 盘未被写入）。");
            }
        }
        catch (Exception ex)
        {
            Log("制作失败：" + ex.Message);
            MessageBox.Show(ex.Message, "制作失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false; _cts = null; SetBusyUi(false);
        }
    }

    private void SetBusyUi(bool busy)
    {
        _busy = busy;
        UpdateStepGate();
    }

    /// <summary>
    /// 流程门控：只有第 1 步测试通过且判定为「可解锁」时，才启用下载、U 盘、制盘等后续控件；
    /// 如果测试判定「不能开核 / 不支持」，后面的步骤直接禁用，用户无需继续。
    /// </summary>
    private void UpdateStepGate()
    {
        if (InvokeRequired) { BeginInvoke(new Action(UpdateStepGate)); return; }
        if (_testBtn == null) return;

        bool passed = _testOutcome != null && _testOutcome.CanContinue;

        _detectBtn.Enabled = !_busy;
        _testBtn.Enabled = !_busy;
        _ssdiagUpdateBtn.Enabled = !_busy;
        _cancelBtn.Enabled = _busy;

        _familyCombo.Enabled = !_busy && passed;
        _downloadBtn.Enabled = !_busy && passed;
        _localPkgBtn.Enabled = !_busy && passed;
        _usbCombo.Enabled = !_busy && passed;
        _refreshUsbBtn.Enabled = !_busy && passed;
        _startBtn.Enabled = !_busy && passed;
        _startBtn.BackColor = passed ? Color.FromArgb(39, 174, 96) : Color.FromArgb(150, 160, 155);

        _turingGspBtn.Visible = passed && _isTuringFamily;
        _turingGspBtn.Enabled = !_busy && passed && _isTuringFamily;
    }

    private void SetStatus(string text)
    {
        if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), text); return; }
        _statusLabel.Text = text;
    }

    private void Log(string msg)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(Log), msg); } catch { }
            return;
        }
        AppendLogAnsi($"[{DateTime.Now:HH:mm:ss}] {msg}\r\n");
    }

    /// <summary>
    /// 把可能带 ANSI 颜色序列的文本按 cmd 配色追加到日志框（不加时间戳）。
    /// 用于原样回显 ssdiag 的输出，使颜色与在命令行窗口运行时一致。
    /// 为避免几千次逐段插入卡住界面，这里把整段文本拼成 RTF 一次性插入。
    /// </summary>
    private void AppendLogAnsi(string text)
    {
        if (IsDisposed || string.IsNullOrEmpty(text)) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(AppendLogAnsi), text); } catch { }
            return;
        }
        if (_logBox == null) return;

        // 统一换行符
        text = text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");

        var segments = AnsiColorizer.Parse(text, AnsiColorizer.DefaultForeground);
        if (segments.Count == 0) return;

        var rtf = BuildAnsiRtf(segments, _logFont);
        _logBox.SuspendLayout();
        try
        {
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectedRtf = rtf;
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.ScrollToCaret();
        }
        finally
        {
            _logBox.ResumeLayout();
        }
    }

    /// <summary>把颜色片段拼成一段 RTF（含字体表与颜色表），供 RichTextBox.SelectedRtf 一次性插入。</summary>
    private static string BuildAnsiRtf(List<AnsiSegment> segments, Font font)
    {
        var colors = new List<Color> { AnsiColorizer.DefaultForeground };
        var colorIndex = new Dictionary<int, int> { [AnsiColorizer.DefaultForeground.ToArgb()] = 1 };

        var body = new StringBuilder(segments.Sum(s => s.Text.Length) * 2 + 256);
        foreach (var seg in segments)
        {
            int argb = seg.Color.ToArgb();
            if (!colorIndex.TryGetValue(argb, out var idx))
            {
                idx = colors.Count + 1;
                colors.Add(seg.Color);
                colorIndex[argb] = idx;
            }
            body.Append("\\cf").Append(idx).Append(seg.Bold ? "\\b " : "\\b0 ");
            AppendRtfEscaped(body, seg.Text);
        }

        var sb = new StringBuilder(body.Length + 512);
        sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fnil\fcharset0 ");
        sb.Append(font.Name).Append(";}}");
        sb.Append(@"{\colortbl ;");
        foreach (var c in colors)
            sb.Append("\\red").Append(c.R).Append("\\green").Append(c.G).Append("\\blue").Append(c.B).Append(';');
        sb.Append("}\\f0\\fs").Append((int)Math.Round(font.SizeInPoints * 2)).Append(' ');
        sb.Append(body);
        sb.Append('}');
        return sb.ToString();
    }

    private static void AppendRtfEscaped(StringBuilder sb, string text)
    {
        foreach (char c in text)
        {
            if (c == '\\' || c == '{' || c == '}')
            {
                sb.Append('\\').Append(c);
            }
            else if (c == '\r')
            {
                // \r\n 已归一化，这里跳过 \r，由 \n 生成 \par
            }
            else if (c == '\n')
            {
                sb.Append("\\par ");
            }
            else if (c == '\t')
            {
                sb.Append("\\tab ");
            }
            else if (c < 0x20)
            {
                // 其他控制字符忽略
            }
            else if (c < 0x80)
            {
                sb.Append(c);
            }
            else
            {
                int u = c;
                if (u > 0x7FFF) u -= 0x10000;
                sb.Append("\\u").Append(u).Append('?');
            }
        }
    }

    // ================= 帮助页渲染 =================

    private void RenderHelp()
    {
        if (_helpFamilyCombo.SelectedItem is not FamilyOption opt) return;
        var guide = GuideProvider.BuildAll().FirstOrDefault(g => g.Family == opt.Family);
        if (guide == null) return;

        var html = BuildHelpHtml(guide);
        var htmlPath = Path.Combine(_workDir, $"help-{(int)guide.Family}.html");
        File.WriteAllText(htmlPath, html, new UTF8Encoding(true));
        _helpBrowser.Navigate(new Uri(htmlPath).AbsoluteUri);
    }

    private string BuildHelpHtml(FamilyGuide guide)
    {
        var imgDir = Path.Combine(AppContext.BaseDirectory, "Assets", "images");
        string Img(string file)
        {
            if (string.IsNullOrEmpty(file)) return "";
            var p = Path.Combine(imgDir, file);
            if (!File.Exists(p)) return "";
            return new Uri(p).AbsoluteUri;
        }

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>帮助指导</title><style>");
        sb.Append(@"
body { font-family: 'Microsoft YaHei UI','Microsoft YaHei',sans-serif; margin:0; padding:24px 32px; color:#1a1a2e; background:#f5f7fa; line-height:1.8; }
h1 { font-size:24px; margin:0 0 12px; }
.intro { background:#e8f0fe; border-left:4px solid #4a90d9; padding:12px 16px; border-radius:6px; margin-bottom:24px; font-size:15px; }
.step { background:#fff; border:1px solid #d5dbe6; border-radius:10px; padding:18px 22px; margin-bottom:20px; }
.step h2 { font-size:18px; margin:0 0 10px; color:#1a3a6b; border-bottom:1px solid #eef1f6; padding-bottom:8px; }
.desc { font-size:14px; white-space:normal; }
.warn { background:#fff4e6; border-left:4px solid #f0a040; padding:10px 14px; border-radius:6px; margin-top:12px; font-size:13px; color:#8a5a00; }
.shot { margin-top:14px; text-align:center; }
.shot img { max-width:100%; border:1px solid #d5dbe6; border-radius:8px; }
.cap { font-size:12px; color:#888; margin-top:6px; }
.tech { margin-top:32px; background:#fff; border:1px solid #d5dbe6; border-radius:10px; padding:18px 22px; }
.tech h2 { font-size:18px; margin-top:0; color:#1a3a6b; }
.tech img { max-width:100%; margin-top:10px; border:1px solid #e0e5ee; border-radius:6px; }
.tip { font-size:12px; color:#666; margin-top:8px; }
.tools { background:#fff; border:1px solid #d5dbe6; border-radius:10px; padding:18px 22px; margin-bottom:20px; }
.tools h2 { font-size:18px; margin:0 0 10px; color:#1a3a6b; }
.tools table { width:100%; border-collapse:collapse; font-size:13px; }
.tools th, .tools td { border:1px solid #dfe5ee; padding:7px 9px; text-align:left; vertical-align:top; }
.tools th { background:#eef3fb; color:#1a3a6b; white-space:nowrap; }
.tools td:first-child { white-space:nowrap; font-family:Consolas,monospace; font-size:12px; }
");
        sb.Append("</style></head><body>");

        sb.Append($"<h1>{WebUtility.HtmlEncode(guide.Family.DisplayName())} · 操作指导</h1>");
        sb.Append($"<div class=\"intro\">{EncodeMultiline(guide.Intro)}</div>");
        sb.Append(BuildToolMatrixHtml());

        foreach (var s in guide.Steps)
        {
            sb.Append("<div class=\"step\">");
            sb.Append($"<h2>第 {s.Number} 步：{WebUtility.HtmlEncode(s.Title)}</h2>");
            sb.Append($"<div class=\"desc\">{EncodeMultiline(s.Description)}</div>");
            if (!string.IsNullOrEmpty(s.Warning))
                sb.Append($"<div class=\"warn\">⚠ {EncodeMultiline(s.Warning)}</div>");

            var img = Img(s.ImageFile);
            if (!string.IsNullOrEmpty(img))
            {
                sb.Append($"<div class=\"shot\"><img src=\"{img}\" alt=\"{WebUtility.HtmlEncode(s.Title)}\"/>");
                if (!string.IsNullOrEmpty(s.ImageCaption))
                    sb.Append($"<div class=\"cap\">{WebUtility.HtmlEncode(s.ImageCaption)}</div>");
                sb.Append("</div>");
            }
            sb.Append("</div>");
        }

        // 官方技术背景图
        var techFile = guide.Family switch
        {
            GpuFamily.G16 or GpuFamily.G20 => "sm-turing.svg",
            GpuFamily.G30 => "sm-ampere-ga10x.svg",
            GpuFamily.G40 => "sm-ada.svg",
            _ => "gpc-tpc-matrix.png",
        };
        var tech = Img(techFile);
        var matrix = Img("gpc-tpc-matrix.png");
        if (!string.IsNullOrEmpty(tech) || !string.IsNullOrEmpty(matrix))
        {
            sb.Append("<div class=\"tech\"><h2>技术背景（官方资料）</h2>");
            sb.Append("<div class=\"tip\">下面这些是芯片内部结构示意图，帮助理解「开核 / 解锁」到底改了什么。看不懂不影响操作。</div>");
            if (!string.IsNullOrEmpty(tech))
                sb.Append($"<img src=\"{tech}\" alt=\"芯片结构示意图\"/>");
            if (!string.IsNullOrEmpty(matrix))
                sb.Append($"<img src=\"{matrix}\" alt=\"GPC/TPC 矩阵\"/>");
            sb.Append("</div>");
        }

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string BuildToolMatrixHtml()
    {
        var sb = new StringBuilder();
        sb.Append("<div class=\"tools\"><h2>先分清：官方项目里的工具分别干什么、什么时候用</h2>");
        sb.Append("<div class=\"tip\">nv-uefi-unlocker 仓库里工具很多，普通用户只需要用到前两行；其余是可选辅助或开发用工具。</div>");
        sb.Append("<table><tr><th>工具</th><th>是干什么的</th><th>什么时候用 / 适用代际</th></tr>");
        sb.Append("<tr><td>ssdiag-x86_64-windows-0.9.12.exe</td>");
        sb.Append("<td>Windows 系统内的只读诊断工具：读取显卡家族（IN-SCOPE / OUT-OF-SCOPE）、核心拓扑（能不能开核）、解锁状态（UNLOCKED / NOT_UNLOCKED）；还支持 --reapply 写回算力锁、--ovr-race 复活 40 系 RECONF 核心</td>");
        sb.Append("<td>所有代际通用的第 1 步测试；解锁后验证。本软件已把它内嵌进程序，首次测试时会释放到 %LOCALAPPDATA%\\NvUnlocker\\work\\tools\\ 下运行（主界面第 1 步）。--reapply 不适用于 Turing（只读）；--ovr-race 仅适用于 40 系</td></tr>");
        sb.Append("<tr><td>make-usbroot.ps1</td>");
        sb.Append("<td>制盘脚本：按代际下载并校验 NVIDIA 固件、生成 usbroot 启动文件（调用 assets 生成器）</td>");
        sb.Append("<td>所有代际。参数：GTX 16 系 -Family 16；RTX 20 系（含 TU106 版 GTX 1650、CMP 40HX/50HX）-Family 20；RTX 30 系 -Family 30；RTX 40 系 -Family 40。本软件会自动调用</td></tr>");
        sb.Append("<tr><td>BOOTX64.EFI（loader）</td>");
        sb.Append("<td>U 盘启动后执行的 EFI 解锁程序：在驱动加载前修改显卡寄存器，完成后自动链回系统</td>");
        sb.Append("<td>所有代际；由 make-usbroot 自动放进 usbroot\\EFI\\BOOT\\</td></tr>");
        sb.Append("<tr><td>assets-x86_64-windows.exe</td>");
        sb.Append("<td>固件资产生成器：由 make-usbroot 自动调用，下载/校验固件并生成对应家族的 .bin 载荷</td>");
        sb.Append("<td>普通用户不需要手动运行（本软件制盘时会显式传 -AssetsExe）</td></tr>");
        sb.Append("<tr><td>enable-turing-unlock.ps1</td>");
        sb.Append("<td>把 Turing 显卡的驱动模式切换为 GSP（EnableGpuFirmware=1），这是官方实机验证最多的解锁前置条件</td>");
        sb.Append("<td>仅 GTX 16 系 / RTX 20 系（Turing），可选但推荐；运行后必须完整重启。本软件第 2 步有按钮，脚本在 Assets\\tools</td></tr>");
        sb.Append("<tr><td>disable-rtd3.ps1</td>");
        sb.Append("<td>关闭 NVIDIA 显卡的运行时 D3 省电（EnableRuntimePowerManagement=0），防止混合输出笔记本进系统后掉锁</td>");
        sb.Append("<td>Windows 笔记本解锁后掉锁时可选；脚本在 Assets\\tools</td></tr>");
        sb.Append("<tr><td>make-secureboot-cert.ps1 / pe-sbat</td>");
        sb.Append("<td>Secure Boot 开着时，给 loader 自签证书并补 .sbat 节（路线 A/B）</td>");
        sb.Append("<td>不想关 Secure Boot 时的高级用法，普通用户直接关安全启动更简单</td></tr>");
        sb.Append("<tr><td>diag-unlock.py</td>");
        sb.Append("<td>Linux 下的 ssdiag 等价工具：系统内诊断 / --reapply / --ovr-race</td>");
        sb.Append("<td>仅 Linux；Windows 用 ssdiag</td></tr>");
        sb.Append("<tr><td>falcgen / tools/bench / acpi_patch_gen.py 等</td>");
        sb.Append("<td>研究、生成解锁载荷、基准测试、ACPI 补丁等开发向工具</td>");
        sb.Append("<td>普通用户不需要</td></tr>");
        sb.Append("</table></div>");
        return sb.ToString();
    }

    private static string EncodeMultiline(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return WebUtility.HtmlEncode(text).Replace("\r\n", "\n").Replace("\n", "<br/>");
    }
}
