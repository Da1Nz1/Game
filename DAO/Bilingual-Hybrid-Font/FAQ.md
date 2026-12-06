# FAQ — Frequently asked questions

English | [简体中文](FAQ.zh-CN.md) | [Project home](README.en.md)

## 1. I already use the Tianmiao Chinese localization. Can I switch?

Yes. Close the game, uninstall Tianmiao using its own uninstaller, launch the game in English to check that the old localization is gone, then close it and run `Install.bat`. There is normally no need to reinstall the game. If Chinese text remains, check for leftover localization files in the actual override directory. Back them up outside override rather than deleting unrelated mods.

## 2. What if I have no Chinese patch, or already have the 3DM bilingual patch?

The offline v1.2 release includes the bilingual text and hybrid font. A clean English installation can use it directly after launching the game once. If the matching original 3DM v1.2 patch is already installed, the installer replaces only its font. Other 3DM variants may need to be removed or backed up first. Do not mix localization patches.

## 3. Do I need Python, internet access or administrator rights?

Not for the offline v1.2 package. It uses Windows PowerShell and the bundled resources. Only fresh installations may need a RAR extraction tool. Download the named ZIP from the release's Assets, not the Source code ZIP, which contains the separate local builder.

## 4. The installer cannot find the correct folder. Is there a Plan B?

Yes — manual installation works without the batch files. The v1.2 offline installer uses the Windows Documents known folder; it does not search for Steam, EA app or GOG installation paths, and does not offer a custom path prompt.

First launch DAO once and exit. Press Win+R, type `shell:Personal` and press Enter. Look for:

```text
BioWare\Dragon Age\packages\core\override
```

If your Documents folder is redirected to OneDrive, a different drive or another location, use the actual Documents folder where the game stores its data (look for `BioWare\Dragon Age\Characters`, if you have a saved character, and the game-created folders). This is not the game's installation directory. If the game data root exists but override does not, create `packages\core\override` there. If there are multiple candidate folders, check which one the game actually updates before copying.

**Manual installation from the offline ZIP:**

1. Close the game, back up your existing override and remove conflicting localization patches. Keep backups outside override.
2. Extract the entire offline ZIP. If the matching 3DM bilingual patch is already installed, skip to step 4.
3. Extract `payload/3DMv3_ChineseSimplified_English_1.2.rar` using a tool that supports RAR. Find the `3DM` folder containing `Language` and `DLC`, and copy it into the actual override folder. If a different `3DM` folder already exists, back it up and move it outside override first; do not merge unknown versions.
4. Back up the existing `3DM\Language\fonts_en-us.gfx` outside override. Copy **`payload/fonts_en-us.gfx`** from the offline ZIP over that file. Keep all TLK files and the DLC folder intact.
5. The final path should be:

```text
<actual Documents>\BioWare\Dragon Age\packages\core\override\3DM\Language\fonts_en-us.gfx
```

Launch in English (en-us). Check dialogue and player responses. Do not put an extra `3DM` or archive-name folder inside the existing 3DM folder.

Manual installation does not create an installer uninstall record. Restore your own backup to revert it (see question 10).

## 5. RAR extraction failed or no 7-Zip/WinRAR was detected.

Use [7-Zip](https://www.7-zip.org/) or another tool that supports solid RAR archives to extract the RAR in `payload/`. Put its complete `3DM` folder beside `Install.bat` and retry; alternatively follow question 4. Keep the rest of the extracted ZIP intact. If extraction reports corruption or the installer reports a hash mismatch, download the release again rather than bypassing verification.

## 6. The game still shows only English, only Chinese, squares or the old font.

Check that the game language is English/en-us and that the actual override folder contains the expected 3DM structure. English-only text can indicate missing TLK files; old fonts or Chinese-only text can indicate competing overrides; squares can indicate missing or incorrect font resources. Check the exact filename (including hidden extensions) and ensure the hybrid GFX replaced the original. Move conflicting localization/font files outside override after backing them up. Do not empty override indiscriminately. Restart the game after changing resources.

If the installer reports "Competing overrides", use the paths it prints to identify possible conflicts. Some conflicts can also live in the game installation's own override directory; the offline installer does not scan it.

## 7. Will this affect my saves, mods or 4 GB patch?

The package changes localization and font resources only. It does not replace the game executable, change gameplay settings or intentionally edit saved games. Existing gameplay and bug-fix mods can normally remain; mods that supply TLK files, fonts or UI resources may conflict. Back up saves and overrides before changing localization. FtG UI Mod was used in our gameplay tests and can remain installed. Keep any existing 4 GB patch and other stability fixes.

## 8. The subtitles look too large, small or crowded.

Use [FtG UI Mod](https://www.nexusmods.com/dragonage/mods/73) if desired. In its Cutscenes settings, adjust Subtitles size and Responses size independently; choose what looks comfortable at your resolution. The hybrid font does not change the bilingual separator or force a different line layout. Long bilingual lines may wrap or clip in some interfaces.

## 9. Does this work with Awakening, DLC, GOG or EA app editions?

The supplied 3DM archive includes base-game, Awakening and DLC text resources. It does not unlock DLC you do not own. Dialogue and player responses were tested on the Windows Steam Ultimate Edition. Other editions using the same resource format and override layout may work, but have not been independently tested; neither has every DLC and UI screen. If automatic installation fails, try the manual method.

## 10. How do I uninstall or recover from a failed installation?

Close the game. If you used the offline installer, run `Uninstall.bat`. For an existing 3DM installation it restores the prior font; for a fresh installation it moves the installed 3DM folder outside override. It refuses to overwrite a modified font or remove a changed fresh-install folder.

The backup/record is stored in the actual Documents directory under:

```text
BioWare\Dragon Age\DAO_Hybrid_Offline_Backup
```

If you see "Backup exists", "No installer backup found", or a changed-file warning, do not delete recovery data or repeatedly run the installer. Inspect the backup and the existing 3DM folder first. A successful automatic uninstall archives the record in a `DAO_Hybrid_Restored_...` folder.

If you installed manually, restore the original backed-up GFX to return to the old bilingual font. To return to English only, move the entire 3DM folder outside override and check for other localization files. Restore other backups as needed. If a previous 3DM installation was replaced manually, restore its complete backup rather than merging versions.

## 11. The game crashes or Windows blocks the installer.

Restore the previous font or move the newly installed 3DM folder outside override and test the game again. This helps distinguish a localization conflict from an existing stability issue. The mod is not a crash fix. If security policy blocks the scripts, use the manual method instead of disabling protection. The v1.2 Windows installer is still a beta.

## 12. How can I report a problem?

Open an [issue](https://github.com/Da1Nz1/Game/issues) with your game edition, operating system, localization and UI mods, screen resolution, the installation method, and the exact error message or screenshot. Mention whether the issue persists with the original 3DM font. Remove personal usernames and paths from screenshots before posting.

[Sources & credits](SOURCES.md) · [Verification](VERIFIED.md)
