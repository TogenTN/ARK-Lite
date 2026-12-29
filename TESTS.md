# ARK Lite 2.8 Beta 3 · Test results

[Home](README.md) · [Русский](TESTS.ru.md) · [Windows builds](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml)

The [Ascended server test](docs/Ascended.md#dedicated-server-check) used an isolated server copy. A fresh map write was observed before the process exited. The original server data was unchanged. The automated tests also exercise partial writes, wrong maps, cancellation, admin credentials and failed saves. They cannot establish that a friend can connect from another PC.

The [Ascended update trials](docs/Ascended.md) used copies and local test data. The figures below come from the earlier **2.6 Beta 1** tests.

## What we checked

The Windows ZIP and the executable inside it matched the hashes recorded by GitHub Actions. The updater found the release, unpacked it and verified all six internal checksums. All 137 files in the bundled source archive matched the [release commit](https://github.com/TogenTN/ARK-Lite/commit/0bf37c154b9c6f899477c252aa3b9fa36eba1dd0).

| Check | Result |
| --- | --- |
| Launcher interface | 434 checks passed |
| Localization | 4,517 checks across 585 screens in five languages |
| Evolved mod manager | 51 checks passed |
| Ascended and download with compression | 67 checks passed |

The Evolved download test passed 133 assertions using synthetic data and local copies of game files. We tested Workshop search and public metadata without changing Steam subscriptions.

## Ascended · Four sample files

We passed local Steam blocks through the downloader and resumed after an interruption. Four files totaling **8.97 GB** used **8.56 GB** on disk. Their SHA-256 hashes matched the originals. This sample is too small to predict savings for a full installation.

<details>
<summary><strong>How updates affected compression</strong></summary>

Comparison of cached Ascended manifests for build 27640054 and its predecessor found 45 changed files totalling 319,275,795,723 bytes. Optional maps accounted for 114,506,593,768 bytes. Steam's staging counter matched the file total. That counter measures work and does not establish peak storage. Replacing a compressed test file and modifying a compressed copy both cleared WOF compression. Repacking the replacement retained the updated contents.

</details>

## Evolved · One installed game

**226.38 GB saved.** Two read-only checks on 28 December 2026 agreed to the byte. This was ARK: Survival Evolved 358.25, the `preaquatica` branch, Steam build `19239750`, on Windows x64 and NTFS with 4,096-byte clusters. The game was already compressed. The uncompressed side is calculated from the same files. We did not decompress a live installation or take a separate measurement before compression.

| Scope | Estimated uncompressed | Current size | Space saved |
| --- | ---: | ---: | ---: |
| Steam game files | 465.41 GB | 239.03 GB | 226.38 GB (48.64%) |
| Entire ARK folder | 468.37 GB | 242.00 GB | 226.38 GB (48.33%) |

The launcher rounds 48.64% to 49% in a whole-percent display. In binary units the Steam figures are 433.44 GiB and 222.61 GiB. That is where the rough “430 to 220” comparison comes from. The folder also includes saves, mods and other local files. Space savings depend on your content and compression settings.

![Whole-folder size report from the launcher, using the measured example](docs/en/size.png)

<details>
<summary><strong>How to check the numbers</strong></summary>

- Steam reports 465,405,461,158 bytes. ARK Lite scanned 80,354 eligible files, skipped none for access errors and calculated 226,377,715,712 bytes saved. Subtracting this from the Steam size gives 239,027,745,446 bytes. The Steam manifest alone does not track Windows compression.
- The independent [folder inventory](scripts/Measure-Ark.ps1) counted 130,040 files, zero errors and zero skipped links. The files contain 468,132,638,206 logical bytes. Rounding each file to a cluster gives 468,374,859,776 bytes before compression. The measured allocation is 241,997,144,064 bytes after compression. Both calculations give exactly 226,377,715,712 bytes saved.
- The [folder measurement](ArkLite/SpaceReport.cs) uses Windows [GetCompressedFileSizeW](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getcompressedfilesizew) and rounds by cluster. It counts paths, skips reparse points, and does not measure filesystem metadata, alternate streams or other folders. Sparse files or multiple hard links can affect the result.
- In ARK Lite, choose **My game → Measure folder**. Alternatively, close ARK, wait for Steam to finish updates, and run this in PowerShell 7 from the source folder with your own ARK path.

```powershell
.\scripts\Measure-Ark.ps1 -GamePath 'D:\SteamLibrary\steamapps\common\ARK'
```

Use the same folder and units for both readings. Compressing a game changes its allocation on disk. Its normal file lengths remain the same.

</details>

## FPS and load times

We haven't recorded matching runs before and after compression. Disk savings alone cannot tell you how fast a map will load or whether frame rates will change.

<details>
<summary><strong>Run a comparison in ARK Lite</strong></summary>

Use the same save, map, build, mods, resolution and settings. Start a fresh game process between runs. Keep cold and warm starts separate. Avoid decompressing your only working installation just for a test.

In **Tools → In-game test**, mark loading with **Ctrl + Shift + F8** twice. If the shortcut is busy, use the launcher buttons. Each run measures the game folder, manual load time and the largest working set sampled every 250 ms over 30 seconds. With the optional [PresentMon console](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) enabled, FPS uses the busiest swap chain for the selected game process. It divides the number of present intervals by their total duration. Fewer than 30 valid intervals or less than 20 seconds of intervals yield a blank reading.

The launcher compares the selected map, game branch and build, recorded graphics settings and installed mod IDs. Check the actual save, server, mods in use, camera position and cache state yourself. The local PNG omits paths, account names and server addresses. The test does not decompress a live installation.

</details>

## Still to test

- A full installation with Steam Guard QR sign-in, Steam recognition and the first launch of The Island.
- Joining a local dedicated server through Radmin VPN and checking friend visibility on two separate PCs.
- The peak amount of free space required during a real Ascended update.

[Share your measurements][results] · [Report a problem][bug] · [Full development test log](https://github.com/TogenTN/ARK-Lite/blob/v2.6.0-beta.1/TESTS.md)

[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.8%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.8%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
