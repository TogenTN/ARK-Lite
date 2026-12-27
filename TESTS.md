# ARK Lite 2.3 Beta 1 · Test report

[Back to ARK Lite](README.md) · **English** · [Русский](TESTS.ru.md)

**What the tests show.** Express skipped smaller files and used less time in the median run at the 2 MiB threshold on both test drives. Full compression was faster on the NVMe drive and slower on the SATA SSD in these runs. We have not measured a complete real ARK installation with 2.3.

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

For the test implementation, open `ArkLite-Source.zip` inside the [Windows download](https://github.com/valeraboiko228-ux/ARK-Lite/releases/download/v2.3.0-beta.1/ARK-Lite-2.3-Windows-x64.zip) and see `Tests/Perf23.cs`, `Tests/Plan23.cs` and the build instructions in the source README. The test environment was Windows x64 on NTFS.

</details>

## What else passed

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

[Share a compression result](https://github.com/valeraboiko228-ux/ARK-Lite/issues/new?title=%5B2.3%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.) · [Report a problem](https://github.com/valeraboiko228-ux/ARK-Lite/issues/new?title=%5B2.3%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.)

Please keep account details, paths, IP addresses, invitation codes, QR images and private logs out of public issues.
