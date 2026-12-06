> 历史文档 / Archived documentation: 以下内容保留当时开发与验收记录，不代表 v1.0 整合包的当前状态。原 `docs/` 和 `tests/` 目录未随当前源码快照提交，因此历史链接可能无法打开。请以[当前项目主页](README.md)为准。 / These notes describe an earlier development snapshot; historical documentation and test directories are not included in the current repository. See the [current project page](README.md).

# 龙腾世纪：起源 中文模组管理器 + 新手整合包

Windows 10/11 x64、Steam 终极版（App ID 47810）的本地模组管理器（WinForms / .NET 9），附带一个面向新手的整合包定义。
界面支持简体中文 / English。

## 这一版能做什么

- **新手整合包**：必装（DAFix、Dain 修复集核心与错误修复、觉醒修复 6 项）/ 推荐 / 可选三类组件；
  3DM 中英双语、3DM 双语 + 混合字体；装前逐文件预览，装后可一键撤销。
- **新电脑适配**：DAFix 自动识别；安装时可把游戏设为“窗口模式 + 屏幕分辨率”，避免首次启动白屏；「游戏画面设置」可随时调整。
- **4GB 内存补丁**：Steam 加密主程序的已验证替换流程，先备份、可恢复。
- **官方 DLC 一键登记**：文档目录被清空后补回 AddIns.xml / offers.xml 的官方条目。
- **冲突处理**：整合包内已知冲突预先决定；选定版本后落选的旧副本在同一事务中移出（可撤销）。
- **导入自己的模组**：DAZIP / ZIP / 7z / RAR / .override / 文件夹；格式检查、DLC 依赖提示。
- **安全**：覆盖前备份、原子替换、事务日志、崩溃恢复、撤销；只在本机处理。

## 目录

```text
src/DaoModManager.Core   核心：识别、计划、事务、整合包、语言、4GB、DLC 登记
src/DaoModManager.App    WinForms 界面
src/DaoModManager.Cli    命令行（测试与自动化）
tests/                   验收测试、界面截图工具、测试样本
scripts/                 构建与测试脚本
starter/                 新手整合包定义（pack.json、中英使用说明、授权清单）与打包/测试脚本
docs/                    设计、验收、打包说明、更新日志、界面截图
third_party/7zip         7-Zip 25.01（解 7z/RAR 用）
```

## 构建与测试

- 全部测试：`scripts/test.ps1 -Configuration Release`（需要 .NET 9 SDK）
- 测试 + 中英文界面截图：`scripts/run_build_and_tests_with_ui.cmd`
- 整合包的编译、隔离安装测试和打包：见 [docs/RELEASE_PACKING.md](docs/RELEASE_PACKING.md)

模组原包、第三方工具和游戏文件不在仓库里，打包前需要按 `docs/RELEASE_PACKING.md` 放回。

## 文档

- 玩家使用说明：[starter/DAO_Starter_0.2.0/使用说明.txt](starter/DAO_Starter_0.2.0/使用说明.txt) ·
  [User Guide.txt](starter/DAO_Starter_0.2.0/User%20Guide.txt)
- 整合包更新日志：[docs/STARTER_PACK_LOG.md](docs/STARTER_PACK_LOG.md)
- 审查记录：[docs/review/](docs/review/)
- 模组作者与来源：[starter/DAO_Starter_0.2.0/LICENSES/](starter/DAO_Starter_0.2.0/LICENSES/)

---

以下为 1.1.0 版本的原始说明（部分内容已由上面的新版本更新）。

# 龙腾世纪：起源 中文模组管理器 1.1.0

面向 Windows 10/11 x64、Steam 终极版（App ID 47810）的本地桌面管理器。1.1.0 在 1.0.3 权限边界之上重构界面，并加入中英切换、中文名称表和 FtG/高亮辅助入口，覆盖本篇与《觉醒》：

- 4 个主导航：首页 / 模组 / 整合包 / 历史与设置；安装预览从流程中打开，不再是独立导航。
- 首页按真实状态给唯一主操作：未安装→Steam；首次缺用户目录→启动一次游戏；有整合包→配置；有冲突/恢复→先处理。
- 模组页一行为一个 UID 概览，官方内容单列且标注 Steam 管理；详情含中文名、原作者名、UID、战役注册和进游戏怎么用。
- 整合包页按“检查游戏→选择语言和模组→预览→安装”组织，默认保留现有语言，缺包逐项补齐。
- 统一字符串资源支持简体中文/English，即时重建界面并持久化；游戏语言与界面语言完全独立。
- 独立带版本名称表：中文界面优先确认中文名，English 界面优先作者原名；搜索中文/英文/UID/文件名；本地别名持久且不进入安装身份。
- 1.1.0 的 FtG 辅助：预览提供“保留现有字号”/“推荐双语字号（NPC 24 / 玩家 20）”；没有真实 FtG 2.1 Config 适配时只打开玩家确认的配置器或给手动指引。
- 安装完成页提供“调整游戏字号”“设置自动高亮/自动前进”“DAFix 无边框/HUD”和启动入口；不自动运行分享包内程序。
- 继续保留：

- 自动识别 Steam 游戏库与 Documents（含 OneDrive 重定向），多个有效目录时手动确认；
- 只读盘点 DAZIP、旧式 `.override`、ZIP、7z、RAR、已解压文件夹和现有 AddIn；
- 按 `(UID, ExtendedModuleUID)` 复合键处理 AddIn，保留未知节点、属性、注释和官方 DLC；
- 预览新增、覆盖、移除、同名异内容冲突和“读取优先级未知”；
- 覆盖前逐文件备份，同卷原子替换，追加式 WAL、崩溃恢复、撤销；
- 清单版／离线版整合包，接收端按自己的 GAME/USER 重新生成相对路径计划；
- 语言单选与保护：保留当前、英文、天邈手动引导、3DM 双语、3DM＋本机生成混合字体；
- 完整 3DM 结构：Language 4 TLK + GFX、DLC 22 TLK，共 26 TLK；混合字体只替换指定 GFX；
- 拥有权/历史/恢复绑定实际 GAME+USER 根，支持同一数据根多配置；
- 撤销恢复事务前拥有权；显式空选择不产生写操作；冲突选择按接收者优先；
- 来源库、选装与冲突选择重启恢复；逐源许可证/来源记录，离线包只内置授权源；
- DAFix 检测与显式同意后的专用事务；可选高亮工具哈希门禁和 Steam 普通入口启动；
- 默认关闭、独立于普通安装的 4GB/LAA 高级事务（无 LAA-F 实机证据时仅指引）；
- 1.0.3 权限边界补丁：通用 `apply`/CLI 不能伪造撤销或 4GB 计划；撤销只能由已提交本机事务生成并逐操作做互逆校验；4GB 只能走专用 `ApplyLaa` 入口。
- 1.0.2 补丁：LAA 在最终写入层再次核对 Steam 证据/LAA 字节差；撤销提交后中断可恢复拥有权；应用后导出保留冲突选择。

> 当前交付以附件合成样本完成自动验收。真实游戏内的菜单、字幕、《觉醒》和 DLC 行为仍需游戏拥有者完成 `V07` / `M4` 实机项；LAA 真实启动为 `LAA-F`；FtG 配置器/字号和自动高亮仍需实机确认。详见 [docs/ACCEPTANCE_RESULTS.md](docs/ACCEPTANCE_RESULTS.md)、[docs/UI_I18N_AND_FTG.md](docs/UI_I18N_AND_FTG.md)、[docs/REWORK_MAPPING.md](docs/REWORK_MAPPING.md) 与 [docs/KNOWN_ISSUES_AND_DEVIATIONS.md](docs/KNOWN_ISSUES_AND_DEVIATIONS.md)。

## 便携运行

发布目录（或 `release/DAO_Mod_Manager_1.1.0_win-x64_portable.zip` 解压后）：

```text
DaoModManager.exe        ← 双击运行
third_party/7zip/7z.exe  ← 7z/RAR 适配器（7-Zip 25.01）
third_party/7zip/7z.dll
LICENSES/
docs/
README.md
START_HERE.txt
```

该发布为 **.NET 9 self-contained win-x64**，玩家无需预装 .NET Runtime。首次启动会在 `%LocalAppData%\DragonAgeOriginsModManager` 创建设置、来源库、事务日志、备份和暂存目录；不会在扫描阶段修改游戏目录。4GB/LAA 工具不随包，仅通过官方链接和玩家本机选择；验证边界见 [docs/LAA_VERIFICATION_AND_4GB.md](docs/LAA_VERIFICATION_AND_4GB.md)。

### 推荐使用流程

1. 打开管理器，首页确认 GAME 与 USER。多个有效目录必须手动选择；没有用户目录时先启动一次游戏。
2. 在“模组”拖入原包，或“整合包”导入清单版/离线版。已安装、待安装和官方内容分开展示。
3. 选择组件与语言（默认保留当前语言），生成安装预览，检查新增/覆盖/移除、AddIn、冲突和阻塞项。
4. 解决需要明确选择的同名内容；确认专项 DAFix/受保护汉化提示后应用。
5. 安装完成页可打开你确认的 FtG 配置器、设置自动高亮/自动前进或启动游戏。
6. 事务完成后可在“历史与设置”撤销；重启发现未完成事务时先恢复。

### 界面语言、名称与截图

- “历史与设置 → 界面语言”切换简体中文/English；默认简体中文，写入本机设置并在重启后保留。
- 该开关不调用游戏语言切换：当前汉化、混合字体、组件选择和内存中的预览计划都保持不变。
- 中文界面优先名称表里的确认中文名；English 界面优先作者原名（Director’s Cut 等未知模组保留原名）。
- 搜索始终匹配中文名、英文/原作者名、UID、组件 ID 和文件名；本地别名可编辑、持久化，且不改变 UID、战役键、路径或计划指纹。
- 1.1.0 截图、窗口尺寸、设备 DPI 与自动检查在 `docs/screenshots/`：17 张 PNG、`UI_CHECKS.json`、`SCREENSHOTS.json`。
- 捕获主机 deviceDpi=120（系统 125%）。文件名中的 100pct 表示不做额外进程内缩放，不是把系统 DPI 改为 100%；125/150pct 为进程内等效缩放。所有截图均来自合成临时 GAME/USER。

### FtG、高亮与 DAFix 辅助（1.1.0）

- 预览在计划包含 FtG 时显示字号选项。推荐值固定为 NPC 字幕 24、玩家选项 20，并注明随分辨率缩放。
- 只有验证过真实 FtG 2.1 版本、Config schema 和写入位置后，推荐预设才可进入事务；当前交付没有该证据，因此推荐项禁用，只提供“打开配置器”或手动指引（`F02`）。
- “调整游戏字号”入口在已安装 FtG 的模组详情和安装完成页。只打开玩家选择的 .exe；要求玩家确认来源、备份 Config/DLL；启动前核对 SHA-256；工作目录为当前 USER 根（`F01`）。
- 管理器不删除/改写 FtG Config 目录或 DLL；第三方配置器写入不在管理器事务内。
- “设置自动高亮/自动前进”保存路径、SHA-256、鼠标侧键版确认和随游戏启动选项；只启动本机确认的精确文件。
- DAFix 无边框/HUD 仅对已验证版本显示打开配置器/手动指引入口，保留现有自定义配置。
- 整合包导入永不自动运行包内 EXE/脚本；LAA/4GB 仍是独立默认关闭门禁。

### 分享整合包

- **清单版**：`pack.json` 记录原包来源、版本、SHA-256、组件、语言组与冲突决定；收件人自备原包，管理器按哈希匹配。
- **离线版**：只内置导出者明确确认可再分发的原包；未确认许可的源只引用。绝不打包游戏目录、官方 DLC、存档、Steam 账号或私人汉化。
- 分享 ZIP 根目录可包含 `pack.json`、`payload/`、`LICENSES/` 和独立的便携管理器目录。收件人双击管理器，管理器会检查自身目录附近是否存在 `pack.json`。
- 编辑器不会执行清单里的命令、脚本或钩子；计划始终在收件人本机重建。

## 源码结构

```text
src/DaoModManager.Core/      核心库：路径、归档、扫描、规划、事务、分享、语言、LAA
src/DaoModManager.App/       WinForms 桌面 UI（简体中文/English 统一字符串资源）
src/DaoModManager.Cli/       scan / plan / apply / recover / undo 等测试与诊断入口
tests/DaoModManager.Tests/   无外部测试框架的验收运行器 + 合成 fixtures
tests/DaoModManager.UiCapture/ 真实 WinForms PrintWindow 截图与布局检查
third_party/7zip/            7-Zip 25.01（随发布包）
docs/                        构建、验收、返工映射、LAA、架构、依赖、偏差
scripts/                     构建发布、测试、便携自检脚本
```

## 构建

前置：Windows 10/11 x64、.NET 9 SDK。发布本身自包含，不要求玩家安装 .NET。

```powershell
cd <解压后的源码目录>

# 若 dotnet 不在 PATH（SDK 可装在用户目录，例如 $env:USERPROFILE\.dotnet9）
$env:PATH = "$env:USERPROFILE\.dotnet9;" + $env:PATH

dotnet restore
dotnet build DaoModManager.sln -c Release

# 运行测试（默认跳过 1.5 GB 基准）
.\tests\DaoModManager.Tests\bin\Release\net9.0-windows\DaoModManager.Tests.exe

# 含 1.5 GB 基准
.\tests\DaoModManager.Tests\bin\Release\net9.0-windows\DaoModManager.Tests.exe --benchmark
```

或使用脚本：

```powershell
.\scripts\test.ps1 -Configuration Release
.\scripts\test.ps1 -Configuration Release -Benchmark
.\scripts\build-release.ps1 -DotnetPath "$env:USERPROFILE\.dotnet9\dotnet.exe"
```

`build-release.ps1` 会：

- 运行验收测试；
- 执行 `dotnet publish src/DaoModManager.App -c Release -r win-x64 --self-contained true`；
- 复验发布目录的 7-Zip 与 `--smoke-test`；
- 生成 `release/DAO_Mod_Manager_1.1.0_win-x64_portable.zip`；
- 生成 SHA-256 与源码 ZIP。

详细命令与故障排查见 [docs/BUILD_AND_TEST.md](docs/BUILD_AND_TEST.md)。

## CLI

CLI 用于自动化、崩溃恢复和诊断，不替代 UI：

```powershell
$cli = '.\src\DaoModManager.Cli\bin\Release\net9.0-windows\dao-mm-cli.exe'
& $cli scan --game 'D:\Games\Dragon Age Ultimate Edition' --user "$env:USERPROFILE\Documents\BioWare\Dragon Age" --json
& $cli inspect --source '.\tactics.zip' --game ... --user ... --json
& $cli plan --source '.\tactics.zip' --game ... --user ... --out plan.json
& $cli apply --plan plan.json --game ... --user ...
& $cli recover --data-root "$env:LOCALAPPDATA\DragonAgeOriginsModManager"
& $cli undo --transaction <ID> --game ... --user ...
```

崩溃测试可设置 `DAOMM_CRASH_AT=after_backup|before_first_replace|after_first_replace|before_xml|after_xml|before_commit|after_commit`。

## 安全边界（实现口径）

- 普通输入只写 USER 的 `AddIns/`、`packages/`、`modules/`；`Settings/AddIns.xml` 只按复合键切换 Enabled。
- 只有 DAFix 专用配方，且玩家单独确认后，才可写 `GAME/bin_ship/DAFix.asi`、`DAFix.ini`、`dinput8.dll`。
- `DAOrigins.exe`、官方 DLC、存档、私人汉化和未知归属 TLK/GFX 不在普通安装目标内。
- 归档路径校验拒绝绝对路径、盘符、UNC、设备名、ADS、大小写重复、目录穿越、符号链接；XML 禁用 DTD/外部实体。
- 游戏运行中不写入；可以选择等待游戏退出。第二个写者得到跨进程写锁错误；扫描仍可用。
- 应用前核对计划指纹、目标哈希和源内容；覆盖先备份。失败自动回滚；第三方哈希漂移时保留现场并标记 `RECOVERY_REQUIRED`。
- 分享包不执行清单中的命令，不自动下载，不携带绝对路径。

## 已知限制

- 真实游戏未在当前环境运行，`V07` / `M4` 为“实机待验”；LAA 真实 Steam 启动为 `LAA-F` 待验。
- FtG UI 2.1 的真实 Config schema/写入位置未验证：推荐字号不自动写入；只验证了玩家确认的配置器启动、哈希门禁和手动指引（`F01`/`F02`）。
- 自动高亮/自动前进、DAFix 无边框/HUD 只实现了入口、哈希确认与手动/配置器路径；未在真实游戏里确认按键、HUD 或启动行为。
- 管理器界面字符串已覆盖导航、主要页面、预览、冲突、恢复、设置、FtG/高亮/完成对话框和稳定诊断码；少数底层诊断正文仍以中文原样展示，诊断码不随语言变化。
- Dain’s Fixes 的真实验证版本拆组仍未完成：没有真实源指纹/稳定版本结构，管理器保留通用组件并明确要求人工核对；不使用目录名猜测冒充配方。
- 3DM 双语、天邈、混合字体、DAFix 的真实版本兼容性必须由玩家用有权资产验证。
- 未实现 GOG/EA App、Linux/Proton、ERF 内容级索引、GDA/TLK 合并、Nexus 自动下载。
- 天邈旧 EXE 只给手动指引；天邈＋混合字体是独立实验，不作为首版兼容承诺。
- LAA 自动写入需要维护者/玩家环境中存在匹配的真实 Steam 启动证据记录；交付默认验证库为空。
- 分享包 launchOptions/辅助程序重新关联仍未进入 pack schema；LAA 只带 guidance-only 指引。
- 来源库引用玩家本地原包路径；原包移动/删除后需重新导入。

完整清单见 [docs/KNOWN_ISSUES_AND_DEVIATIONS.md](docs/KNOWN_ISSUES_AND_DEVIATIONS.md)。

## 许可与来源

本项目原创代码为 MIT。7-Zip 25.01、.NET 9 运行时许可以及被引用但**未随包分发**的 3DM／天邈／霞鹜文楷／Bilingual-Hybrid-Font 来源，见 [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md) 与 [docs/DEPENDENCIES_AND_SOURCES.md](docs/DEPENDENCIES_AND_SOURCES.md)。

不包含也不授予任何游戏资源、DLC、存档、第三方模组原包或汉化文本的再分发权。
