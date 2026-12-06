# Dragon Age: Origins — Bilingual Hybrid Font v1.0

English | [简体中文](MANUAL.zh-CN.md) | [Project home](README.en.md)

This guide documents the original v1.0 manual workflow. For the current offline installer, see the project home.

Restore the original English Nogard and Dragon Text glyphs while using LXGW WenKai Medium for Chinese in the existing 3DM English–Simplified Chinese bilingual patch. This is a font enhancement, not a translation or gameplay mod.

## Installation

1. Close the game. Back up your saves (`Documents\BioWare\Dragon Age\Characters`) and override folder outside the game resource directories. Remove any competing localization using its own uninstall instructions; keep unrelated mods.
2. Obtain the `3DMv3_ChineseSimplified_English_1.2` bilingual patch (see [sources](SOURCES.md)). Press Win+R, enter `shell:Personal`, then open `BioWare\Dragon Age\packages\core\override`. Copy the complete `3DM` folder there. Use only text and font resources, not bundled executable replacements. Launch in English/en-us and confirm bilingual text, then exit.
3. Download this repository via Code → Download ZIP, extract it, and open `DAO/Bilingual-Hybrid-Font`. In Steam, right-click the game → Manage → Browse local files. Copy `packages\core\data\guiexport.erf` into that working folder. Copy the **unmodified** 3DM `override\3DM\Language\fonts_en-us.gfx` there too.
4. Download the non-monospaced `LXGWWenKai-Medium.ttf` from the [official releases](https://github.com/lxgw/LxgwWenKai/releases). Put it in the same folder and install [Python 3](https://www.python.org/downloads/windows/). In File Explorer, enable file extensions and type `cmd` into the folder address bar.
5. Run:

```cmd
py -m pip install fonttools
py dao_hybrid_font_builder.py guiexport.erf fonts_en-us.gfx LXGWWenKai-Medium.ttf
```

If only `python` is available, replace `py` with `python`. The output is `hybrid_output/fonts_en-us.gfx`. The builder never modifies the game files. Rename an existing output folder before rebuilding, or use `--out hybrid_output_v2`.

6. Back up the installed 3DM font **outside** override. Copy the generated GFX into `override\3DM\Language` and replace only `fonts_en-us.gfx`. Preserve all TLK and DLC files. Launch the game.

If you already have the generated GFX with the relevant permissions, skip the generation steps; Python is not needed to install it.

## Optional UI settings

With [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73), open Cutscenes and set subtitle size to 24 and response size to 20. Enable resolution scaling and show subtitles at bottom; keep other settings unchanged. Save All and restart. Adjust sizes for your screen.

## Uninstall and troubleshooting

Restore the backed-up 3DM font to undo the change. To return to English only, move the entire 3DM folder outside override and check for other localization files. Do not remove unrelated mods. If squares or unchanged text appear, check the exact filename, path and competing font overrides. Reduce subtitle size if text clips. Restore the old font if crashes occur; this is not a crash fix.

## Compatibility and rights

NPC dialogue and player responses were tested on Windows Steam Ultimate Edition with FtG UI Mod. DLC and all UI screens have not been exhaustively tested. The original bilingual separator and wrapping remain unchanged. No game archives, translation assets, TTF or generated GFX are distributed here; their redistribution permissions have not been fully confirmed. See [sources and credits](SOURCES.md) and [verification](VERIFIED.md). Unofficial fan project, not endorsed by BioWare or EA.

[Back to DAO](../)
