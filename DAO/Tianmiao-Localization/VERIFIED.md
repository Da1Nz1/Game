# 验证记录 / Verification

2026-12-06：本地 ZIP 完整性检查通过（两个压缩包各 81 个文件，其中 79 个位于 override，另含说明与字体许可）。对 79 个配对游戏资源计算 SHA-256，只有 `core_en-us.tlk` 与 `singleplayer_en-us.tlk` 不同。以下哈希对应原始 ZIP；2026-12-06 核对 GitHub Release API，两个已发布附件的 SHA-256 与字节大小均与原始记录完全一致。

Both local ZIP archives passed integrity checks. Of 79 paired override resources, only the two TLK files listed above differ. On 2026-12-06, GitHub Release API asset digests and byte sizes were checked and matched both supplied local ZIPs exactly.

| 发布附件 / Release asset | Bytes | SHA-256 |
| --- | ---: | --- |
| DAO_Tianmiao_1.05_Font_Enhancement_v1.0.zip | 40981299 | `78e1822f767b871107d70530372a30356c8980e55fd4b96b0d4a5491eae12d5b` |
| DAO_Tianmiao_1.05_Bilingual_v1.0.zip | 44737376 | `cc0e26d430c072eec876675575951e361599ea6a5b4b37bfcb1bf2827318647a` |

随包说明记录了 65,865 条对照文本及 16 个补齐字符；本次未独立复核文本条目数或字库字符数，也未运行游戏。建议测试营地长对白、多个回答选项、不同分辨率与 FtG UI 设置。

The counts of 65,865 bilingual entries and 16 added characters are taken from the supplied guides and have not been independently recounted in this documentation update. In-game rendering has not been tested here.
