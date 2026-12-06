# 龙腾世纪：起源 · 天邈 1.05 精修汉化优化

*Dragon Age: Origins — Tianmiao 1.05 Localization Enhancements*

简体中文 · [English](README.en.md) | [项目总览](../) · [Game](../../)

基于天邈 1.05 精修中文底本，保留原版英文字形，搭配霞鹜文楷。提供两个独立版本，按阅读偏好选择。

**[下载 v1.1（测试版）](https://github.com/Da1Nz1/Game/releases/tag/DAO_Tianmiao_1.05_Enhanced_v1.0)** · Windows · 英文语言槽 · 手动安装，或通过[新手整合包](../Starter-Mod-Pack/)一键安装

[字体调整版 ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Font_Enhancement_v1.1.zip) · 39.1 MiB  |  [中英对照版 ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Bilingual_v1.1.zip) · 42.5 MiB

> v1.1 修正了 v1.0 中英对照版对话选项上下重叠的问题，并修正两个版本共有的 12 处占位符错误。建议 v1.0 用户更新。[更新内容](RELEASE_NOTES.md)

## 版本选择

| | 字体调整版 / Font Enhancement Edition | 中英对照版 / Bilingual Edition |
| --- | --- | --- |
| 名字、菜单、对话台词、玩家回答 | 精修中文 | 一行显示“English \| 中文”（同 3DM 排版） |
| 技能、天赋、物品等长说明 | 精修中文 | 英文一段，换行后中文一段 |
| 法典、长篇书信等 | 精修中文 | 精修中文（同 3DM） |
| 字体 | 原版英文字形 × 霞鹜文楷 | 同左 |
| 地图与片头资源 | 保留精修版 | 保留精修版 |
| ZIP 大小 | 39.1 MiB | 42.5 MiB |

中英对照版按 3DM 中英双语 v3 1.2 的规则逐条整理：3DM 中显示双语的条目，这里同样显示双语，中文换成天邈译文；3DM 只显示中文的条目，这里也只显示中文。约 11.1 万条为一行“English | 中文”，约 8,200 条为英文、中文分段，约 1,400 条为纯中文。《觉醒》与 DLC 中 3DM 覆盖的文本同样处理。

两个版本均补入 16 个字符，并保留精修底本。制作人员名单位于 Feastday Gifts 的文本表，ID 443759 采用天邈 1.0 中文职位标题。

## 安装方法

**使用新手整合包（推荐）**：在管理器「整合包」页的语言菜单选择「天邈1.05 中英对照」或「天邈1.05 精修中文」，应用并确认安装。管理器会自动停用 3DM 或另一个天邈版本，也可随时撤销。

**手动安装**：

1. 从 Release 的 **Assets** 下载一个版本（不是 Source code），退出游戏并完整解压。
2. 打开“文档”中的 `BioWare\Dragon Age\packages\core\override`。将旧 3DM 或天邈汉化（包括 v1.0）移到 override 之外的备份目录；若旧汉化文件散放，按同名资源逐项备份。其他玩法模组可保留。
3. 将 ZIP 内 `override` 下的整个 `Tianmiao105_Font`（字体调整版）或 `Tianmiao105_Bilingual`（中英对照版）复制到游戏的 override 目录。
4. 游戏文本语言选 English，并开启对话字幕。

两版二选一，不要与其他汉化同时安装。切换或还原时先退出游戏，将当前版本移出 override，再放入另一个版本或恢复原汉化。

## 测试与说明

已在游戏中检查主菜单、暂停菜单、技能页说明与对话界面。所有文本表的条目顺序与原版一致。长字幕和多选项排版仍可能因分辨率与 FtG UI 设置不同而有差异，欢迎反馈截图。

[常见问题](FAQ.md) · [版本说明](RELEASE_NOTES.md) · [更新日志](CHANGELOG.md) · [来源与致谢](SOURCES.md) · [第三方资源说明](THIRD_PARTY_NOTICES.md) · [验证记录](VERIFIED.md) · [问题反馈](https://github.com/Da1Nz1/Game/issues)

[返回项目总览 / Back to Dragon Age: Origins](../)
