# Dragon Age: Origins — Bilingual Hybrid Font

English | [简体中文](README.zh-CN.md)

Enjoy English–Chinese dialogue with the original Dragon Age typography. This mod preserves the game's English glyphs and uses LXGW WenKai Medium for Chinese, building on the 3DM bilingual patch.

## Quick start

1. [Download the project ZIP](https://github.com/Da1Nz1/Game/archive/refs/heads/main.zip), extract it and open `DAO/Bilingual-Hybrid-Font`.
2. Download the [3DM bilingual patch](https://pan.baidu.com/s/1I3HUp8PkE1rSo94qdj_-Eg?pwd=bm24) (code: **bm24**). Extract `3DMv3_ChineseSimplified_English_1.2` and place its `3DM` folder next to `Install.bat`. Skip this step if the original patch is already installed. Use the localization resources, not the bundled executable replacements.
3. Download [LXGW WenKai Medium](https://github.com/lxgw/LxgwWenKai/releases) and place `LXGWWenKai-Medium.ttf` next to `Install.bat`.
4. Close the game, double-click **Install.bat**, and follow the prompts. Launch the game in English.

The installer finds the game and Documents folders, generates the hybrid font locally and backs up the previous state. No system Python installation is needed; the first run downloads a portable runtime and fontTools. If you have the exact reference hybrid GFX, place it next to the installer as `fonts_en-us.gfx` to skip generation.

## Optional

Use [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73) to adjust subtitle and response sizes to your preference. Resolution scaling is useful for bilingual text.

To restore the previous installation, run **Uninstall.bat**. If you installed the font manually, replace it with your backup.

## More information

- [Manual generation and installation](MANUAL.md)
- [Sources and credits](SOURCES.md)
- [Version history](CHANGELOG.md)
- [Compatibility and verification](VERIFIED.md)
- [Third-party notices](THIRD_PARTY_NOTICES.md)

Dialogue and response rendering have been tested on Steam Ultimate Edition. The one-click Windows installer is a beta; please report any problems through GitHub Issues.
