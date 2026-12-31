# NVIDIA 一键开核工具（nv-uefi-unlocker 图形化封装）

本项目是 [physicsdolphin/nv-uefi-unlocker](https://github.com/physicsdolphin/nv-uefi-unlocker)（原作者仓库）的 Windows 图形界面封装工具。它本身不重写解锁核心，而是把原项目「下载 release → 解压 → 选择显卡代际 → 制盘 → 复制到 U 盘 → 引导说明」的多步手工流程，封装成一次点击完成。

## 下载

- 直接下载：到 [Releases](https://github.com/zk44205035/nv-gpu-unlocker/releases) 下载最新版本（`NvUnlocker-v1.0.0-win-x64.zip`），**解压整个文件夹后**再双击 `NvUnlocker.exe`（`Assets` 文件夹需与 exe 放在一起）。
- 仓库地址：<https://github.com/zk44205035/nv-gpu-unlocker>（仓库名为 `nv-gpu-unlocker`，项目名「一键显卡开核工具」；GitHub 仓库名只允许 ASCII 字母、数字、`-`、`_`、`.`，不支持中文）
- 分支：`main` 为稳定主干，`develop` 为开发分支。

## 功能

- **第 1 步先测能不能开核**：内置官方 `ssdiag-x86_64-windows-0.9.12.exe`（随 exe 一起打包，离线可用），点「开始测试（管理员）」自动以管理员权限运行并解析结果，直接告诉用户「可以开核 / 有条件可以开核 / 不能开核但可解锁算力 / 不能开核，后面的步骤不用做了」；判定不能开核时后续下载、制盘步骤自动禁用
- **ssdiag 检测更新**：第 1 步旁边有「检测更新」按钮，查询原作者仓库（含预发布 release）里最新的 `ssdiag-x86_64-windows-*.exe`；有新版则下载到工作目录并校验（优先用 GitHub 资产 sha256 摘要，其次校验 PE 头），没有就继续用当前版本。测试时自动选用版本号最高的已下载副本，默认仍是内置 0.9.12
- **安全软件拦截处理**：火绒等安全软件拦截测试驱动 `pmxdrv.sys` 时（如 `StartService failed: win32 1450`），弹窗给出加白名单/信任区、放行驱动指纹（SHA-1 / SHA-256 可一键复制）、临时退出杀毒软件三种处理办法
- **自动检测显卡代际**：通过 WMI 识别 16 / 20 / 30 / 40 系 NVIDIA 显卡；测试完成后自动按 ssdiag 读到的芯片家族（tu11x/tu10x/ga10x/ga102/ad10x）校正目标代际
- **自动下载官方 release**：查询原作者仓库 physicsdolphin/nv-uefi-unlocker 的最新 release（含预发布版；同版本号时正式版优先）。当前 16/20 系开核所需的 `tpc_unlock` 只在 v2.3.0-rc 预发布版中提供，所以不再只看 `/releases/latest` 的旧正式版 v2.2.1；每次点击「下载最新版本」都会重新查询，GitHub 直连失败自动切换镜像（ghproxy 类），也支持选择本地已下载的压缩包
- **一键制盘**：调用官方 `make-usbroot.ps1`，强制显式传入 `-AssetsExe` / `-BootEfi`（避免使用过期副本）
- **自动生成/修改 tx.ini**：16/20 系制盘时自动在 `usbroot\tx.ini` 写入 `tpc_unlock = all-off`（官方文档：等号两侧空格随意；只解锁健康的 `[OFF]` TPC，保护 `[DEF]`），保留已有其它配置并去掉重复键，用户无需手动改 TX.ini；30/40 系官方不适用自动模式，不写入
- **安全启动醒目提醒**：「一键开始制作」按钮旁红字提示先重启进 BIOS 关闭 Secure Boot，确认弹窗与帮助指导第 3 步也有详细操作步骤
- **应用图标**：自绘蓝底 GPU 芯片 + 绿色开锁图标（多尺寸 ico，16–256px），已嵌入 exe，窗口左上角与任务栏一致显示
- **Turing 专属辅助**：16 / 20 系测试通过后提供「开启 Turing GSP 模式」按钮，调用官方 `enable-turing-unlock.ps1`（可选，需完整重启）
- **安全写入 U 盘**：只列出可移动盘，系统盘/固定盘硬拦截；写入前二次确认
- **实时日志**：测试与制盘过程的输出实时回显；日志框配色与 Windows cmd 默认控制台一致（黑底 #0C0C0C / 灰白字 #CCCCCC），ssdiag 输出按官方 ANSI 颜色原样着色（亮黄/青色/绿色/红色/橙色 256 色、粗体高亮等）
- **可取消**：测试、下载、制盘、复制 U 盘过程中都可点「取消」。制盘阶段（还没写 U 盘）取消不影响 U 盘；复制到 U 盘阶段取消会让 U 盘只写入部分文件，需重新完整制作一次
- **下载进度条**：下载与解压结束后进度条补满到 100%（修复了异步进度回调晚到导致停在 98%/99% 的问题）
- **内嵌图文帮助**：按显卡代际（16/20/30/40 系）分组，每代 10 步自然语言操作指导；顶部附「官方工具分别干什么、什么时候用」总表；配 AI 绘制的操作示意图 + 官方技术结构图

## 前置要求

### 编译（只需在你自己的电脑上做一次）
- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 运行工具时
- Windows 10/11
- 一个 FAT32 格式的 U 盘（内容会被覆盖，请先备份）
- 目标机器需支持 UEFI 启动，且需要关闭 Secure Boot（工具会提示，但无法代劳）
- 测试第 1 步需要管理员权限；如装有火绒等安全软件，可能需要把测试工具加入信任区或临时退出

## 编译

```powershell
cd NvUnlocker
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

脚本会自动寻找带 SDK 的 dotnet（已实测可直接使用 `D:\dotnet` 下的 .NET 8 SDK，版本 8.0.428）。

产物在 `.\publish\` 目录：`NvUnlocker.exe`（自包含单文件，约 72MB，已内嵌 ssdiag 测试工具）+ `Assets\` 文件夹。**请整体分发 publish 目录**（帮助页图片与 ps1 脚本需要与 exe 同目录）。

## 使用流程

1. 双击 `NvUnlocker.exe`
2. 点第 1 步「开始测试（管理员）」，在 UAC 窗口点「是」；软件会告诉你能不能开核（不能开核则后面的步骤不用做）
3. 确认第 2 步的「目标代际」（会自动按测试结果选好）
4. 点「下载最新版本」获取官方工具包（或「使用本地压缩包…」）
5. 插上 U 盘，点「刷新 U 盘」，选择目标 U 盘
6. 点「一键开始制作」，等它完成（16/20 系会自动写好 `tx.ini` 的 `tpc_unlock = all-off`；制作前先确认已进 BIOS 关闭 Secure Boot，按钮旁有红字提示）
7. 按弹窗提示重启（确认 BIOS 已关 Secure Boot）、从 U 盘启动、按空格执行解锁
8. 回到系统后再点第 1 步「重新测试（管理员）」，看到「已解锁（UNLOCKED）」即成功

详细图文步骤请点软件内的「帮助指导」标签页。

## 目录结构

```
NvUnlocker/
├── NvUnlocker.csproj
├── Program.cs              程序入口（含 WebBrowser 内核设置、提权 worker 入口）
├── MainForm.cs             主窗体（流程页 + 帮助页）
├── build.ps1               一键编译发布脚本
├── Core/
│   ├── GpuFamily.cs        代际枚举
│   ├── GpuDetector.cs      WMI 显卡检测与代际映射
│   ├── ReleaseDownloader.cs GitHub release 下载/镜像兜底/解压
│   ├── UsbDetector.cs      可移动盘枚举
│   ├── UsbMaker.cs         制盘与拷盘（调用官方脚本）
│   ├── SsdiagRunner.cs     ssdiag 集成：内置工具释放、管理员提权运行、输出解析与结论判定
│   ├── GuideModels.cs      帮助指导数据模型
│   └── GuideProvider.cs    帮助指导内容（自然语言步骤）
├── Assets/
│   ├── app.ico             应用图标（同时作为 ApplicationIcon 与内嵌资源）
│   ├── tools/
│   │   ├── ssdiag-x86_64-windows-0.9.12.exe   内嵌进 exe，同时保留在源码中
│   │   ├── enable-turing-unlock.ps1           官方 Turing GSP 脚本
│   │   └── disable-rtd3.ps1                   官方掉锁辅助脚本（帮助中提及）
│   └── images/
│       ├── step0~step8-*.svg  AI 绘制的操作示意图（第 1 步测试 + 后续步骤）
│       └── sm-*.svg / gpc-tpc-matrix.png  官方技术结构图
ParserTests/                解析器与配置离线测试（dotnet run，20 个用例；设 NVUL_NET_TEST=1 额外跑一次联网下载校验）
```

## 风险与边界说明

- 解锁状态**易失**：断电即复原，每次冷启动需要重新从 U 盘执行。
- 本工具不修改 VBIOS、不碰系统 ESP、不新增 NVRAM 启动项。
- Secure Boot 需用户自行在 BIOS 关闭，工具只提示不代劳；Secure Boot 开启时 ssdiag 测试也可能被拦截（win32 577）。
- ssdiag 测试会临时加载官方小驱动 `pmxdrv.sys`，可能被火绒等安全软件的漏洞驱动防护拦截，按软件提示加白名单或临时退出即可。
- 官方 release 的下载源可能变动或国内访问不稳定，已内置镜像兜底与本地包兜底。
- 制盘脚本需要联网下载 NVIDIA 固件并校验，请保持网络畅通。

## 许可

本封装工具遵循原项目（nv-uefi-unlocker）的 GPL-2.0-only 许可。
