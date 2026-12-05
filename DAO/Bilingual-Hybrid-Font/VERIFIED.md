# Verification / 验证记录

Windows Steam Ultimate Edition, 3DM bilingual v1.2, FtG UI Mod. NPC dialogue and responses tested in-game. / 已实测 NPC 字幕及玩家选项；未全面验证 DLC 和其他界面。

Reference build / 实测成品（not included / 未附成品）:
- 19,653,860 bytes
- SHA-256: `56adcf89b3f7bfc9175d24068aaa10ffbd9a908ddcbfddff93da52b3ccd160d3`
- Two original DefineFont3 sets of 740 glyphs each, hybrid 14,479 per set. / 原版每套 740 字形，混合版每套 14,479 字形。
- Original glyphs, metrics, advances and kerning retained; prior 3DM codepoints covered. / 保留原字形、度量及字距，覆盖旧字库编码。
- Fallback / 补缺: U+302E, U+302F, U+3031, U+3032.

Check with PowerShell: `Get-FileHash .\fonts_en-us.gfx -Algorithm SHA256`. Different TTF versions can produce different hashes. / 不同字体版本生成的哈希可能不同。
