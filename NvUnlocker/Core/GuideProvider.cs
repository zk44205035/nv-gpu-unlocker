namespace NvUnlocker.Core;

/// <summary>
/// 帮助指导内容提供器。按显卡代际分组，用自然语言编写操作步骤。
/// 图片引用 Assets/images/ 下的文件（官方技术图 + AI 绘制示意图）。
/// 步骤编号在 BuildAll 里统一按顺序重排，新增步骤时不需要手改旧编号。
/// </summary>
public static class GuideProvider
{
    public static List<FamilyGuide> BuildAll()
    {
        var list = new List<FamilyGuide>
        {
            BuildG16(),
            BuildG20(),
            BuildG30(),
            BuildG40(),
        };
        foreach (var g in list)
        {
            for (int i = 0; i < g.Steps.Count; i++) g.Steps[i].Number = i + 1;
        }
        return list;
    }

    private static FamilyGuide BuildG16() => new()
    {
        Family = GpuFamily.G16,
        Intro = "你的显卡是 GTX 16 系（比如 GTX 1650、1660、1660 Super、1660 Ti，以及 CMP 30HX）。这类显卡属于 Turing（图灵）架构：可以解除被屏蔽的算力单元（开核），还能解锁张量算力。下面一步步教你怎么做。",
        Steps = new List<GuideStep>
        {
            CommonStep1_TestSsdiag(),
            CommonStep2_DeviceManager(),
            CommonStep3_SecureBoot(),
            CommonStep4_MakeUsb(),
            CommonStep5_BootMenu(),
            CommonStep6_Run(),
            CommonStep7_Wait(),
            CommonStep8_Verify(),
            CommonStep9_Volatile(),
            FamilyStep10(GpuFamily.G16),
        },
    };

    private static FamilyGuide BuildG20() => new()
    {
        Family = GpuFamily.G20,
        Intro = "你的显卡是 RTX 20 系（比如 RTX 2060、2070、2080、2080 Ti，以及 CMP 40HX、50HX）。这类显卡属于 Turing（图灵）架构：除了能解锁算力，还能找回被屏蔽的运算单元（开核），提升明显。下面一步步教你怎么做。",
        Steps = new List<GuideStep>
        {
            CommonStep1_TestSsdiag(),
            CommonStep2_DeviceManager(),
            CommonStep3_SecureBoot(),
            CommonStep4_MakeUsb(),
            CommonStep5_BootMenu(),
            CommonStep6_Run(),
            CommonStep7_Wait(),
            CommonStep8_Verify(),
            CommonStep9_Volatile(),
            FamilyStep10(GpuFamily.G20),
        },
    };

    private static FamilyGuide BuildG30() => new()
    {
        Family = GpuFamily.G30,
        Intro = "你的显卡是 RTX 30 系（比如 RTX 3060、3070、3080、3090，以及 CMP 90HX）。这类显卡属于 Ampere（安培）架构：被屏蔽的核心在硬件层面封死，不能开核增加核心，但可以解除张量算力的半速限制，AI 和计算类任务提升明显。下面一步步教你怎么做。",
        Steps = new List<GuideStep>
        {
            CommonStep1_TestSsdiag(),
            CommonStep2_DeviceManager(),
            CommonStep3_SecureBoot(),
            CommonStep4_MakeUsb(),
            CommonStep5_BootMenu(),
            CommonStep6_Run(),
            CommonStep7_Wait(),
            CommonStep8_Verify(),
            CommonStep9_Volatile(),
            FamilyStep10(GpuFamily.G30),
        },
    };

    private static FamilyGuide BuildG40() => new()
    {
        Family = GpuFamily.G40,
        Intro = "你的显卡是 RTX 40 系（比如 RTX 4060、4070、4080、4090）。这类显卡属于 Ada（爱达）架构：可以解除张量算力的半速限制；如果测试发现被 RECONF 屏蔽的核心，还能通过系统内的 OVR 步骤把核心开出来。下面一步步教你怎么做。",
        Steps = new List<GuideStep>
        {
            CommonStep1_TestSsdiag(),
            CommonStep2_DeviceManager(),
            CommonStep3_SecureBoot(),
            CommonStep4_MakeUsb(),
            CommonStep5_BootMenu(),
            CommonStep6_Run(),
            CommonStep7_Wait(),
            CommonStep8_Verify(),
            CommonStep9_Volatile(),
            FamilyStep10(GpuFamily.G40),
        },
    };

    // ===== 通用步骤（自然语言，避免术语） =====

    private static GuideStep CommonStep1_TestSsdiag() => new()
    {
        Title = "先测试显卡能不能开核（管理员运行 ssdiag 测试工具）",
        Description =
            "在制作启动盘之前，先让官方测试工具 ssdiag 检查你的显卡——它只读取显卡状态，不会修改显卡，然后告诉我们：这块卡能不能开核。本软件默认内置了 0.9.12 版，不用联网也能测。\n\n" +
            "操作方法：\n" +
            "1. 打开本软件，在最上面的「第 1 步：先测试显卡能不能开核」里，点「开始测试（管理员）」按钮。\n" +
            "   • 如果想用原作者发布的最新测试工具，可以点旁边的「检测更新」：有新版会下载并校验，没有就用目前这个版本。\n" +
            "2. 如果弹出「用户账户控制」窗口（问你是否允许此应用更改设备），点「是」。这个工具必须用管理员权限运行，否则读不到显卡状态。\n" +
            "3. 等几秒到半分钟，软件会把结果显示在按钮右边，并弹窗告诉你结论。\n\n" +
            "怎么看结果：\n" +
            "• 显示「可以开核」：你的显卡有被屏蔽但健康的运算单元，可以继续下面的步骤制作启动盘。\n" +
            "• 显示「有条件可以开核」：显卡是 40 系，核心能开但需要在进入系统后再多做一步 OVR 操作，可以继续。\n" +
            "• 显示「不能开核，但可以解锁算力」：核心加不了（比如 30 系，或者核心本来就没有被屏蔽），但还能解锁张量算力；可以继续制作「算力解锁盘」，如果你只想开核，后面的步骤可以不用做。\n" +
            "• 显示「不能开核，后面的步骤不用做了」：这块卡不在官方支持范围（比如 RTX 50 系、Pascal 及更早的卡），后面的步骤都省了，别白忙。\n\n" +
            "⚠ 重要：火绒等安全软件可能会拦截\n" +
            "这个测试工具运行时会在电脑里临时加载一个叫 pmxdrv.sys 的小驱动来读取显卡状态，火绒的「漏洞驱动拦截」等防护可能会把它拦下来，表现是测试没反应、报错或提示被阻止。\n" +
            "遇到这种情况，处理办法（软件里点「如何加白名单 / 被拦截怎么办？」也会写给你）：\n" +
            "1. 把测试工具所在的文件夹加入火绒的「信任区」：本软件首次测试时会把内置的 ssdiag 释放到 %LOCALAPPDATA%\\NvUnlocker\\work\\tools\\（也可以直接点主界面的「如何加白名单 / 被拦截怎么办？」查看完整路径）；\n" +
            "2. 火绒弹出拦截提示时选择「允许 / 信任」；如果仍被拦，需要在火绒里放行 pmxdrv 驱动的指纹（SHA-1：9E5FCAEA33C9A181C56F7D0E4D9C42F8EDEAD252）；\n" +
            "3. 或者先临时退出火绒（托盘图标右键 → 退出），必要时也暂时关闭 Windows 安全中心的实时保护；测试完成后重新打开即可。\n\n" +
            "如果软件提示「安全启动拦住了测试驱动」，请先按下面的步骤进 BIOS 关闭安全启动，再回来重新测试。",
        ImageFile = "step0-test-ssdiag.svg",
        ImageCaption = "在软件第 1 步点「开始测试」，读到测试结果后再决定要不要继续",
        Warning = "测试工具必须用管理员权限运行；火绒等安全软件可能拦截它，请加白名单或临时退出后再测。测试只读取显卡状态，不会修改显卡，驱动在测试结束时会自动删除。",
    };

    private static GuideStep CommonStep2_DeviceManager() => new()
    {
        Title = "确认你的显卡是哪一代",
        Description =
            "下一步要按显卡代际选择正确的工具方案，所以先确认型号。\n\n" +
            "最简单的办法：在电脑桌面按键盘上的「Win + X」键，在弹出的菜单里点「设备管理器」；" +
            "找到「显示适配器」这一项，点它前面的小三角展开，下面显示的名字就是你的显卡型号。\n\n" +
            "看到「GTX 16xx」一般是 16 系；「RTX 20xx」是 20 系；「RTX 30xx」是 30 系；「RTX 40xx」是 40 系。\n\n" +
            "注意：少数 GTX 1650 用的是 20 系的 TU106 芯片，看起来是 16 系名字，实际要按 20 系方案处理。所以最准的是看第 1 步测试结果——软件会自动根据测试工具读到的芯片家族帮你选好目标代际，以它为准。\n\n" +
            "点主界面的「检测显卡」按钮可以快速查看型号；如果和测试结果不一致，以测试结果为准。",
        ImageFile = "step1-device-manager.svg",
        ImageCaption = "在设备管理器里查看显卡型号",
        Warning = "带「Laptop GPU」字样的是笔记本显卡，同样按上面的代际规则判断。",
    };

    private static GuideStep CommonStep3_SecureBoot() => new()
    {
        Title = "进 BIOS 关掉「安全启动」",
        Description =
            "我们需要关掉一个叫「安全启动」的功能（英文叫 Secure Boot）。它是一道电脑启动时的检查，会拦住我们的解锁工具；另外第 1 步的测试工具如果提示被安全启动拦截，也要先关掉它。\n\n" +
            "操作方法：\n" +
            "1. 重启电脑，在刚开机、屏幕刚亮的时候，不停地按键盘上的「Del」键（有些电脑是「F2」，笔记本常见是「F2」），进入设置界面（通常叫 BIOS 或 UEFI）。\n" +
            "2. 在这个界面里找到「Security」（安全）或「Boot」（启动）选项卡。\n" +
            "3. 找到「Secure Boot」这一项，把它从「Enabled」（开启）改成「Disabled」（关闭）。\n" +
            "4. 按「F10」保存并退出（有的电脑是「F4」）。\n\n" +
            "如果找不到这个选项，说明你的电脑可能本来就没开它，可以直接跳过这一步。\n\n" +
            "⚠ 这一步必须在用 U 盘启动之前完成。本软件主界面「一键开始制作」按钮旁边也用红字提醒了这一点。\n\n" +
            "（高级玩法：如果不想关安全启动，官方还有 make-secureboot-cert + pe-sbat 自签方案，普通用户不建议折腾，关掉最简单。）",
        ImageFile = "step2-secure-boot.svg",
        ImageCaption = "在 BIOS 里找到 Secure Boot 并关闭",
        Warning = "不同品牌电脑的 BIOS 界面长得不一样，选项位置可能不同，但名字基本都叫「Secure Boot」。找不到的话可以上网搜「你的电脑品牌 + 关闭安全启动」。",
    };

    private static GuideStep CommonStep4_MakeUsb() => new()
    {
        Title = "准备 U 盘并制作启动盘",
        Description =
            "你需要一个 U 盘（容量 1GB 以上就够了，会清空里面的文件，请先备份），格式化为 FAT32。\n\n" +
            "1. 把 U 盘插到电脑上。\n" +
            "2. 回到本软件主界面，确认第 2 步的「目标代际」和第 1 步测试结果一致（16 系是 -Family 16，20 系是 -Family 20，30 系是 -Family 30，40 系是 -Family 40）。\n" +
            "3. 点「下载最新版本」获取官方工具包（也可以选「使用本地压缩包」）。\n" +
            "4. 在第 4 步选中你的 U 盘，然后点「一键开始制作」。软件会自动调用官方 make-usbroot.ps1 生成对应代际的启动文件并复制到 U 盘。\n\n" +
            "关于 tx.ini（网上教程说的 TX.ini）：\n" +
            "• 16 系和 20 系开核需要 U 盘根目录的 tx.ini 里写上 tpc_unlock = all-off。软件在制盘时会自动生成或修改这个文件，你不需要手动编辑；如果盘里原本已有 tx.ini，软件会保留其他设置，只把 tpc_unlock 统一改成 all-off（等号两侧空格官方允许随意写）。\n" +
            "• 30 系官方不支持 tpc_unlock 自动模式，40 系也用不到，所以这两种代际软件不会写入这个配置。\n" +
            "• 制作前请先确认已经进 BIOS 关闭 Secure Boot（安全启动），主界面「一键开始制作」按钮旁边也有红色提醒。\n\n" +
            "整个过程不需要你手动敲命令，等它跑完就行。\n\n" +
            "小提示：软件会用官方发布包自带的 assets 生成器去下载对应代际的 NVIDIA 固件，这一步需要联网；如果下载失败，先检查网络再重试。",
        ImageFile = "step3-usb.svg",
        ImageCaption = "把 U 盘插上，软件自动制作启动盘",
        Warning = "U 盘里的文件会被覆盖，请先备份。制作时请确认软件里的目标代际和你的显卡一致（以第 1 步测试结果为准）。",
    };

    private static GuideStep CommonStep5_BootMenu() => new()
    {
        Title = "从 U 盘启动电脑",
        Description =
            "这一步是让电脑不从硬盘启动，而是从刚做好的 U 盘启动。\n\n" +
            "方法一（推荐，一次性启动菜单）：\n" +
            "1. 保持 U 盘插着，重启电脑。\n" +
            "2. 刚开机屏幕刚亮时，不停按「启动菜单」快捷键（常见的是 F12、F11、F8 或 Esc，不同品牌不同）。\n" +
            "3. 会弹出一个列表，用方向键选中你的 U 盘（名字里通常有品牌，比如「SanDisk」「Kingston」），按回车。\n\n" +
            "方法二（改启动顺序）：进 BIOS（按 Del 或 F2），在「Boot」里把 U 盘调到第一位，保存退出。\n\n" +
            "按错了也没关系，重启再来一次即可。",
        ImageFile = "step4-boot-menu.svg",
        ImageCaption = "在一次性启动菜单里选 U 盘",
        Warning = "如果找不到「一次性启动菜单」的快捷键，可以搜「你的电脑品牌 + 启动菜单快捷键」。",
    };

    private static GuideStep CommonStep6_Run() => new()
    {
        Title = "执行解锁",
        Description =
            "从 U 盘启动后，屏幕上会显示一个简单的界面，上面写着版本信息。\n\n" +
            "看到这个界面后，按键盘上的「空格」键或「回车」键，就开始执行解锁了。\n\n" +
            "如果 30 秒内没有按任何键，它会自动放弃并回到系统，你重启再来一次即可。\n\n" +
            "按了之后，显卡可能会暂时黑屏几秒，或者画面卡住不动——这是正常现象，不要慌，也不要断电。\n\n" +
            "解锁完成后，U 盘根目录会生成一个 loader.log 日志文件，记录了这次解锁的过程和结果。",
        ImageFile = "step5-run.svg",
        ImageCaption = "看到版本画面后按空格或回车开始",
        Warning = "执行过程中显卡黑屏、画面冻结都是正常的，耐心等它自己完成。",
    };

    private static GuideStep CommonStep7_Wait() => new()
    {
        Title = "等它自己回到系统",
        Description =
            "解锁完成后，电脑会自动回到你原来的系统（Windows 或 Linux），就像正常开机一样。\n\n" +
            "整个过程中你不需要再操作任何东西，让它自己跑完即可。\n\n" +
            "如果它没有自动回到系统，而是卡住超过几分钟，请：\n" +
            "1. 长按电源键 5 秒以上强制关机；\n" +
            "2. 把 U 盘拔掉；\n" +
            "3. 再按电源键正常开机，电脑会恢复正常。",
        ImageFile = "step6-back.svg",
        ImageCaption = "解锁完成后自动回到系统",
    };

    private static GuideStep CommonStep8_Verify() => new()
    {
        Title = "确认解锁成功",
        Description =
            "回到系统后，确认一下解锁有没有生效。\n\n" +
            "1. 打开本软件，再次点第 1 步的「重新测试（管理员）」。它运行的就是官方的 ssdiag-x86_64-windows-0.9.12.exe。\n" +
            "2. 测试结果里会显示「当前解锁状态」：看到「已解锁（UNLOCKED）」就说明成功了；显示「未解锁（NOT_UNLOCKED）」说明这次没有生效，可以检查 Secure Boot 是否真的关了、启动时是否按了空格/回车、U 盘里的 loader.log 写了什么。\n" +
            "3. 更直观的办法是跑一个 AI 绘图或计算软件，对比解锁前后的速度，通常会明显变快。\n\n" +
            "补充：如果你习惯命令行，测试工具已经被本软件释放到 %LOCALAPPDATA%\\NvUnlocker\\work\\tools\\ssdiag-x86_64-windows-0.9.12.exe，可以管理员身份打开命令提示符运行它查看完整输出。",
        ImageFile = "step7-verify.svg",
        ImageCaption = "用 ssdiag 测试工具检查，看到「已解锁」字样说明成功",
    };

    private static GuideStep CommonStep9_Volatile() => new()
    {
        Title = "重要：断电后需要重做",
        Description =
            "这是最需要记住的一点：\n\n" +
            "解锁是「临时」的，不会写进显卡里。每次电脑完全关机（或断电）后再开机，解锁就失效了，需要从 U 盘重新启动、再执行一次。\n\n" +
            "所以建议把 U 盘一直留着，想要解锁效果的时候就用它启动一次。\n\n" +
            "这也意味着它很安全——不满意、不想要了，直接拔掉 U 盘正常开机，显卡就回到原样，不会有任何残留。",
        ImageFile = "step8-volatile.svg",
        ImageCaption = "断电后效果消失，需要重新从 U 盘启动",
        Warning = "笔记本如果发现「重启后有效、完全关机或睡眠后解锁没了」，多半是混合输出/省电模式让显卡掉电。官方提供了一个可选脚本 disable-rtd3.ps1（本软件 Assets\\tools 目录下），可在管理员 PowerShell 里运行，用法见官方 FAQ。",
    };

    /// <summary>
    /// 各代际专属说明（最后一步）。内容据官方 README 的能力矩阵与工具说明，按代际如实区分。
    /// </summary>
    private static GuideStep FamilyStep10(GpuFamily family) => family switch
    {
        GpuFamily.G16 => new GuideStep
        {
            Title = "GTX 16 系专属说明（用什么工具、能做什么）",
            Description =
                "你的卡属于 GTX 16 系，芯片家族是 tu11x（Turing TU116/TU117），使用的官方工具和注意点：\n\n" +
                "1. 测试工具：ssdiag-x86_64-windows-0.9.12.exe（本软件第 1 步已集成）。测试结果里 family 会显示 tu11x；如果显示的是 tu10x，说明你的 GTX 1650 是 TU106 版（设备 ID 1f0a），要按 20 系方案处理，软件会自动把目标代际切到 RTX 20 系。\n" +
                "2. 制盘工具：make-usbroot.ps1 -Family 16（软件会自动传 -Family 16 和对应的 assets/BOOTX64.EFI）。生成的是 tu11x 家族资产；用 -Family all 或 -Family 20 都覆盖不了它。\n" +
                "3. 能做什么：\n" +
                "   • 开核：tpc_unlock 回收健康但被标成 [OFF] 的运算单元（比如 GTX 1650 14→16 SM，1650 SUPER 20→24 SM）；整 GPC 两段式 gpc_unlock 是候选；\n" +
                "   • 启动盘配置：软件会自动在 U 盘根目录生成/修改 tx.ini，写入 tpc_unlock = all-off，不需要你手动改 TX.ini；\n" +
                "   • 算力：清除 OPT_SM_SPEED_SELECT 相关限制；\n" +
                "   • 支持 ReBAR（Turing XVE pair）。\n" +
                "4. Turing 专属前置（可选但推荐）：官方最充分验证的是 GSP 驱动模式。如果你的测试输出提示 Turing legacy 模式，可以在管理员 PowerShell 运行本软件 Assets\\tools\\enable-turing-unlock.ps1，然后完整「重启」电脑（不是休眠恢复）。2.2.0 起默认的 small-WPR 也接受 legacy 模式，所以不是强制。\n" +
                "5. 解锁后验证：回到 Windows 再跑一次第 1 步的测试，看到 UNLOCKED 即成功。Turing 的 ssdiag 是只读的，不支持 --reapply 写回；掉锁了只能重新从 U 盘启动。",
            Warning = "16 系里的 GTX 1650 多数是 TU116/TU117（走 16 系方案），少数 TU106 版（设备 ID 1f0a）属于 20 系家族。以第 1 步测试结果里的 family 为准，不要只看显卡名字。",
        },
        GpuFamily.G20 => new GuideStep
        {
            Title = "RTX 20 系专属说明（用什么工具、能做什么）",
            Description =
                "你的卡属于 RTX 20 系，芯片家族是 tu10x（Turing TU102/TU104/TU106，含 CMP 40HX/50HX），使用的官方工具和注意点：\n\n" +
                "1. 测试工具：ssdiag-x86_64-windows-0.9.12.exe（本软件第 1 步已集成）。\n" +
                "2. 制盘工具：make-usbroot.ps1 -Family 20（软件自动调用）。20 系默认使用 all-gates 金标（包含 SS0/SS1、Gen3/TPC/PMGR 门与 WPR2）；它和 tpc_unlock 配套，不能改用只写 2 次的 ss 金标。\n" +
                "3. 能做什么：\n" +
                "   • 算力：解除张量半速限制（SS0/SS1，最高约 2 倍）；\n" +
                "   • 开核：tpc_unlock 回收健康 [OFF] 运算单元（2080 Ti 34→36 TPC / 68→72 SM；2060 移动 30→34 SM）；部分 TU106 卡还能 gpc_unlock 整组复活；\n" +
                "   • 启动盘配置：软件会自动在 U 盘根目录生成/修改 tx.ini，写入 tpc_unlock = all-off，不需要你手动改 TX.ini；\n" +
                "   • 支持 ReBAR、Quadro 硬件图形功能（默认开启）。\n" +
                "4. Turing 专属前置（可选但推荐）：如果测试输出提示 Turing legacy 模式，建议先运行本软件 Assets\\tools\\enable-turing-unlock.ps1 并完整重启，切到 GSP 模式后再制作/使用启动盘。\n" +
                "5. 解锁后验证：回到 Windows 再跑一次第 1 步的测试，看到 UNLOCKED 即成功。Turing 的 ssdiag 只读，不支持 --reapply；掉锁了只能重新从 U 盘启动。",
            Warning = "如果你的卡是 CMP 40HX/50HX 矿卡，也属于 20 系 tu10x 家族，走 -Family 20；CMP 矿卡另有更严的算力钳制，具体以官方兼容性文档为准。",
        },
        GpuFamily.G30 => new GuideStep
        {
            Title = "RTX 30 系专属说明（用什么工具、能做什么）",
            Description =
                "你的卡属于 RTX 30 系，芯片家族是 ga102/ga10x（Ampere GA102/GA103/GA104/GA106/GA107，含 CMP 90HX），使用的官方工具和注意点：\n\n" +
                "1. 测试工具：ssdiag-x86_64-windows-0.9.12.exe（本软件第 1 步已集成）。\n" +
                "2. 制盘工具：make-usbroot.ps1 -Family 30（软件自动调用）。\n" +
                "3. 能做什么：\n" +
                "   • 算力：解除张量算力的半速限制（SS0/SS1，最高约 2 倍）；\n" +
                "   • 原生支持 ReBAR；\n" +
                "   • 不能开核：30 系被屏蔽的核心被硬件层封死，官方目前无法回收，tpc_unlock/gpc_unlock 都不适用。\n" +
                "4. 解锁后如果掉锁：Ampere 的 ssdiag 支持 --reapply（在管理员命令行运行 ssdiag-x86_64-windows-0.9.12.exe --reapply），如果解锁门还开着可以不用重启直接写回；门已锁就只能重新从 U 盘启动。\n" +
                "5. 解锁后验证：回到 Windows 再跑一次第 1 步的测试，看到 UNLOCKED 即成功。",
            Warning = "如果有人告诉你 30 系能开核增加 SM，那是假的，官方文档明确写了这一代无法回收核心。本软件对 30 系的测试结论是「不能开核，但可以解锁算力」。",
        },
        GpuFamily.G40 => new GuideStep
        {
            Title = "RTX 40 系专属说明（用什么工具、能做什么）",
            Description =
                "你的卡属于 RTX 40 系，芯片家族是 ad10x（Ada AD102/AD103/AD104/AD107），使用的官方工具和注意点：\n\n" +
                "1. 测试工具：ssdiag-x86_64-windows-0.9.12.exe（本软件第 1 步已集成）。\n" +
                "2. 制盘工具：make-usbroot.ps1 -Family 40（软件自动调用）。40 系不需要 Windows 驱动前置步骤。\n" +
                "3. 能做什么：\n" +
                "   • 算力：解除张量算力半速限制（SS0/SS1，最高约 2 倍，含 FP8）；\n" +
                "   • 原生支持 ReBAR；\n" +
                "   • 开核：只支持 plain RECONF 切口，需要进入 Windows 后再单独运行一次 ssdiag --ovr-race（管理员命令行：%LOCALAPPDATA%\\NvUnlocker\\work\\tools\\ssdiag-x86_64-windows-0.9.12.exe --ovr-race），不是所有 40 系卡都有可回收的核心。tpc_unlock 和整 GPC 开核不适用。\n" +
                "4. 解锁后如果掉锁：Ada 支持 ssdiag --reapply（门仍开着时可免重启写回）。\n" +
                "5. 重要：用 --ovr-race 开核后，不要用设备管理器普通地禁用/启用显卡，否则可能报 Code 43；需要重启设备时按官方说明使用 ssdiag --ovr-race --sync-wpr --select <显卡ID>。",
            Warning = "40 系的 OVR 操作需要在系统内单独运行 ssdiag --ovr-race，只做 U 盘引导可能只完成一半。具体以第 1 步测试结果为准：测试说「没有可回收的 RECONF 核心」就不用做 OVR。",
        },
        _ => new GuideStep
        {
            Title = "补充说明",
            Description = "你的显卡不在已明确支持的 16/20/30/40 系范围内，本工具可能无法为其生成正确的启动盘。建议先查阅官方兼容性文档。",
        },
    };
}
