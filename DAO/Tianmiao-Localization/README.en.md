# Dragon Age: Origins — Tianmiao 1.05 Localization Enhancements

[简体中文](README.md) · English | [Dragon Age: Origins](../) · [Game](../../)

Two alternative editions based on the refined Tianmiao 1.05 Chinese translation, pairing original English glyphs with LXGW WenKai.

**[Download v1.0 (pre-release)](https://github.com/Da1Nz1/Game/releases/tag/DAO_Tianmiao_1.05_Enhanced_v1.0)** · Windows · English language slot · Manual installation

[Font Enhancement Edition ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Font_Enhancement_v1.0.zip) · 39.1 MiB  |  [Bilingual Edition ZIP](https://github.com/Da1Nz1/Game/releases/download/DAO_Tianmiao_1.05_Enhanced_v1.0/DAO_Tianmiao_1.05_Bilingual_v1.0.zip) · 42.7 MiB

## Editions

| | Font Enhancement Edition | Bilingual Edition |
| --- | --- | --- |
| Origins campaign and shared dialogue | Refined Chinese translation | Tianmiao Chinese above the original English |
| Awakening and DLC-specific text | Refined Chinese | Refined Chinese |
| Typography | Original English glyphs + LXGW WenKai | Same |
| Maps and intro assets | Retained | Retained |
| ZIP size | 39.1 MiB | 42.7 MiB |

According to the included guide, the Bilingual Edition contains 65,865 bilingual entries in the Origins campaign and shared dialogue resources, including spoken dialogue, player responses and some cutscene dialogue. It is not a fully bilingual edition of every expansion and DLC.

Both editions add 16 characters to the font for this translation. The credits entry (ID 443759 in the Feastday Gifts text table) uses the Chinese job title from Tianmiao 1.0.

## Installation

1. Download one edition from the release **Assets** (not Source code), close the game and extract the ZIP.
2. Locate `BioWare\Dragon Age\packages\core\override` in Documents. Move existing 3DM or Tianmiao localization folders to a backup outside override. Back up individually installed localization files if necessary.
3. Copy the entire `Tianmiao105_Font` or `Tianmiao105_Bilingual` folder from the extracted override folder into the game's override directory.
4. Set the game text language to English and enable dialogue subtitles.

Install only one edition; do not combine it with another localization. To switch or uninstall, close the game, remove the current edition from override and restore your backup or install the alternative.

## Verification & documentation

Both local ZIP archives passed integrity checks. Of the 79 paired game resource files, only `core_en-us.tlk` and `singleplayer_en-us.tlk` differ. In-game rendering, wrapping and long response lists still require testing at your own resolution and UI settings.

[FAQ](FAQ.md#english) · [Release notes](RELEASE_NOTES.md) · [Changelog](CHANGELOG.md) · [Credits](SOURCES.md) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Verification](VERIFIED.md) · [Report an issue](https://github.com/Da1Nz1/Game/issues)
