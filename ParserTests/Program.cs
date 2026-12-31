using NvUnlocker.Core;

namespace ParserTests;

static class Program
{
    static int _fail;

    static int Main()
    {
        // 1) GTX 1650 (TU116, tu11x)：14/36 SM 活跃、1 个可回收 TPC
        Test("GTX 1650 tu11x 有 1 个可回收 TPC -> 可以开核", () =>
        {
            var o = Eval(TuringGtx1650);
            Eq(UnlockVerdict.CanUnlockCores, o.Verdict);
            Eq(SsdiagFailureKind.None, o.Failure);
            Eq(true, o.CanContinue);
            Eq(GpuFamily.G16, o.Gpus[0].Family);
            Eq(true, o.Headline.Contains("可以开核") && !o.Headline.Contains("不能"));
            Eq(true, o.Detail.Contains("回收") || o.Detail.Contains("个被屏蔽"));
            Eq(true, o.IsUnlocked == false);
        });

        // 2) Turing 满血核心（18/18 TPC）：不能开核，但可以解锁算力
        Test("Turing 满血 -> 不能开核但可解锁算力", () =>
        {
            var o = Eval(TuringFullDie);
            Eq(UnlockVerdict.ComputeOnly, o.Verdict);
            Eq(true, o.CanContinue);
            Eq(true, o.Headline.Contains("不能开核") && o.Headline.Contains("算力"));
        });

        // 3) RTX 3060 (GA106, ga10x)：有 3 个 fuse/OFF 也不能开核
        Test("RTX 3060 ga10x -> 不能开核，可解锁算力", () =>
        {
            var o = Eval(AmpereGa106);
            Eq(UnlockVerdict.ComputeOnly, o.Verdict);
            Eq(GpuFamily.G30, o.Gpus[0].Family);
            Eq(true, o.CanContinue);
        });

        // 4) RTX 40 系带 RECONF 切口 -> 有条件开核
        Test("Ada 有 RECONF 切口 -> 有条件可以开核", () =>
        {
            var o = Eval(AdaReconf);
            Eq(UnlockVerdict.AdaOvr, o.Verdict);
            Eq(GpuFamily.G40, o.Gpus[0].Family);
            Eq(true, o.CanContinue);
            Eq(true, o.Headline.Contains("有条件"));
        });

        // 5) RTX 5090 不在支持范围 -> 不能开核，后面的步骤不用做了
        Test("OUT-OF-SCOPE 显卡 -> 不能开核，不能继续", () =>
        {
            var o = Eval(OutOfScope5090);
            Eq(UnlockVerdict.CannotUnlock, o.Verdict);
            Eq(false, o.CanContinue);
            Eq(true, o.Headline.Contains("不能开核"));
            Eq(GpuFamily.Unknown, o.Gpus[0].Family);
        });

        // 6) 被安全软件拦截（无输出） -> 提示加白名单
        Test("被火绒拦截（空输出）-> 提示加白名单，不能继续", () =>
        {
            var o = Eval("", exitCode: 1);
            Eq(SsdiagFailureKind.BlockedBySecuritySoftware, o.Failure);
            Eq(UnlockVerdict.Unknown, o.Verdict);
            Eq(false, o.CanContinue);
            Eq(true, o.Detail.Contains("火绒") && o.Detail.Contains("白名单"));
            Eq(true, o.Headline.Contains("未完成"));
        });

        // 7) StartService win32 1450 -> 同样按安全软件拦截处理
        Test("StartService win32 1450 -> 安全软件拦截", () =>
        {
            var o = Eval("transport: pmxdrv\nStartService failed: win32 1450 (blocked)\n", exitCode: 2);
            Eq(SsdiagFailureKind.BlockedBySecuritySoftware, o.Failure);
            Eq(false, o.CanContinue);
        });

        // 8) 安全启动拦截 win32 577
        Test("win32 577 (Secure Boot) -> SecureBootBlocked", () =>
        {
            var o = Eval("transport: pmxdrv\nStartService failed: win32 577 (ERROR_INVALID_IMAGE_HASH)\n", exitCode: 2);
            Eq(SsdiagFailureKind.SecureBootBlocked, o.Failure);
            Eq(false, o.CanContinue);
            Eq(true, o.Detail.Contains("安全启动"));
        });

        // 9) 非管理员（OpenSCManager win32 5）
        Test("OpenSCManager win32 5 -> 未提权", () =>
        {
            var o = Eval("OpenSCManager failed (admin required): win32 5\n", exitCode: 2);
            Eq(SsdiagFailureKind.NotElevated, o.Failure);
            Eq(false, o.CanContinue);
        });

        // 10) 取消 UAC
        Test("取消 UAC (1223) -> UserCancelledUac", () =>
        {
            var run = new SsdiagRun { Launched = false, LaunchErrorCode = 1223, LaunchError = "cancelled" };
            var o = SsdiagVerdictParser.Evaluate(run);
            Eq(SsdiagFailureKind.UserCancelledUac, o.Failure);
            Eq(false, o.CanContinue);
            Eq(true, o.Detail.Contains("管理员"));
        });

        // 11) 只有 inventory（没有扫描段落）-> 不能误判为“可以开核”
        Test("只有 inventory 无拓扑数据 -> 未知，不能继续", () =>
        {
            var o = Eval(InventoryOnly);
            Eq(UnlockVerdict.Unknown, o.Verdict);
            Eq(false, o.CanContinue);
            Eq(GpuFamily.G16, o.Gpus[0].Family);
        });

        // 12) 多卡：G30 + G40 各一张 -> 取最好结论（AdaOvr）
        Test("多卡（3060 + 4070）各自解析", () =>
        {
            var o = Eval(MultiGpu);
            Eq(2, o.Gpus.Count);
            Eq(UnlockVerdict.AdaOvr, o.Verdict);
            Eq(true, o.CanContinue);
            Eq(GpuFamily.G30, o.Gpus[0].Family);
            Eq(GpuFamily.G40, o.Gpus[1].Family);
        });

        // 13) 已解锁状态 VERDICT UNLOCKED
        Test("VERDICT UNLOCKED -> IsUnlocked=true", () =>
        {
            var o = Eval(TuringGtx1650.Replace("VERDICT [turing]: NOT_UNLOCKED", "VERDICT [turing]: UNLOCKED (override values live)"));
            Eq(true, o.IsUnlocked == true);
            Eq(true, o.Detail.Contains("已解锁"));
        });

        // 14) Turing legacy 提示与 GTX 16 实验性提示
        Test("Turing legacy / GTX16 实验性提示出现", () =>
        {
            var o = Eval(TuringGtx1650);
            Eq(true, o.Detail.Contains("legacy"));
            Eq(true, o.Detail.Contains("实验性"));
        });

        // 15) ANSI 颜色解析：与 cmd 默认控制台配色一致
        Test("ANSI 解析：ssdiag 的亮黄/橙/粗青/红与默认灰", () =>
        {
            var segs = AnsiColorizer.Parse("a\x1b[93mb\x1b[38;5;208mc\x1b[1;36md\x1b[91me\x1b[0mf");
            Eq(6, segs.Count);
            Eq("a", segs[0].Text);
            Eq(AnsiColorizer.DefaultForeground.ToArgb(), segs[0].Color.ToArgb());
            Eq("b", segs[1].Text);
            Eq(System.Drawing.Color.FromArgb(249, 241, 165).ToArgb(), segs[1].Color.ToArgb());
            Eq(System.Drawing.Color.FromArgb(255, 135, 0).ToArgb(), segs[2].Color.ToArgb());
            Eq(System.Drawing.Color.FromArgb(97, 214, 214).ToArgb(), segs[3].Color.ToArgb());
            Eq(true, segs[3].Bold);
            Eq(System.Drawing.Color.FromArgb(231, 72, 86).ToArgb(), segs[4].Color.ToArgb());
            Eq("f", segs[5].Text);
            Eq(false, segs[5].Bold);
        });

        // 16) 纯文本 / 同色合并
        Test("ANSI 解析：无转义原样返回、相邻同色合并", () =>
        {
            var plain = AnsiColorizer.Parse("hello");
            Eq(1, plain.Count);
            Eq("hello", plain[0].Text);
            var merged = AnsiColorizer.Parse("\x1b[33m0x\x1b[33m1f99\x1b[0m");
            Eq(1, merged.Count);
            Eq("0x1f99", merged[0].Text);
            // 普通黄 33 在 cmd 中为暗黄 #C19C00
            Eq(System.Drawing.Color.FromArgb(193, 156, 0).ToArgb(), merged[0].Color.ToArgb());
        });

        // 17) tx.ini 自动写入（16/20 系）
        Test("tx.ini：16 系自动生成 tpc_unlock = all-off，UTF-8 无 BOM", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "nvul-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var maker = new UsbMaker(_ => { });
                maker.ApplyTxIniConfig(dir, GpuFamily.G16);
                var bytes = File.ReadAllBytes(Path.Combine(dir, "tx.ini"));
                Eq(false, bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)));
                var text = File.ReadAllText(Path.Combine(dir, "tx.ini"));
                Eq(true, text.Contains("tpc_unlock = all-off"));
                Eq(1, CountTpcUnlockLines(text));
                // 重复执行保持幂等
                maker.ApplyTxIniConfig(dir, GpuFamily.G20);
                Eq(1, CountTpcUnlockLines(File.ReadAllText(Path.Combine(dir, "tx.ini"))));
            }
            finally { Directory.Delete(dir, true); }
        });

        // 18) 已有 tx.ini 保留其它键与注释、去重并改值
        Test("tx.ini：保留其它配置、仅规范 tpc_unlock 并去重", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "nvul-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "tx.ini"),
                    "# my comment\r\noutput = quiet\r\ntpc_unlock = all-off-def\r\ntpc_unlock = GPC1.TPC4\r\n");
                var maker = new UsbMaker(_ => { });
                maker.ApplyTxIniConfig(dir, GpuFamily.G20);
                var lines = File.ReadAllLines(Path.Combine(dir, "tx.ini"));
                Eq(true, lines.Any(l => l.Trim() == "# my comment"));
                Eq(true, lines.Any(l => l.Trim() == "output = quiet"));
                Eq(1, lines.Count(l => l.Trim().StartsWith("tpc_unlock")));
                Eq(true, lines.Any(l => l.Trim() == "tpc_unlock = all-off"));
            }
            finally { Directory.Delete(dir, true); }
        });

        // 19) 30/40 系不写 tpc_unlock
        Test("tx.ini：30/40 系不写 tpc_unlock", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "nvul-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var maker = new UsbMaker(_ => { });
                maker.ApplyTxIniConfig(dir, GpuFamily.G30);
                maker.ApplyTxIniConfig(dir, GpuFamily.G40);
                Eq(false, File.Exists(Path.Combine(dir, "tx.ini")));
                Eq(false, UsbMaker.UsesTpcUnlock(GpuFamily.G30));
                Eq(false, UsbMaker.UsesTpcUnlock(GpuFamily.G40));
                Eq(true, UsbMaker.UsesTpcUnlock(GpuFamily.G16));
                Eq(true, UsbMaker.UsesTpcUnlock(GpuFamily.G20));
            }
            finally { Directory.Delete(dir, true); }
        });

        // 20) release tag 比较（含预发布版）
        Test("release 版本比较：rc7 > rc6 > 2.2.1，正式版高于同号 rc", () =>
        {
            Eq(true, ReleaseDownloader.CompareTags("v2.3.0-rc7", "v2.3.0-rc6") > 0);
            Eq(true, ReleaseDownloader.CompareTags("v2.3.0-rc6", "v2.2.1") > 0);
            Eq(true, ReleaseDownloader.CompareTags("v2.3.0", "v2.3.0-rc7") > 0);
            Eq(true, ReleaseDownloader.CompareTags("v2.3.0-rc10", "v2.3.0-rc7") > 0);
            Eq(0, ReleaseDownloader.CompareTags("v2.2.1", "2.2.1"));
            Eq(true, ReleaseDownloader.CompareTags("v2.2.2", "v2.2.1") > 0);
            Eq(true, ReleaseDownloader.CompareTags("v2.10.0", "v2.9.9") > 0);
        });

        if (Environment.GetEnvironmentVariable("NVUL_NET_TEST") == "1")
        {
            Test("联网：解析最新 release 并下载解压、定位关键文件", () =>
            {
                var logs = new List<string>();
                var dl = new NvUnlocker.Core.ReleaseDownloader(s => logs.Add(s));
                var url = dl.ResolveLatestAssetUrlAsync(CancellationToken.None).GetAwaiter().GetResult();
                Eq(true, url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
                Eq(true, dl.LatestTag.StartsWith("v2.3.", StringComparison.OrdinalIgnoreCase));
                var dest = Path.Combine(Path.GetTempPath(), "nvul-net-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var res = dl.DownloadAndExtractAsync(url, dest, null, CancellationToken.None).GetAwaiter().GetResult();
                    Eq(true, File.Exists(res.MakeUsbRootPath));
                    Eq(true, File.Exists(res.LoaderEfiPath));
                    Eq(true, File.Exists(res.AssetsExePath));
                    Eq(dl.LatestTag, res.Version);
                    Console.WriteLine($"      -> 最新工具包 {dl.LatestTag}: {res.MakeUsbRootPath}");
                }
                finally { if (Directory.Exists(dest)) Directory.Delete(dest, true); }
            });
        }

        Console.WriteLine(_fail == 0 ? "\nALL TESTS PASSED" : $"\n{_fail} TEST(S) FAILED");
        return _fail == 0 ? 0 : 1;
    }

    static SsdiagTestOutcome Eval(string output, int exitCode = 0)
    {
        var run = new SsdiagRun
        {
            ExePath = "ssdiag.exe",
            Launched = true,
            Elevated = true,
            ExitCode = exitCode,
            Output = output,
        };
        return SsdiagVerdictParser.Evaluate(run);
    }

    static int CountTpcUnlockLines(string text) =>
        text.Split('\n').Count(l =>
        {
            var t = l.Trim();
            if (t.StartsWith("#") || t.StartsWith(";")) return false;
            var key = t.Contains('=') ? t.Substring(0, t.IndexOf('=')).Trim() : t;
            return string.Equals(key, "tpc_unlock", StringComparison.OrdinalIgnoreCase);
        });

    static void Test(string name, Action body)
    {
        try
        {
            body();
            Console.WriteLine("PASS  " + name);
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("FAIL  " + name + "  :: " + ex.Message);
        }
    }

    static void Eq<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"expected [{expected}] but got [{actual}]");
    }

    // ==== 以下样本按 ssdiag 0.9.12 源码（tools/ssdiag/main.rs）的打印格式构造 ====

    const string TuringGtx1650 = """
===== ssdiag inventory v0.9.12 (read-only; no admin, no driver) =====
GPU 1: NVIDIA GeForce GTX 1650
GPU 1 PCI: 10de:1f99 SUBSYS 19451D72 BDF 01:00.0
GPU 1 family: tu11x (Turing TU116/117) - IN-SCOPE (unlock transaction family)
ADVISORY: Turing adapter in LEGACY driver mode - the big-WPR geometry historically TDRs here (Code 43 / watchdog storm); run tools/windows/enable-turing-unlock.ps1 and fully RESTART first
ADVISORY: GTX 16 / tu11x card - build the stick with the tu11x asset family (make-usbroot -Family 16); GTX 16 is the die-keyed experimental route (issue #151) and no unlock method accepted by the system driver has been found yet (FAQ: Turing)
transport: pmxdrv
===== GPU 1/1: pci:0000:01:00.0 =====
ranges:
  0x90000000-0x90ffffff (16 MiB)
--- turing one-shot pipeline check (read-only) ---
  [PASS] SS: FEAT_PLM=0xffffffff SS0=0x88888888 SS1=0x88888888 READOUT=0x00000000
  [PASS] PLM gates (8/8 OPEN, 0 UNREADABLE, 0 CLOSED):
  TPC die: TU116 (PMC_BOOT_0=0x94000000 die=0x166; 3x6 = 18 TPC / 36 SM full die)
  [PASS] TPC reverse shadow: active_tpcs=7 active_sms=14 (EN_SW_OVERRIDE=0x00000001; TU116 full-die baseline 36 SM)
        GPC   STATUS      OPT         CTRL        DEFECTIVE   DISABLE_CP
      GPC0  0x00000000  0x00000000  0x00000000  0x00000000  0x00000000
      GPC1  0x0000003f  0x00000000  0x00000000  0x00000000  0x00000000
  GPC0  [ ON] [ ON] [ ON] [ ON] [ ON] [ ON]  6 TPC / 12 SM
  GPC1  [ ON] [OFF] [OFF] [OFF] [OFF] [OFF]  1 TPC / 2 SM
  GPC2  [OFF] [OFF] [OFF] [OFF] [OFF] [OFF]  0 TPC / 0 SM (GPC disabled)
  total: 7/18 TPC active = 14/36 SM (TU116: 3x6; 1 TPC = 2 SM)
  cuts: 1 fuse/OFF (yellow), 0 RECONF (orange), 0 protected defect DEF, 10 TPC in GPC-disabled rows
VERDICT [turing]: NOT_UNLOCKED
""";

    const string TuringFullDie = """
GPU 1: NVIDIA GeForce GTX 1650
GPU 1 family: tu11x (Turing TU116/117) - IN-SCOPE (unlock transaction family)
transport: pmxdrv
--- turing one-shot pipeline check (read-only) ---
  TPC die: TU116 (PMC_BOOT_0=0x94000000 die=0x166; 3x6 = 18 TPC / 36 SM full die)
  [PASS] TPC reverse shadow: active_tpcs=18 active_sms=36 (EN_SW_OVERRIDE=0x00000001; TU116 full-die baseline 36 SM)
  total: 18/18 TPC active = 36/36 SM (TU116: 3x6; 1 TPC = 2 SM)
  cuts: 0 fuse/OFF (yellow), 0 RECONF (orange), 0 protected defect DEF
VERDICT [turing]: UNLOCKED (override values live)
""";

    const string AmpereGa106 = """
GPU 1: NVIDIA GeForce RTX 3060
GPU 1 family: ga10x (Ampere GA103/104/106/107) - IN-SCOPE (unlock transaction family)
transport: pmxdrv
--- ampere/ada/hopper one-shot GPC/TPC check (read-only) ---
  [PASS] SS: FEAT_PLM=0xffffffff SS0=0x88888888 SS1=0x88888888 READOUT_1=0x00000000
--- tpc (per-GPC floorsweep; die-aware; STATUS bit n = TPC n of that GPC fused OFF; read-only) ---
  TPC die: GA106 (PMC_BOOT_0=0x96200000 die=0x162; 3x6 = 18 TPC / 36 SM full die)
  verdict: 15/18 TPC active = 30/36 SM; 3 fuse/OFF, 0 RECONF, 0 DEF (protected)
  candidate note: 3 TPC(s) are STATUS-off with no DEF/CP marker (3 fuse/OFF yellow, 0 RECONF orange) - surface candidates for an OPT/OVR experiment (read-only scan; DEFECT=0 is not a defect-free certificate, write path out of scope)
  total: 15/18 TPC active = 30/36 SM (GA106: 3x6; 1 TPC = 2 SM)
  cuts: 3 fuse/OFF (yellow), 0 RECONF (orange), 0 protected defect DEF
  [PASS] TPC scan: active=15/18 TPC = 30/36 SM (GA106; 3x6)
  experimentability: 3 OFF candidate(s) [3 fuse/OFF yellow, 0 RECONF orange], 0 DEF protected, 0 TPC in GPC-disabled rows, 0 DEF/CP-unmapped
VERDICT [ampere]: NOT_UNLOCKED
""";

    const string AdaReconf = """
GPU 1: NVIDIA GeForce RTX 4070
GPU 1 family: ad10x (Ada) - IN-SCOPE (unlock transaction family)
transport: pmxdrv
--- ampere/ada/hopper one-shot GPC/TPC check (read-only) ---
  [PASS] SS: FEAT_PLM=0xffffffff SS0=0x88888888 SS1=0x88888888 READOUT_1=0x00000000
--- tpc (per-GPC floorsweep; die-aware; STATUS bit n = TPC n of that GPC fused OFF; read-only) ---
  TPC die: AD104 (PMC_BOOT_0=0x93200000 die=0x132; 7x6 = 42 TPC / 84 SM full die)
  verdict: 34/42 TPC active = 68/84 SM; 4 RECONF, 0 DEF (protected)
  candidate note: 4 TPC(s) are STATUS-off with no DEF/CP marker (0 fuse/OFF yellow, 4 RECONF orange) - surface candidates for an OPT/OVR experiment (read-only scan; DEFECT=0 is not a defect-free certificate, write path out of scope)
  total: 34/42 TPC active = 68/84 SM (AD104: 7x6; 1 TPC = 2 SM)
  cuts: 0 fuse/OFF (yellow), 4 RECONF (orange), 0 protected defect DEF
  experimentability: 4 OFF candidate(s) [0 fuse/OFF yellow, 4 RECONF orange], 0 DEF protected, 0 TPC in GPC-disabled rows, 0 DEF/CP-unmapped
VERDICT [ada]: NOT_UNLOCKED
""";

    const string OutOfScope5090 = """
GPU 1: NVIDIA GeForce RTX 5090
GPU 1 PCI: 10de:2b85 SUBSYS 17B51B4D BDF 01:00.0
GPU 1 family: outside the tu10x/ga10x/ad10x families - OUT-OF-SCOPE
transport: pmxdrv
===== GPU 1/1: pci:0000:01:00.0 =====
  TPC die: GB202 (PMC_BOOT_0=0x9b000000 die=0x1b0; 8x6 = 48 TPC / 96 SM full die)
  verdict: 48/48 TPC active = 96/96 SM; no TPC cut
NOT_UNLOCKED
""";

    const string InventoryOnly = """
===== ssdiag inventory v0.9.12 (read-only; no admin, no driver) =====
GPU 1: NVIDIA GeForce GTX 1650
GPU 1 PCI: 10de:1f99 SUBSYS 19451D72 BDF 01:00.0
GPU 1 family: tu11x (Turing TU116/117) - IN-SCOPE (unlock transaction family)
PLATFORM: Secure Boot                 = ON
ADVISORY: Turing adapter in LEGACY driver mode - run tools/windows/enable-turing-unlock.ps1
""";

    const string MultiGpu = """
GPU 1: NVIDIA GeForce RTX 3060
GPU 1 family: ga10x (Ampere GA103/104/106/107) - IN-SCOPE (unlock transaction family)
GPU 2: NVIDIA GeForce RTX 4070
GPU 2 family: ad10x (Ada) - IN-SCOPE (unlock transaction family)
transport: pmxdrv
===== GPU 1/2: pci:0000:01:00.0 =====
--- ampere/ada/hopper one-shot GPC/TPC check (read-only) ---
  [PASS] SS: FEAT_PLM=0xffffffff SS0=0x88888888 SS1=0x88888888 READOUT_1=0x00000000
  TPC die: GA106 (PMC_BOOT_0=0x96200000 die=0x162; 3x6 = 18 TPC / 36 SM full die)
  verdict: 15/18 TPC active = 30/36 SM; 3 fuse/OFF, 0 RECONF, 0 DEF (protected)
  total: 15/18 TPC active = 30/36 SM (GA106: 3x6; 1 TPC = 2 SM)
  cuts: 3 fuse/OFF (yellow), 0 RECONF (orange), 0 protected defect DEF
  experimentability: 3 OFF candidate(s) [3 fuse/OFF yellow, 0 RECONF orange], 0 DEF protected, 0 TPC in GPC-disabled rows, 0 DEF/CP-unmapped
VERDICT [ampere]: NOT_UNLOCKED

===== GPU 2/2: pci:0000:02:00.0 =====
--- ampere/ada/hopper one-shot GPC/TPC check (read-only) ---
  [PASS] SS: FEAT_PLM=0xffffffff SS0=0x88888888 SS1=0x88888888 READOUT_1=0x00000000
  TPC die: AD104 (PMC_BOOT_0=0x93200000 die=0x132; 7x6 = 42 TPC / 84 SM full die)
  verdict: 38/42 TPC active = 76/84 SM; 0 fuse/OFF, 4 RECONF, 0 DEF (protected)
  total: 38/42 TPC active = 76/84 SM (AD104: 7x6; 1 TPC = 2 SM)
  cuts: 0 fuse/OFF (yellow), 4 RECONF (orange), 0 protected defect DEF
  experimentability: 4 OFF candidate(s) [0 fuse/OFF yellow, 4 RECONF orange], 0 DEF protected, 0 TPC in GPC-disabled rows, 0 DEF/CP-unmapped
VERDICT [ada]: NOT_UNLOCKED
""";
}
