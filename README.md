# ARK Lite for ARK: Survival Evolved

**English** · [Русский](README.ru.md)　[![Windows build](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml)

**Compress ARK: Survival Evolved on Steam, check your disk space and host a local dedicated server for friends.** ARK Lite is an independent Windows launcher. After compression, close it and play from Steam as usual.

[**Download ARK Lite 2.5 Beta 1 for Windows x64**][download] · [Release notes][release] · [Checksums][sums] · [Source](ArkLite/) · [Build instructions](BUILD.md)

Windows 10 or 11 x64 · Local NTFS drive · Steam license for Survival Evolved

> **No Steam sign-in is required to compress an installed game, measure its folder or start a local server.** To play or install through Steam, sign in as usual in the Steam client. ARK Lite uses a Steam Guard QR code for the experimental staged download of the game and DLC, and for the optional built-in Steam server directory. ARK Lite never asks for your Steam password. [See the sign-in guide](docs/en/steam.png).

![ARK Lite 2.5 for Windows showing the game, local server, friends and compression controls](docs/en/home.png)

## New in 2.5 Beta 1

- **Resume** brings back the last server or world. For single-player, it shows which map to select in ARK. **Play** starts ARK normally. Click the name below Resume to remove the shortcut.
- **Before launch**, the launcher warns about low memory, low disk space or missing known mods. If the checks pass, you go straight to launch.
- **Tools → Diagnostics** explains a possible cause of a crash and suggests a next step. Recent crashes also get a small prompt on the home screen. Logs stay on the PC. [Example](docs/en/diagnostics.png).
- **History** compares full folder scans. Server rates now have four presets, scheduled backups have limits and launcher updates support rollback.

## How much space can you save?

On one large installation the **ARK folder used 242.0 GB on disk**. We estimate the same files would use 468.4 GB uncompressed. That saved **226.4 GB (48.3%)**. The launcher’s Steam-based figure rounds to 49%. Your result depends on the maps, mods and compression mode.

We expect similar FPS in a loaded, GPU-limited scene. Map loading can take more or less time depending on your drive and CPU. We have no paired gameplay measurements yet. [See the exact numbers, method and FPS notes](TESTS.md).

❤️ **Enjoying ARK Lite?** [Leave a comment](https://github.com/TogenTN/ARK-Lite/issues/1) and tell me what helped. Even a quick “thanks” means a lot to me and keeps me motivated to improve the launcher.

## Compress an existing Steam installation

1. Extract the ZIP outside your ARK folder. Open `ArkLite.exe` and press **Ctrl + L** to switch between English, Русский, Українська, Español and 简体中文.
2. Close ARK and the server. Let Steam finish any updates. Choose **My game → Measure folder**. Select **Maps** to see which maps take up the most space.
3. Choose **Check and compress → Express → More files**. To free another 20 GB, enter `20` in **Extra space to free, GB**. Leave it blank to process all selected files. Check the estimate and choose **Start Express**.
4. Measure the same folder again, then launch ARK in Steam. [Share your result][results] if you like.

Saves, settings and executables are excluded from compression. Keep a separate backup if `ShooterGame\Saved` holds your only copy of a world. To undo compression, keep `steamapps\ArkLite-346110\compression-v1.tsv` and make room for the expanded files. Choose **All settings → Decompress**. Steam updates can replace compressed files.

**Installing for the first time?** Choose **Via Steam** and select the branch and maps you own. The experimental QR installation still needs a full end-to-end test. The download includes no game files or DLC. ARK: Survival Ascended is unsupported.

[English quick start](docs/en/Start.txt) · [Русская инструкция](docs/ru/Start.txt) · [Previous release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.4.0-beta.2)

<details>
<summary><strong>Choose a compression mode and resume later</strong></summary>

| Preset | Files processed |
| --- | --- |
| **Express → More files** | Files at least 2 MiB in size. A good first pass. |
| **Express → Large files** | At least 8 MiB. Fewer files to process. |
| **Express → Largest files** | At least 32 MiB. Leaves more files for later. |
| **Full compression** | All remaining eligible files, including smaller ones. |

![Express mode with the selected file count, time estimate and optional space target](docs/en/express.png)

Express uses XPRESS4K. Hover over a preset for its precise threshold. **Pause** keeps a job open. After **Stop compression**, choose **Resume compression** to check the files on disk. Already compressed files are skipped. Resume with the same settings to count savings from the interrupted job toward your goal.

The first estimate uses a broad range. A successful run can calibrate the next estimate on the same drive, mode, threshold and workload setting. A target stops processing after the file that reaches it. The result may be a little higher, or lower if there are no more eligible files.

</details>

<details>
<summary><strong>Measure disk usage, map loading, FPS and memory</strong></summary>

**Tools → Disk usage** counts files inside the ARK folder. Shared assets count toward the base game. Workshop caches elsewhere in Steam stay outside this total.

Choose **Measure folder** before and after a Steam update. **History** keeps up to 12 full scans for this installation. Pick an earlier scan to compare with the latest one. A plus sign means growth and a minus sign means freed space. Incomplete scans stay out of history. [Example with sample data](docs/en/history.png).

![Disk breakdown for one measured ARK installation](docs/en/size.png)

**Tools → In-game test** records two runs. Start ARK, stay at the main menu and prepare the test. Press **Ctrl + Shift + F8** when map loading begins and again when you can move. Remain in the same scene for 30 seconds. The launcher samples peak process memory. Optional FPS capture uses [Intel PresentMon](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1), downloaded separately after confirmation. A dash means no reading. You can save a PNG locally and decide whether to share it.

Keep the same game build, save, settings and mods. **Tools → Graphics and FPS** offers three presets, a hardware recommendation and undo. Changing presets between tests makes the comparison less useful.

</details>

<details>
<summary><strong>Host a local server and restore a world</strong></summary>

Under **Server**, choose your map and save folder. Check the password and adjust XP, taming, harvesting and breeding rates before selecting **Host and play**. Players need matching game versions, maps and mods. Use **Change world** to see profiles, map previews, the last ARK Lite launch or save time and a shortcut to backups. Importing a BAT file reads supported options without running the script.

In **Rates and breeding**, choose **Solo**, **Friends**, **Hardcore** or **Fast growth**, or reset to 1×. Adjust any of the six values before saving. Your map, mods, passwords, solo bonuses and advanced settings stay in place.

Before launching an existing world, ARK Lite creates and checks a backup. You can enable 30-minute backups for one world while the launcher is open. Stop ARK and the server before restoring. A restore keeps the previous directory alongside the restored one.

Open **Tools → Saves** and choose limits. The default keeps up to 5 automatic backups within 10 GB. When the selected world changes, a new archive is created and verified first. If either limit is exceeded, the oldest scheduled copies of that world are removed. Manual backups, pre-launch backups and archives from 2.4 stay intact. Existing schedules keep their original behavior until you opt into limits. [Example](docs/en/backups.png).

![Server settings showing XP, taming, harvesting and breeding rates](docs/en/rates.png)

**World controls** uses RCON on the selected local server. Enable it under server security and block external access to the RCON port. Refresh players, disconnect a selected player after confirmation, save the world or set the time. Weather shortcuts depend on the map. Server support varies and these actions still need a live ARK test.

</details>

<details>
<summary><strong>Invite friends and sync mods through Steam</strong></summary>

For the friends list, join the same [Radmin VPN](https://www.radmin-vpn.com/) network. Open **Together → My code and friends → Enable friends**. Send your one-time code privately and check the request before accepting it. Friends can see your status while both launchers are open and visibility is enabled. Server sharing is optional.

Open **Friends → Lobby**. Joining shares your readiness, game version, selected map and up to 20 mod IDs with accepted friends. Leave the lobby or close ARK Lite to stop. For larger sets, use a full ARK Lite invitation. Select **Compare** to inspect a friend's setup. **Sync mods** opens the missing Steam Workshop pages individually. Choose **Subscribe** in Steam, wait for downloads, open ARK to install and refresh the list. Existing subscriptions stay intact.

![Lobby with demo contacts and a missing mod](docs/en/lobby.png)

The two-client test ran on one PC. A real connection between two PCs through Radmin still needs testing.

</details>

## Updates and build verification

**Moving to 2.5.** Extract the entire ZIP to a separate folder outside ARK. From 2.4 use **Settings → ARK Lite updates → Check now → Install side by side**. Close the older launcher and open the new `ArkLite.exe`. Keep your current ARK installation and compression.

**From 2.5 onward**, choose **Update and restart**. ARK Lite checks the GitHub archive digest, package files and version, then runs a self-check. It saves the current seven files for **Roll back** and keeps the same shortcut. If files were changed or the folder is read-only, use **Install side by side**.

Open **F1 → About and licenses** for `v2.5.0-beta.1`. The header shows **2.5 β1**. Turn off startup checks in Settings if you prefer. Existing 2.4 preferences stay in a separate file for rollback.

Browse the [C# launcher](ArkLite/), [tests](Tests/), [third-party notices](ArkLite/Notices.txt) and [GitHub Actions workflow](.github/workflows/build.yml). A push to `main` runs tests and builds a self-contained `ArkLite.exe` on a GitHub-hosted Windows runner. [Follow the steps to build locally](BUILD.md).

This beta is unsigned. Keep Windows security enabled. Compare the following SHA-256 with the ZIP checksum from the same release. The file inside the archive covers the extracted files.

```powershell
Get-FileHash -LiteralPath '.\ARK-Lite-2.5-Windows-x64.zip' -Algorithm SHA256
```

## Help test the beta

[Report a bug][bug] or [share a compression result][results]. Include your drive type, compression mode, elapsed time, size on disk before and after, and whether the game launched from Steam. Please remove personal paths, IP addresses, QR codes, passwords and invite codes. Keep full logs and configuration files private.

ARK Lite is an independent project. It is not affiliated with Valve, Studio Wildcard or the SteamKit developers.

[download]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.5.0-beta.1/ARK-Lite-2.5-Windows-x64.zip
[release]: https://github.com/TogenTN/ARK-Lite/releases/tag/v2.5.0-beta.1
[sums]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.5.0-beta.1/SHA256SUMS.txt
[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.5%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.5%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
