# 龙腾世纪：起源 · 中英双语字体优化

[English](README.md) | 简体中文

保留游戏原版英文字体，中文采用霞鹜文楷 Medium。在 3DM 中英双语补丁的基础上，还原《龙腾世纪：起源》的古典奇幻风格，让双语阅读更加自然。

## 一键安装

1. [下载项目 ZIP](https://github.com/Da1Nz1/Game/archive/refs/heads/main.zip)，解压后进入 `DAO/Bilingual-Hybrid-Font`。
2. 下载 [3DM 中英双语补丁](https://pan.baidu.com/s/1I3HUp8PkE1rSo94qdj_-Eg?pwd=bm24)（提取码：**bm24**）。解压 `3DMv3_ChineseSimplified_English_1.2`，将其中的 `3DM` 文件夹放到 `Install.bat` 旁边。如果已经安装原版双语补丁，可以跳过此步。只使用汉化资源，不运行附带的游戏 EXE。
3. 下载[霞鹜文楷 Medium](https://github.com/lxgw/LxgwWenKai/releases)，将 `LXGWWenKai-Medium.ttf` 放在同一目录。
4. 退出游戏，双击 **Install.bat**，按提示完成安装。以英文启动游戏即可。

安装器会查找游戏和文档目录，在本地生成字体，并备份原有文件。不需要手动安装 Python；首次运行会下载便携运行环境和 fontTools。若已有对应的混合字体成品，将其命名为 `fonts_en-us.gfx` 放在安装器旁边即可跳过生成。

## 可选设置

可以使用 [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73) 根据个人喜好调整剧情字幕和对话选项字号，建议开启分辨率自动缩放。

需要恢复安装前的状态时，双击 **Uninstall.bat**。手动安装的玩家换回备份字体即可。

## 更多信息

- [手动生成与安装教程](MANUAL.zh-CN.md)
- [资源来源与致谢](SOURCES.md)
- [更新日志](CHANGELOG.md)
- [兼容性与验证记录](VERIFIED.md)
- [第三方资源说明](THIRD_PARTY_NOTICES.md)

已在 Steam Ultimate Edition 实测双语剧情字幕和对话选项。Windows 一键安装器目前为测试版，欢迎通过 GitHub Issues 反馈问题。
