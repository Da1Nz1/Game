# 龙腾世纪：起源 — 原版英文 × 霞鹜文楷 v1.0

[English](MANUAL.md) | 简体中文 | [项目首页](README.md)

本指南保留 v1.0 的手动安装流程；最新版离线安装器请见项目首页。

在现有 3DM 中英双语补丁基础上，保留原版 Nogard、Dragon Text 英文字形，中文主要采用霞鹜文楷 Medium。本项目只优化字体，不修改翻译、剧情、配音或游戏机制。

## 手把手安装

1. 退出游戏，备份文档中的 `BioWare\Dragon Age\Characters` 存档和 override 文件夹，备份放在游戏资源目录之外。若已有其他汉化，按其卸载说明移除；保留其他 MOD。
2. 获取 `3DMv3_ChineseSimplified_English_1.2` 双语补丁（见[来源](SOURCES.md)）。按 Win+R，输入 `shell:Personal` 回车，进入 `BioWare\Dragon Age\packages\core\override`，复制整个 3DM 文件夹。只使用文本和字体资源，不运行附带的 EXE。以 English/en-us 启动，确认双语正常后退出。
3. 在 GitHub 点击 Code → Download ZIP，解压，打开 `DAO/Bilingual-Hybrid-Font`。Steam 库右键游戏 → 管理 → 浏览本地文件，将 `packages\core\data\guiexport.erf` 复制到该工作目录。再将**未修改的** 3DM `override\3DM\Language\fonts_en-us.gfx` 复制进去。
4. 从[霞鹜文楷官方发布页](https://github.com/lxgw/LxgwWenKai/releases)下载非等宽 `LXGWWenKai-Medium.ttf`，放入同一目录。安装 [Python 3](https://www.python.org/downloads/windows/)。在资源管理器开启文件扩展名显示，在工作目录地址栏输入 cmd 回车。
5. 执行：

```cmd
py -m pip install fonttools
py dao_hybrid_font_builder.py guiexport.erf fonts_en-us.gfx LXGWWenKai-Medium.ttf
```

若只有 python 命令，将 py 换成 python。输出文件为 `hybrid_output/fonts_en-us.gfx`。生成工具不修改游戏文件。重复生成前先将旧输出目录改名，或使用 `--out hybrid_output_v2`。

6. 将游戏中的旧 3DM 字体备份到 override 之外，再将新生成的 GFX 复制到 `override\3DM\Language`，仅覆盖同名 `fonts_en-us.gfx`。保留全部 TLK 和 DLC 文件，启动游戏。

已经拥有具备相应授权的成品 GFX 的玩家可以跳过生成步骤，直接安装，无需 Python。

## 可选字号设置

如已安装 [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73)，在 Cutscenes 页面自行调整 Subtitles size 和 Responses size ，勾选分辨率自动缩放及底部字幕，其余保持原样。点击 Save All 后重启游戏。可根据屏幕微调。

## 卸载与排查

换回备份字体即可恢复旧双语字体。若想恢复纯英文，将整个 3DM 文件夹移出 override，并检查其他汉化残留，不要删除其他 MOD。若出现方框或字体未变化，检查文件名、路径和其他字体覆盖文件；文字截断时尝试缩小字号。若闪退，先换回旧字体排查，本项目并非防闪退补丁。

## 兼容性及版权

已在 Windows Steam Ultimate Edition 和 FtG UI Mod 环境中测试 NPC 字幕及玩家对话选项，尚未逐一验证 DLC 和全部 UI。保留原双语分隔符和自动换行。本仓库不提供游戏资源、汉化文本、TTF 或成品 GFX，因为第三方再分发授权尚未完全确认。详见[来源与致谢](SOURCES.md)及[验证记录](VERIFIED.md)。本项目非官方，与 BioWare 或 EA 无隶属或背书关系。

[返回 DAO](../)
