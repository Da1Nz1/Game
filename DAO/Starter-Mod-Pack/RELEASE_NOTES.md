# 龙腾世纪：起源 · 新手整合包与模组管理器 v1.4（Beta）

*Dragon Age: Origins — Starter Mod Pack & Mod Manager v1.4 (Beta)*

Windows 10/11 x64 · Steam 终极版 / Ultimate Edition

面向初次游玩及重温游戏的玩家，集成中英双语模组管理器、社区修复、便利模组及可选汉化，支持组件选择、安装预览、冲突处理、备份与撤销。

## v1.4 更新内容（2026-12-28）

- **无友军伤害重做**：本篇所有难度下，队员造成的伤害都不会让自己人掉血；敌人的伤害不变。部分技能的击倒、眩晕仍可能影响队友。新增《觉醒》支持（测试功能），游戏版本不符时自动跳过。
- **与 Dain 修复集兼容**：开启无友军伤害后，Dain 对持续伤害时长、寒冰锥等法术的修复仍然有效。
- **模组内容汉化**：储物箱、工具袋、洗点乌鸦等模组的名称、说明和对话，会跟随所选汉化显示。支持天邈中英对照、天邈中文和 3DM。
- **修正“已安装”误报**：模组缺文件时显示红色“未完整安装”，自己导入的模组也会检查。
- **安装更安全**：导入损坏的整合包后，不会再误装上一次的内容；修改画面设置时保留原有编码；写入 DAFix 前会单独询问。
- **新增检查工具**：「检查电脑兼容性.cmd」只检查，不改文件；首页「详细信息」可查看存档需要哪些模组。

已知问题：

- 开启 DAFix 无边框时，不要在游戏里反复按 Alt+Enter，测试中出现过一次闪退。
- 少量文字仍是英文：写在脚本里的提示、4 件 Dain 修复物品，以及 DLC 菜单里的模组名。
- 旧存档提示缺少洗点模组（Character Respec Addon）但明明已安装时，可能缺的是“受治疗加成修复”，勾上它再安装。

从旧版升级时，请重新选择一次语言并确认组件，再预览安装。

## v1.2 更新内容（2026-12-27）

- **自动匹配屏幕**：「游戏画面设置」新增自动模式，从管理器启动游戏前检查分辨率，并处理 Windows 缩放（125%、150% 等）造成的画面超出屏幕、鼠标点不准。可改回手动，高 DPI 处理可撤销。
- **首页提醒**：装了高清材质但 4GB 补丁未开启（例如重装游戏或验证文件后失效）、游戏与屏幕分辨率不一致时会提示。
- **字号还原**：每次改动自动备份，可按时间和字号选择任意一份还原；推荐字号改为 16 / 16，过大时提示长句中文可能只剩黑边。
- **管理器界面**：修正 100%、125%、150% 缩放下的字体与布局；简化常用页面的用词。
- **整合包**：男 / 女战斗待机动作改为二选一；新增「调整游戏字号.cmd」；使用说明补充闪退、画面和字体问题的处理办法。

## v1.1 更新内容

- **集成天邈 1.05 精修汉化**：语言菜单新增「天邈1.05 中英对照（霞鹜文楷）」与「天邈1.05 精修中文（霞鹜文楷）」，由管理器直接安装，无需手动复制文件夹。
- **中英对照版改用 3DM 排版**：名字、菜单、对话台词和玩家回答一行显示“English | 中文”，对话选项不再上下重叠；技能、天赋、物品等长说明改为英文一段、中文一段。详见[天邈项目 v1.1](../Tianmiao-Localization/RELEASE_NOTES.md)。
- **修正天邈文本 12 处占位符**：例如进阶技能说明缺少技能名、几处按键提示无法显示（两个天邈版本同步修正）。
- **汉化互斥切换**：3DM、天邈中英对照、天邈纯中文之间切换时，管理器在同一次安装里停用另一套；`override` 中同时存在多套汉化时首页会提示。
- **整合包页修复**：始终使用当前导入的整合包；导入的旧版整合包不含所选汉化时给出明确提示；启动时若上次使用的整合包与管理器所在的不同，会提示改用新的。
- 中英文使用说明与来源清单同步更新（新增霞鹜文楷许可证）。

## 快速开始

1. 安装 Steam 终极版，启动一次游戏后退出。
2. 完整解压 ZIP，双击 `启动模组管理器.cmd`。从旧版升级请删除旧文件夹，只用新文件夹里的管理器。
3. 按提示导入整合包、选择语言与组件，检查预览后确认安装。
4. 建议通过管理器开启 4GB/LAA；详情见包内使用说明。

已有模组或旧存档的玩家请先备份并核对依赖。选择天邈或 3DM 时，游戏文本语言保持 English 并开启对话字幕。

## 来源与反馈

感谢游戏模组社区、天邈汉化组及各位作者。第三方资源适用各自许可；管理器源码采用 MIT。来源清单注明部分资源仅供内部测试或禁止再分发，完整公开分发授权尚未确认；建议在确认许可并移除不允许分发的内容后再公开提供完整离线包。

[项目说明](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack) · [来源清单](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack/starter/DAO_Starter_0.2.0/LICENSES) · [问题反馈](https://github.com/Da1Nz1/Game/issues)

---

## English

A starter mod pack for new and returning Dragon Age: Origins players, featuring a bilingual mod manager, community fixes, optional quality-of-life mods and Chinese localization.

### What's new in v1.4 (2026-12-28)

- **No Friendly Fire rebuilt**: in the base game, damage dealt by party members no longer takes health from the party on any difficulty. Some talents can still knock down or stun party members. Enemy damage is unchanged. Awakening support is experimental and is skipped if the game version differs.
- **Works with Dain's Fixes**: its fixes for damage-over-time durations, Cone of Cold and other spells stay active with No Friendly Fire.
- **Mod text in Chinese**: names, descriptions and dialogue added by mods follow the selected Chinese language option.
- **Install status corrected**: a mod with missing files is shown as incomplete, including mods you import yourself.
- **Safer installs**: a damaged pack can no longer leave an old preview active, display settings keep their original encoding, and DAFix asks before writing.
- **New checks**: `Check compatibility.cmd` checks your PC without changing anything, and the home page can list the mods a save needs.

When upgrading, choose your language and components again, then preview and install.

### What's new in v1.2 (2026-12-27)

- **Automatic display matching**: Game display settings has a new automatic mode that checks the resolution before each launch from the manager and handles Windows scaling (125%, 150%...), which could push the game past the screen or misalign mouse clicks. Manual mode remains, and the high DPI change can be undone.
- **Home page reminders** when HD textures are installed but the 4GB patch is off (for example after reinstalling or verifying the game), or when the game resolution differs from the screen.
- **Text size restore**: every change is backed up and any version can be restored by time and size. The recommended size is now 16 / 16, with a warning when it is too large.
- **Manager interface**: fonts and layout corrected at 100%, 125% and 150% scaling; simpler wording on common pages.
- **Mod pack**: male and female battle idle animations are now mutually exclusive; added `调整游戏字号.cmd` (text size shortcut); the user guides cover crashes, display and font problems.

### What's new in v1.1

- **Tianmiao 1.05 integrated**: the language menu adds the Tianmiao 1.05 Bilingual and Chinese-only editions (LXGW WenKai), installed by the manager without copying folders by hand.
- **Bilingual edition in the 3DM layout**: names, menus, dialogue and player replies show "English | 中文" on one line, so response lists no longer overlap; long skill, talent and item descriptions show an English paragraph followed by a Chinese one. See [Tianmiao v1.1](../Tianmiao-Localization/RELEASE_NOTES.md#english).
- **12 placeholder fixes in the Tianmiao text**, such as upgraded-skill descriptions missing the skill name and key prompts that did not render (both editions).
- **Exclusive language switching**: switching between 3DM and the two Tianmiao editions turns the previous one off in the same install; the home page warns when several translations are present in `override`.
- **Mod pack page fixes**: the page always follows the currently imported pack; importing an older pack that lacks the selected translation shows a clear message; on start-up the manager offers to switch to the pack it ships with.
- Updated Chinese and English user guides and credits (LXGW WenKai license added).

### Quick start

1. Install the Steam Ultimate Edition and launch the game once, then close it.
2. Extract the ZIP and run `启动模组管理器.cmd` (Launch Mod Manager). When upgrading from an older version, delete the old folder and use only the new manager.
3. Import the mod pack, select your language and components, review the installation preview and apply it.
4. Enabling the 4GB/LAA patch is recommended; see the included user guide.

Back up your saves and check existing mod dependencies. With Tianmiao or 3DM, keep the game text language on English and enable dialogue subtitles.

### Credits & feedback

Thanks to the modding community, the Tianmiao localization team and the original creators. Third-party assets remain subject to their own licenses; the manager's original code is MIT-licensed. The source credits identify assets intended only for internal testing or not permitted for redistribution. Full redistribution permissions have not been confirmed; the complete offline package should only be publicly distributed once those permissions are established and restricted assets are removed.

[Documentation](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack) · [Mod credits](https://github.com/Da1Nz1/Game/tree/main/DAO/Starter-Mod-Pack/starter/DAO_Starter_0.2.0/LICENSES) · [Report an issue](https://github.com/Da1Nz1/Game/issues)
