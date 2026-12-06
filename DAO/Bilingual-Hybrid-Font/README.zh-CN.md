# 龙腾世纪：起源 · 中英双语字体优化

*Dragon Age: Origins — Bilingual Hybrid Font*

[项目首页 / Main page](README.md) · 简体中文 · [English](README.en.md)  |  [项目总览](../) · [Game](../../)

保留原版英文字体，搭配霞鹜文楷 Medium。在 3DM 中英双语补丁的基础上，还原《龙腾世纪：起源》的古典奇幻风格，让双语阅读更加自然。

**[下载 v1.2 — 离线一键安装整合包](https://github.com/Da1Nz1/Game/releases/tag/DAO_Bilingual_Hybrid_Font_v1.2)** · Windows · 37.2 MiB · 安装器测试版 / Beta

## 实机效果

**优化后：原版英文 × 霞鹜文楷**

![混合字体实机对话效果](preview/after.png)

<details>
<summary>优化前：原 3DM 双语字体</summary>

![原 3DM 双语字体实机效果](preview/before.png)

</details>

## 安装方法

1. 打开 [Release 下载页面](https://github.com/Da1Nz1/Game/releases/tag/DAO_Bilingual_Hybrid_Font_v1.2)，在 **Assets** 中下载 `DAO_Hybrid_Font_v1.2_OneClick.zip`（不是 Source code）。
2. 解压整个 ZIP。如果从未启动过游戏，先启动一次再退出。如果已安装天邈或其他汉化，先卸载旧汉化，确认游戏恢复英文后再退出。备份现有 override 文件。
3. 双击解压目录中的 `Install.bat`，按照提示完成安装。
4. 以英文启动游戏即可。

离线整合包包含双语文本和混合字体，安装时无需 Python 或联网。首次安装双语补丁时，安装器会尝试使用电脑上的 7-Zip 或 WinRAR 解压；如果没有这些软件，可先手动解压 `payload/` 中的 RAR，把其中的 `3DM` 文件夹放到 `Install.bat` 旁边再运行。

如需恢复安装前的状态，双击 `Uninstall.bat`。

**找不到安装路径、解压失败或字体显示异常？** 请查看 [常见问题与手动安装方案（Plan B）](FAQ.zh-CN.md)。

## 可选设置

使用 [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73) 根据个人喜好调整剧情字幕和对话选项字号即可。

## 自行生成字体

仓库也保留了本地字体生成工具，详见[本地生成指南](BUILD.zh-CN.md)和[手动安装教程](MANUAL.zh-CN.md)。

## 来源与反馈

[常见问题](FAQ.zh-CN.md) · [资源来源与致谢](SOURCES.md) · [更新日志](CHANGELOG.md) · [验证记录](VERIFIED.md) · [第三方资源说明](THIRD_PARTY_NOTICES.md) · [发布说明](RELEASE_NOTES.md) · [问题反馈](https://github.com/Da1Nz1/Game/issues)

已在 Steam Ultimate Edition 实测双语剧情字幕与对话选项。v1.2 Windows 安装器目前为测试版。

如果希望同时安装常用修复与便利模组，可选择已包含混合字体选项的[新手整合包与模组管理器](../Starter-Mod-Pack/)。

[返回项目总览 / Back to Dragon Age: Origins](../)

如果偏好天邈翻译，可另行查看[天邈 1.05 精修汉化优化](../Tianmiao-Localization/)。请勿与 3DM 汉化混装。
