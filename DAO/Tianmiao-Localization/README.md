# 龙腾世纪：起源 · 天邈 1.05 精修汉化优化

*Dragon Age: Origins — Tianmiao 1.05 Localization Enhancements*

简体中文 · [English](README.en.md) | [项目总览](../) · [Game](../../)

基于天邈 1.05 精修中文底本，保留原版英文字形，搭配霞鹜文楷。提供两个独立版本，按阅读偏好选择。

**[下载 v1.0（测试版）](https://github.com/Da1Nz1/Game/releases/tag/DAO_Tianmiao_1.05_Enhanced_v1.0)** · Windows · 英文语言槽 · 手动安装

[字体调整版 ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Font_Enhancement_v1.0.zip) · 39.1 MiB  |  [中英对照版 ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Bilingual_v1.0.zip) · 42.7 MiB

## 版本选择

| | 字体调整版 / Font Enhancement Edition | 中英对照版 / Bilingual Edition |
| --- | --- | --- |
| 《起源》主战役与公共对话 | 精修中文 | 上行天邈中文、下行游戏英文 |
| 《觉醒》与 DLC 专属文本 | 精修中文 | 精修中文 |
| 字体 | 原版英文字形 × 霞鹜文楷 | 同左 |
| 地图与片头资源 | 保留精修版 | 保留精修版 |
| ZIP 大小 | 39.1 MiB | 42.7 MiB |

中英对照版的主战役与公共对话资源中有 65,865 条中英对照文本（随包说明所载），包括角色对白、玩家回答及部分过场台词。并非全游戏双语。

两个版本均补入 16 个字符，并保留精修底本。制作人员名单位于 Feastday Gifts 的文本表，ID 443759 采用天邈 1.0 中文职位标题。

## 安装方法

1. 从 Release 的 **Assets** 下载一个版本（不是 Source code），退出游戏并完整解压。
2. 打开“文档”中的 `BioWare\Dragon Age\packages\core\override`。将旧 3DM 或天邈汉化移到 override 之外的备份目录；若旧汉化文件散放，按同名资源逐项备份。其他玩法模组可保留。
3. 将 ZIP 内 `override` 下的整个 `Tianmiao105_Font`（字体调整版）或 `Tianmiao105_Bilingual`（中英对照版）复制到游戏的 override 目录。
4. 游戏文本语言选 English，并开启对话字幕。

两版二选一，不要与其他汉化同时安装。切换或还原时先退出游戏，将当前版本移出 override，再放入另一个版本或恢复原汉化。

## 测试与说明

两个本地 ZIP 均通过完整性检查；79 个资源文件按文件名配对比较，仅 `core_en-us.tlk` 与 `singleplayer_en-us.tlk` 不同。尚未进行本次游戏实机验证，长字幕、换行和多选项排版需结合分辨率与 FtG UI 设置检查。

[常见问题](FAQ.md) · [版本说明](RELEASE_NOTES.md) · [更新日志](CHANGELOG.md) · [来源与致谢](SOURCES.md) · [第三方资源说明](THIRD_PARTY_NOTICES.md) · [验证记录](VERIFIED.md) · [问题反馈](https://github.com/Da1Nz1/Game/issues)

[返回项目总览 / Back to Dragon Age: Origins](../)
