# 龙腾世纪：起源 · 新手整合包与模组管理器 v1.1（Beta）

*Dragon Age: Origins — Starter Mod Pack & Mod Manager v1.1 (Beta)*

Windows 10/11 x64 · Steam 终极版 / Ultimate Edition

面向初次游玩及重温游戏的玩家，集成中英双语模组管理器、社区修复、便利模组及可选汉化，支持组件选择、安装预览、冲突处理、备份与撤销。

## v1.1 更新内容

- **集成天邈 1.05 精修汉化**：语言菜单新增「天邈1.05 中英对照（霞鹜文楷）」与「天邈1.05 精修中文（霞鹜文楷）」，由管理器直接安装，无需手动复制文件夹。
- **中英对照版改用 3DM 排版**：名字、菜单、对话台词和玩家回答一行显示“English | 中文”，对话选项不再上下重叠；技能、天赋、物品等长说明改为英文一段、中文一段。详见[天邈项目 v1.1](../Tianmiao-Localization/RELEASE_NOTES.md)。
- **修正天邈文本 12 处占位符**：例如进阶技能说明缺少技能名、几处按键提示无法显示（两个天邈版本同步修正）。
- **汉化互斥切换**：3DM、天邈中英对照、天邈纯中文之间切换时，管理器在同一次安装里停用另一套；`override` 中同时存在多套汉化时首页会提示。
- **整合包页修复**：始终使用当前导入的整合包；导入的旧版整合包不含所选汉化时给出明确提示；启动时若上次使用的整合包与管理器所在的不同，会提示改用新的。
- 中英文使用说明与来源清单同步更新（新增霞鹜文楷许可证）。

## 快速开始

1. 安装 Steam 终极版，启动一次游戏后退出。
2. 完整解压 ZIP，双击 `启动模组管理器.cmd`。从 v1.0 升级请删除旧文件夹，只用新文件夹里的管理器。
3. 按提示导入整合包、选择语言与组件，检查预览后确认安装。
4. 建议通过管理器开启 4GB/LAA；详情见包内使用说明。

已有模组或旧存档的玩家请先备份并核对依赖。选择天邈或 3DM 时，游戏文本语言保持 English 并开启对话字幕。

## 来源与反馈

感谢游戏模组社区、天邈汉化组及各位作者。第三方资源适用各自许可；管理器源码采用 MIT。来源清单注明部分资源仅供内部测试或禁止再分发，完整公开分发授权尚未确认；建议在确认许可并移除不允许分发的内容后再公开提供完整离线包。

[项目说明](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack) · [来源清单](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack/starter/DAO_Starter_0.2.0/LICENSES) · [问题反馈](https://github.com/Da1Nz1/Game/issues)

---

## English

A starter mod pack for new and returning Dragon Age: Origins players, featuring a bilingual mod manager, community fixes, optional quality-of-life mods and Chinese localization.

### What's new in v1.1

- **Tianmiao 1.05 integrated**: the language menu adds the Tianmiao 1.05 Bilingual and Chinese-only editions (LXGW WenKai), installed by the manager without copying folders by hand.
- **Bilingual edition in the 3DM layout**: names, menus, dialogue and player replies show "English | 中文" on one line, so response lists no longer overlap; long skill, talent and item descriptions show an English paragraph followed by a Chinese one. See [Tianmiao v1.1](../Tianmiao-Localization/RELEASE_NOTES.md#english).
- **12 placeholder fixes in the Tianmiao text**, such as upgraded-skill descriptions missing the skill name and key prompts that did not render (both editions).
- **Exclusive language switching**: switching between 3DM and the two Tianmiao editions turns the previous one off in the same install; the home page warns when several translations are present in `override`.
- **Mod pack page fixes**: the page always follows the currently imported pack; importing an older pack that lacks the selected translation shows a clear message; on start-up the manager offers to switch to the pack it ships with.
- Updated Chinese and English user guides and credits (LXGW WenKai license added).

### Quick start

1. Install the Steam Ultimate Edition and launch the game once, then close it.
2. Extract the ZIP and run `启动模组管理器.cmd` (Launch Mod Manager). When upgrading from v1.0, delete the old folder and use only the new manager.
3. Import the mod pack, select your language and components, review the installation preview and apply it.
4. Enabling the 4GB/LAA patch is recommended; see the included user guide.

Back up your saves and check existing mod dependencies. With Tianmiao or 3DM, keep the game text language on English and enable dialogue subtitles.

### Credits & feedback

Thanks to the modding community, the Tianmiao localization team and the original creators. Third-party assets remain subject to their own licenses; the manager's original code is MIT-licensed. The source credits identify assets intended only for internal testing or not permitted for redistribution. Full redistribution permissions have not been confirmed; the complete offline package should only be publicly distributed once those permissions are established and restricted assets are removed.

[Documentation](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack) · [Mod credits](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack/starter/DAO_Starter_0.2.0/LICENSES) · [Report an issue](https://github.com/Da1Nz1/Game/issues)
