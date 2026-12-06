# 第三方组件与来源声明

> 适用范围 / Scope: 本文件记录独立模组管理器的早期便携发布版本，并非 v1.x 离线新手整合包的完整资源清单。整合包的实际来源及再分发限制见 [模组来源与作者](../starter/DAO_Starter_0.2.0/LICENSES/) 和 [发布说明](../RELEASE_NOTES.md)。 / These notices describe the earlier standalone manager, not the complete v1.x offline mod pack. See the bundle credits and release notes for its separate third-party assets.

本文件随便携发布包分发。管理器原创代码采用根目录 `LICENSE` 的 MIT 许可；以下第三方材料各自适用其原许可。该列表不构成对任何游戏资源、模组、文本或字体的再分发授权。

## 1. .NET 9 / Windows Desktop Runtime

- 用途：WinForms 桌面 UI、核心库、自包含发布运行时。
- 来源：Microsoft .NET，https://github.com/dotnet/runtime
- 许可：MIT。完整文本见 `dotnet-runtime-LICENSE.txt`，第三方通知见 `dotnet-runtime-ThirdPartyNotices.txt`。
- 发布包含 self-contained win-x64 运行时，不要求玩家预装 .NET。

## 2. 7-Zip 25.01

- 用途：只读列出与解包 7z/RAR；固定可执行路径、直接参数调用，不从 PATH 或压缩包执行。
- 官方来源：https://www.7-zip.org/ ，版本 25.01 (x64)，2025-08-03。
- 随包文件：
  - `third_party/7zip/7z.exe` — SHA-256 `4cd7d776c686427226a151789d2d61f0b2ed2c392148cc4e69c0238362fafecf`
  - `third_party/7zip/7z.dll` — SHA-256 `5bd20fb38499d95c39594f41d4781b6181b3304b7f1f4d06b0182f514e7eaa74`
- 许可：GNU LGPL、BSD 3-clause、unRAR restriction，完整文本见 `7-Zip-25.01-License.txt`。
- 说明：RAR 解包由 7-Zip 的 unRAR 组件完成；不得用本发布物开发 RAR 压缩器。管理器不会把 7-Zip 自身复制到游戏目录。

## 3. Windows / Microsoft 文档

实现参考 Microsoft PE 格式、Known Folders、.NET 发布和 Windows 文件 API 文档。文档本身未随包复制。链接见 `docs/DEPENDENCIES_AND_SOURCES.md`。

## 4. 开发附件合成 fixtures

`tests/fixtures/` 中的 DAZIP、override、ZIP、7z、RAR、XML、TLK/GFX 占位文件来自用户提供的开发交接包，均为合成测试数据，不含真实游戏资源、商业 DLC、私人汉化或可执行第三方程序。它们只进入源码/测试交付，不进入便携发布包。

## 5. Dragon Age 游戏与官方 DLC

游戏程序、官方 DLC、ERF、TLK、GFX、存档等由玩家自己的 Steam 安装提供。本项目不分发、不修改 `DAOrigins.exe`，也不把上述内容放入分享包。

## 6. 3DM / 天邈 / 私人汉化

- 3DM 中文文本、天邈汉化原包、旧 EXE 安装器、成品 `fonts_en-us.gfx` 均未随包分发。
- 管理器只处理玩家在本机提供且通过 SHA-256/结构校验的文件。
- 天邈旧 EXE 首版不执行；天邈＋混合字体是独立实验配方，不是首版兼容承诺。
- 这些文本/资源的再分发权需由玩家或发布者分别确认；本项目的 MIT 许可不覆盖它们。

## 7. 霞鹜文楷 LXGW WenKai

- 项目：https://github.com/lxgw/LxgwWenKai
- 许可：SIL Open Font License 1.1（以项目当前发布为准）。
- 未随管理器或离线分享包附带字体文件。玩家在本机构建混合字体时自行提供非等宽 Medium TTF。

## 8. Bilingual-Hybrid-Font 参考项目

- 来源：https://github.com/Da1Nz1/Game/tree/main/DAO/Bilingual-Hybrid-Font
- 固定参考提交：`988861ac098af2f9c3e71a24f5b43c5d66b35edb`
- 本交付**没有复制、修改或再分发**该项目的生成器源码或生成的 GFX 成品。管理器只提供一个受控调用适配器：玩家选择并确认固定生成器文件及其 SHA-256，输入/输出均为本机路径，输出只进私有暂存目录。
- 仓库当时未声明源码许可证，第三方声明未确认生成 GFX 的再分发许可，因此不纳入本发布包。
- 已发布的参考成品大小/哈希（19,653,860 字节，SHA-256 `56adcf89b3f7bfc9175d24068aaa10ffbd9a908ddcbfddff93da52b3ccd160d3`）仅用于测试对照，不作为唯一有效构建的判定标准。

## 9. NTCore 4GB Patch 与 LAA

- 管理器不随包分发 NTCore 4GB Patch 工具或任何修改后的 `DAOrigins.exe`。
- 仅提供官方页面链接；玩家在本机明确选择工具并确认其 SHA-256。
- 没有 LAA-F 真实 Steam 启动证据时，自动写入保持关闭。
- 官方页：https://ntcore.com/4gb-patch/
- Steam 受保护构建对照：https://github.com/arastella625/DAORework

## 10. 其他参考项目

- DAORework：仅参考公开行为；未移植代码。其 PolyForm Noncommercial 许可与第三方声明未适用于本项目。
- DAO-Modmanager、DAModder、Dain's Fixes、DAFix：仅参考公开文档/作者说明，未随包分发原包或 EXE。
