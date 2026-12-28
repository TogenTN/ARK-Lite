# ARK Lite · Test report

[Back to ARK Lite](README.md) · **English** · [Русский](TESTS.ru.md)

## 2.6 Beta 1 checks

The Evolved download test passed 133 assertions using a mixture of synthetic data and copies of local game files. Workshop metadata and search were checked against Steam without changing subscriptions. The mod manager suite passed 51 assertions. The Ascended suite passed 67 checks including sparse streams, an interrupted transfer, retry after a bad block, a changed package and a restore. Five languages passed a 585-screen layout run.

The Ascended sample replay on Windows used four existing files fed through the Steam chunk reader. After an interruption, verified blocks were reused. 8,972,917,788 logical bytes occupied 8,564,838,400 allocated bytes. SHA-256 results matched the source data. This is a sample, not a whole-game forecast. A full authenticated download and first launch through Steam have not been tested.

Comparison of cached Ascended manifests for build 27640054 and its predecessor found 45 changed files totalling 319,275,795,723 bytes. Optional maps accounted for 114,506,593,768 bytes. Steam's staging counter matched the file total. That counter measures work and does not establish peak storage. Replacing a compressed test file and modifying a compressed copy both cleared WOF compression. Repacking the replacement retained the updated contents.

## One real installation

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
- In ARK Lite 2.5, choose **My game → Measure folder**. Alternatively, close ARK, wait for Steam to finish updates, and run this in PowerShell 7 from the source folder with your own ARK path.

```powershell
.\scripts\Measure-Ark.ps1 -GamePath 'D:\SteamLibrary\steamapps\common\ARK'
```

Use the same folder and units for both readings. Compressing a game changes its allocation on disk. Its normal file lengths remain the same.

</details>

## FPS and map loading

**No paired gameplay measurements are available yet.** These are expectations for planning. The storage result above does not predict an FPS increase or a percentage reduction in loading time.

| Metric | Before compression | After compression |
| --- | --- | --- |
| Average FPS in a loaded scene | No recording | Expect roughly similar FPS if the GPU is the limit. CPU load and asset streaming may change frame times. |
| Time to load The Island | No recording | Allow the usual loading time. A smaller read can help on a slow drive, while decompression costs CPU time. |

For example, if a scene normally runs at 60 FPS, roughly 60 FPS is a reasonable starting assumption under the same GPU limit. This example is illustrative. Windows [decompresses files as they are read](https://learn.microsoft.com/windows/win32/api/wofapi/nf-wofapi-wofsetfiledatalocation). The launcher can be closed during play.

For a matched test, use one local save, the same build, mods, resolution, graphics settings and frame cap. Restart the game between runs. Keep cold and warm runs separate. Time from confirming **The Island** to the first controllable frame. Record FPS for the next 60 seconds on the same route. Compare the median of at least three runs per state. Include your drive, CPU and GPU. There is no need to expand your only working copy just to provide data.

## 2.5 Beta 1 checks

A second folder scan with 2.5 on 28 December 2026 counted 130,040 files with no skips. Updated saves changed the totals to 468,375,257,088 bytes estimated without compression and 241,997,541,376 bytes on disk. The difference was still **226,377,715,712 bytes (48.33%)**. We have no paired FPS or load time measurements.

| Test | Result |
| --- | --- |
| Interface | 402 interaction checks and 100 previews in each of five languages. No clipped text flagged. Screenshots use sample crash, update and comparison data. |
| 2.5 logic | 139 checks, including storage history, recent worlds, mod detection, legacy settings, rate presets and crash hints. |
| Automatic backups | Tested count and size limits, cancelled or oversized copies, modified archives and paths over 260 characters. Manual copies and other worlds remained intact. |
| Update and rollback | Tested locked files, mismatched checksums and a failed rollback receipt write. Two isolated test builds using the same updater switched forward and back. Both restarted with the correct version and all seven files. |

We also checked real settings and local save detection without launching ARK or a server. No Steam sign-in or future GitHub release was involved. The shortcut remembers a request to connect. Only ARK can confirm that a player joined.

Startup checks warn below 2 GiB of available memory or 5 GiB of free space on the game drive. These are advisory thresholds. Mod checks use the selected profile or active IDs in the client configuration. Crash hints use limited portions of recent local logs. Only the reviewed timestamp is stored. A hint may be wrong.

## 2.4 Beta 2 checks

The UI tests open **About and licenses** from Help in English, Russian, Ukrainian, Spanish and Chinese. They check the title and Updates against the running build, check the header badge and confirm that a simulated newer release enables the install button.

The updater tests read sample GitHub feeds in both orders. They check that Beta 1 can find Beta 2 under its own tag and that Beta 2 does not offer itself. The Windows build also runs the compression, package and layout tests before release.

## 2.4 Beta 1 checks

The 2.4 read-only scan reproduced the totals above. Files grouped by base game, maps, mods and saves added up to exactly 241,997,144,064 bytes. Classification uses paths, so common assets count toward the base game and the sizes are different from Steam depot downloads.

| Local test | What was checked |
| --- | --- |
| NTFS compression | A new target ignores old savings. After stopping part way through, a fresh scan credits files already processed. Processing stopped at the target. After decompression all seven test files matched their original hashes. |
| Updates | Version and beta ordering, the public release list, host checks, missing and mismatched hashes, extra files, duplicate names, path traversal and prevention of overwrites. |
| Friends and hosting | Two launcher clients on one PC, lobby consent, version and mod comparison, a larger set requiring an invitation, local command validation and a backup restore using test saves. |
| In-game test | Synthetic frame intervals, missing FPS, comparison warnings, PNG encoding and graphics preset rollback. No game session was recorded. |
| Interface | 349 interaction checks and 85 screens in each of five languages. The layout checker flagged no clipping. |

On an SSD, an exploratory test processed the same 339 generated files (778.8 MiB) three times per version. Median time to recheck an already compressed set went from 56.6 ms to 31.1 ms. Compression itself varied from 1.658 to 2.017 s in 2.3.1 and from 1.530 to 6.530 s during 2.4 development. Both saved 356,560,896 bytes and checked all 339 hashes. This small test gives no reliable speedup for a full installation.

### Collect your own comparison

In **Tools → In-game test**, mark loading with **Ctrl + Shift + F8** twice. If the shortcut is busy, use the launcher buttons. Each run measures the game folder, manual load time and the largest working set sampled every 250 ms over 30 seconds. With the optional [PresentMon console](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) enabled, FPS uses the busiest swap chain for the selected game process. It divides the number of present intervals by their total duration. Fewer than 30 valid intervals or less than 20 seconds of intervals yield a blank reading.

The launcher compares the selected map, game branch and build, recorded graphics settings and installed mod IDs. Check the actual save, server, mods in use, camera position and cache state yourself. The local PNG omits paths, account names and server addresses. The test does not decompress a live installation.

## 2.3.1 checks

The local Windows build passed 71 file and compression checks, 316 interface checks and 3,126 localization checks. We reviewed 360 screen and language combinations with zero layout warnings. The packaged executable also passed `--self-check`. [Build instructions](BUILD.md) · [Current Windows builds](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml).

## Earlier 2.3 Beta 1 tests

**Compression time.** Express skipped smaller files and used less time in the median run at the 2 MiB threshold on both test drives. Full compression was faster on the NVMe drive and slower on the SATA SSD in these runs. We have no end-to-end timing for a full real installation.

## Compression results

All runs used the same 339 synthetic files (778.8 MiB). Times are medians of three runs per drive and mode. Each threshold includes files exactly at the stated size.

| Version and mode | Files processed | Data processed | Space saved | NVMe | SATA SSD |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2.2 Fast | 339 | 778.8 MiB | 340.0 MiB | 1.252 s | 6.491 s |
| 2.3 Full, Fast | 339 | 778.8 MiB | 340.0 MiB | 0.996 s | 11.208 s |
| 2.3 Express ≥ 2 MiB | 57 | 717.0 MiB | 313.5 MiB | 0.741 s | 1.419 s |
| 2.3 Express ≥ 8 MiB | 9 | 532.0 MiB | 232.7 MiB | 0.620 s | — |
| 2.3 Express ≥ 32 MiB | 6 | 472.0 MiB | 206.5 MiB | 0.879 s | — |

A dash means we did not run that combination. This sample fits in the system cache. Real games have different file sizes, data and background I/O. These numbers cannot predict how long your installation will take. The higher threshold did not always finish sooner.

<details>
<summary><strong>All timings and method</strong></summary>

Seconds per run, in run order for SATA and sorted by time for NVMe.

| Mode | NVMe | SATA SSD |
| --- | --- | --- |
| 2.2 Fast | 1.143 / 1.252 / 1.665 | 3.815 / 6.491 / 13.335 |
| 2.3 Full, Fast | 0.942 / 0.996 / 1.695 | 11.208 / 1.471 / 17.701 |
| Express ≥ 2 MiB | 0.740 / 0.741 / 0.847 | 6.564 / 1.419 / 1.388 |
| Express ≥ 8 MiB | 0.545 / 0.620 / 0.678 | — |
| Express ≥ 32 MiB | 0.799 / 0.879 / 0.919 | — |

The timed portion of `ChangeAsync` includes XPRESS4K, journaling and the built-in content checks. Generating the sample, the initial scan and the final independent verification are outside the timer. After each run, SHA-256 matched for all 339 files, including skipped files.

The NVMe comparison used isolated test copies that restricted processing to a synthetic folder and checked the dummy game file in place of the normal running-game check. The SATA comparison used the standard process check. The Windows release keeps that standard check for both ARK and its dedicated server.

See [the benchmark](Tests/Perf23.cs), [regression checks](Tests/Plan23.cs) and [build steps](BUILD.md). The original test environment was Windows x64 on NTFS.

</details>

## Other checks from 2.3 Beta 1

| Area | Checks |
| --- | ---: |
| Drive selection, thresholds, restarts, size accounting, journal and decompression | 65 |
| Interface interactions | 307 |
| Localization, including 350 layouts in five languages | 2,980 |
| Friends, using two clients on one PC | 74 |
| Local network protocol | 14 |
| Progress, pause and metadata | 39 |
| Invitations, profiles and resuming work | 74 |
| Settings, backup and related utilities | 68 |
| Local tools | 8 |
| Simulated installation and file processing | 72 |

The stop and resume tests used a synthetic installation. Lowering the threshold preserved compressed files. We compared checksums after compression and again after decompression. We also corrected disk space accounting for files whose size does not align with the file system allocation unit.

## Real-world tests still needed

- Install ARK from Steam and check the selected branch. Start The Island, load a save and launch again from Steam with ARK Lite closed.
- Record folder **Size on disk** before and after a normal compression run. Check how a Steam update affects the files. Leave your only working installation compressed if that is how you play.
- Test QR sign-in and the full handoff to Steam separately.
- Test friend visibility, accepting an invite and joining a local dedicated server through Radmin from two different PCs.

[Share a compression result](https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.6%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.) · [Report a problem](https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.5%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.)

Please keep account details, paths, IP addresses, invitation codes, QR images and private logs out of public issues.
