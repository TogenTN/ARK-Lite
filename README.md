# ARK Lite

**English** · [Русский](README.ru.md) · [Скачать для Windows][download]

A free Windows launcher for **ARK: Survival Evolved** and **ARK: Survival Ascended** on Steam. Save disk space, manage Evolved mods and play with friends.

[![Download ARK Lite 2.6 Beta 1 for Windows 10 or 11, 64-bit, ZIP](docs/en/download.svg)][download]

**2.6 Beta 1** · [Direct ZIP download][download] · No GitHub account required

1. **Download** the ZIP above. It contains the launcher. You need the game on Steam.
2. **Extract** it. Right-click `ARK-Lite-2.6-Windows-x64.zip` → **Extract All**. Pick a new folder outside the game.
3. **Open** that folder and double-click **`ArkLite.exe`**. If Windows hides extensions, look for **ArkLite**. Keep all seven files together.

**Can't find the app?** If you see folders called `ArkLite` and `Tests`, you have the source files. [Get the Windows app][download] or [open the short guide](DOWNLOAD.md).

Press **Ctrl + L** for English, Русский, Українська, Español or 简体中文. Already using 2.5? Choose **Settings → ARK Lite updates → Check now → Update and restart**.

> Windows 10/11 x64 · Local NTFS drive · Unsigned beta. Keep Windows security enabled. Back up important worlds before making changes. No Steam sign-in inside ARK Lite is needed to compress an installed game or run a local server.

![ARK Lite home screen with Steam mods below Play and ARK Ascended in the top right](docs/en/home.png)

## What do you want to do?

| Goal | Where to start |
| --- | --- |
| Save space in **Evolved** | Close the game and server. Let Steam finish updating. Choose **My game → Check and compress → Express → More files**. |
| Set up **Evolved mods** | Choose **Steam mods → Workshop**. Search by name, paste a link or import a collection. Set the load order, save a set and review changes before applying. Subscribe in Steam. |
| Check **Ascended** | Choose **ARK Ascended** at the top right, then **Compress and restore**. After an update, click **Refresh** to see replaced files. |
| Make room for an **Ascended update** | Choose **Space for updates → Suggest maps**. Enter how many GB you need. Review the estimate and decide which DLC to disable in Steam. |
| Install a game | Choose **Via Steam** for a standard Evolved install, or **Compress as you go** for the experimental download. For Ascended, start with **ARK Ascended**. The Island is included. |

[English quick start](docs/en/Start.txt) · [Русская инструкция](docs/ru/Start.txt) · [Release notes][release]

<details>
<summary><strong>What changed in 2.6?</strong></summary>

### Evolved mod manager

Switch between **Single-player** and **Server mods**. Import Workshop links or IDs, look for missing dependencies and give each set a name. Use the arrows to change load order. You confirm subscriptions in Steam. Open ARK once to finish installing mods and refresh the list.

![Evolved mod manager with an example load order](docs/en/mods.png)

### Ascended disk tools

The launcher compares two versions in Steam's local cache when possible. It shows how much data changed and which optional maps account for it. Removing a map requires a new download if you want it back. Back up worlds and check map dependencies first.

![Example of the Ascended storage and update panel](docs/en/ascended.png)

### Download and compress as you go

For a fresh installation, ARK Lite can download from Steam and compress verified files as they finish. Large Ascended packages can skip empty regions on NTFS. You can stop and resume the same build with the same settings. Steam still controls future update space. Compressing a game installed by the Steam client starts after the client finishes.

The experimental download and optional Steam server directory use a Steam Guard QR code. Only scan the code you requested and check the device name. The launcher never asks for your Steam password. The download pipeline was tested with local Steam blocks. A complete signed-in installation still needs a real-world test.

</details>

## How much space can I save?

- **Evolved** — one installation used 242.0 GB on disk. Estimated savings were 226.4 GB (48.3%). Map selection and mods matter.
- **Ascended** — four test files used 8.56 GB instead of 8.97 GB. This small sample cannot predict whole-game savings. Steam may replace compressed files during updates.

[Measurements, test limits and FPS notes](TESTS.md) · [Share your result][results]

## Evolved guides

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

## Updates and verification

In **2.5**, open **Settings → ARK Lite updates → Check now → Update and restart**. In **2.4**, select **Install side by side**. When updating manually, extract all the files to a new folder and close the old launcher before opening the new one. Your games stay installed.

<details>
<summary><strong>Check the ZIP or build it yourself</strong></summary>

Open **F1 → About and licenses** to see `v2.6.0-beta.1`. Compare the SHA-256 of the downloaded ZIP with the first line of [SHA256SUMS.txt][sums] on the release page. From PowerShell in the download folder, run

```powershell
Get-FileHash -LiteralPath '.\ARK-Lite-2.6-Windows-x64.zip' -Algorithm SHA256
```

The checksum inside the ZIP covers the other six files. The Windows release is built from the public code on GitHub Actions. [Launcher source](ArkLite/) · [Tests](Tests/) · [Build steps](BUILD.md) · [Workflow](.github/workflows/build.yml) · [Notices](ArkLite/Notices.txt)

</details>

## Help test the beta

**Did ARK Lite help?** [Leave a comment](https://github.com/TogenTN/ARK-Lite/issues/1). Even a quick thank-you helps me keep improving it.

[Report a bug][bug] or [share a compression result][results]. Include your drive type, compression mode, elapsed time, size on disk before and after, and whether the game launched from Steam. Please remove personal paths, IP addresses, QR codes, passwords and invite codes. Keep full logs and configuration files private.

ARK Lite is an independent project. It is not affiliated with Valve, Studio Wildcard or the SteamKit developers.

[download]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.6.0-beta.1/ARK-Lite-2.6-Windows-x64.zip
[release]: https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1
[sums]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.6.0-beta.1/SHA256SUMS.txt
[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.6%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.6%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
