# 验证记录 / Verification

## v1.1（2026-12-07）

v1.1 附件替换了同一发布页（`DAO_Tianmiao_1.05_Enhanced_v1.0`）中的 v1.0 附件，下载链接所在页面不变。 / The v1.1 assets replace the v1.0 assets on the same release page (`DAO_Tianmiao_1.05_Enhanced_v1.0`).

| 发布附件 / Release asset | Bytes | SHA-256 |
| --- | ---: | --- |
| DAO_Tianmiao_1.05_Font_Enhancement_v1.1.zip | 40966252 | `1d8132a8a936161b8bd139c6c24f0ac8ea7811f77877eab708901430fe010bbb` |
| DAO_Tianmiao_1.05_Bilingual_v1.1.zip | 44587783 | `c65bc09e225b03043709110dc2fe18e6ac5e67f306d81cf27e0e5dd2031fac45` |

- 两个 ZIP 各 81 个文件（79 个位于 override，另含说明与字体许可）；字库、地图与片头资源与 v1.0 相同。 / Each ZIP has 81 files (79 in override plus guide and font license); font, map and intro assets are unchanged from v1.0.
- 71 个文本表逐一核对：条目数量与顺序和天邈原版完全一致，只替换文字。 / All 71 text tables were checked: entry count and order match the original Tianmiao tables exactly; only text was replaced.
- 中英对照版：约 111,100 条“English | 中文”，约 8,200 条英文、中文分段，约 1,400 条纯中文。英文取自游戏原版文本表；双语与否按 3DM v3 1.2 对应条目判定。 / Bilingual Edition: about 111,100 one-line entries, 8,200 paragraph entries and 1,400 Chinese-only entries. English text comes from the game's original tables; bilingual entries follow the matching 3DM v3 1.2 entries.
- 占位符核对：对照英文原版检查所有 `<…/>` 占位符，修正 12 处丢失或拼错的占位符。 / All `<…/>` placeholders were compared with the original English; 12 missing or misspelt placeholders were fixed.
- 实机：在主菜单、暂停菜单、技能页说明与对话界面检查显示正常。 / In game: main menu, pause menu, skill descriptions and dialogue screens displayed correctly.

## v1.0（2026-12-06）

本地 ZIP 完整性检查通过（两个压缩包各 81 个文件，其中 79 个位于 override，另含说明与字体许可）。对 79 个配对游戏资源计算 SHA-256，只有 `core_en-us.tlk` 与 `singleplayer_en-us.tlk` 不同。2026-12-06 核对 GitHub Release API，两个已发布附件的 SHA-256 与字节大小均与原始记录完全一致。

Both local ZIP archives passed integrity checks. Of 79 paired override resources, only the two TLK files listed above differ. On 2026-12-06, GitHub Release API asset digests and byte sizes were checked and matched both supplied local ZIPs exactly.

| 发布附件 / Release asset | Bytes | SHA-256 |
| --- | ---: | --- |
| DAO_Tianmiao_1.05_Font_Enhancement_v1.0.zip | 40981299 | `78e1822f767b871107d70530372a30356c8980e55fd4b96b0d4a5491eae12d5b` |
| DAO_Tianmiao_1.05_Bilingual_v1.0.zip | 44737376 | `cc0e26d430c072eec876675575951e361599ea6a5b4b37bfcb1bf2827318647a` |

v1.0 附件已从发布页移除，由 v1.1 替换。v1.0 中英对照版在游戏中存在对话选项上下重叠的问题，已在 v1.1 修正。 / The v1.0 Bilingual Edition had overlapping response lists in game; fixed in v1.1.
