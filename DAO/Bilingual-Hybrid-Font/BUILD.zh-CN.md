# 本地生成指南

[English](BUILD.md) | 简体中文

如果希望自行生成字体而非使用离线整合包，可以使用本源码目录中的 v1.1 工具。

1. [下载仓库 ZIP](https://github.com/Da1Nz1/Game/archive/refs/heads/main.zip)，解压后进入 `DAO/Bilingual-Hybrid-Font`。
2. 从[资源来源](SOURCES.md)获取原始 3DM 双语 v1.2，解压，将 `3DM` 文件夹放到 `Install.bat` 旁边。若已安装未修改的原补丁，可跳过此步。仅使用汉化资源，不运行附带的 EXE。
3. 从[霞鹜文楷官方发布页](https://github.com/lxgw/LxgwWenKai/releases)下载非等宽 `LXGWWenKai-Medium.ttf`，放在同一目录。
4. 至少启动一次游戏后退出，备份现有 override，再双击 `Install.bat`，按提示操作。

v1.1 源码安装器首次运行会下载便携 Python 及 fontTools，不需要安装系统 Python。它与 v1.2 离线整合包不同，后者的脚本随 ZIP 附带。Windows 完整流程尚待实测。手动生成请见[详细教程](MANUAL.zh-CN.md)。

[返回项目](README.zh-CN.md)
