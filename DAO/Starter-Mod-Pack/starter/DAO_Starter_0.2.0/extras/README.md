# extras（不进 Git 仓库）

发布包里这个文件夹放的是第三方或游戏本体文件，GitHub 仓库里不包含它们：

| 子文件夹 | 文件 | 来源 |
|---|---|---|
| `4GB主程序/` | `DAOrigins.exe`（未加密版，SHA-256 `b042358a…94f9`） | Nexus Mods 5989；EA 游戏本体文件，**不可公开分发** |
| `3DM混合字体/` | `fonts_en-us.gfx`（SHA-256 `56adcf89…60d3`） | 基于 3DM 汉化字体在本机制作 |
| `FtG_UI_Config/` | `FtG_UIMod_Config.exe`（SHA-256 `da409f52…3c34`）及同目录 Qt4 / MinGW 运行库、手册 | Nexus Mods 73，FtG UI Mod 2.1 主文件；整个文件夹一起放，缺 dll 打不开 |
| `4GB备用工具/` | `4gb_patch.exe` | 作者收藏，来源未核实；仅供「4GB 高级选项 → 路径 A」 |
| `模组原版说明/` | 各模组作者的 readme | 随各原包附带 |
| 根目录 | `Dain额外选项_未启用.zip` | Nexus Mods 4384 的 Extras 与兼容补丁，未做成组件，默认不安装 |
| `自动高亮与自动前进/` | `automove_stickyhighlights_*.exe`、`readme.txt` | Slomer，Better Sticky Highlights and AUTOMOVE |

打包发布前把这些文件放回对应位置，见 `docs/RELEASE_PACKING.md`。
