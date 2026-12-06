# extras（不进 Git 仓库）

发布包里这个文件夹放的是第三方或游戏本体文件，GitHub 仓库里不包含它们：

| 子文件夹 | 文件 | 来源 |
|---|---|---|
| `4GB主程序/` | `DAOrigins.exe`（未加密版，SHA-256 `b042358a…94f9`） | Nexus Mods 5989；EA 游戏本体文件，**不可公开分发** |
| `3DM混合字体/` | `fonts_en-us.gfx`（SHA-256 `56adcf89…60d3`） | 基于 3DM 汉化字体在本机制作 |
| `自动高亮与自动前进/` | `automove_stickyhighlights_*.exe`、`readme.txt` | Slomer，Better Sticky Highlights and AUTOMOVE |

打包发布前把这些文件放回对应位置，见 `docs/RELEASE_PACKING.md`。
