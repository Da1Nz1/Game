# Local font generation

English | [简体中文](BUILD.zh-CN.md)

This is the alternative to the offline release. The v1.1 tools in this source directory build the hybrid font locally from your own game and font files.

1. Download the [repository ZIP](https://github.com/Da1Nz1/Game/archive/refs/heads/main.zip), extract it and open `DAO/Bilingual-Hybrid-Font`.
2. Obtain the original 3DM bilingual v1.2 patch from [Sources](SOURCES.md). Extract the `3DM` folder next to `Install.bat`, unless the unmodified patch is already installed. Use localization assets only, not executable replacements.
3. Download the non-monospaced `LXGWWenKai-Medium.ttf` from the [official font releases](https://github.com/lxgw/LxgwWenKai/releases) and place it next to `Install.bat`.
4. Launch the game once and close it. Back up your existing overrides, then double-click `Install.bat` and follow the prompts.

The v1.1 source installer downloads a portable Python runtime and fontTools on first use; no system Python installation is required. This is separate from the offline v1.2 release, whose scripts are included in its ZIP. Windows end-to-end testing is pending. For manual generation see [MANUAL.md](MANUAL.md).

[Back to project](README.en.md)
