<p align="center">
  <strong>English</strong> &nbsp; · &nbsp; <a href="README.ru.md"><strong>Русский</strong></a> &nbsp; · &nbsp; <a href="https://github.com/TogenTN/ARK-Lite/releases/tag/v2.8.0-beta.3">Release notes</a> &nbsp; · &nbsp; <a href="https://github.com/TogenTN/ARK-Lite/issues/1">Feedback</a>
</p>

![ARK Lite](docs/ark-lite.svg)

<p align="center">
  <strong>ARK Lite</strong> is a free Windows launcher for <strong>ARK: Survival Evolved</strong> and <strong>ARK: Survival Ascended</strong> on Steam.<br>
  Save disk space, manage mods and host a local server for friends.
</p>

<p align="center">
  <a href="https://github.com/TogenTN/ARK-Lite/releases/download/v2.8.0-beta.3/ARK-Lite-2.8-Windows-x64.zip"><img alt="Download ARK Lite 2.8 Beta 3 for Windows x64 — ZIP" src="docs/en/download.svg" width="384"></a><br>
  <a href="https://github.com/TogenTN/ARK-Lite/releases/download/v2.8.0-beta.3/ARK-Lite-2.8-Windows-x64.zip">Download ZIP</a> &nbsp; · &nbsp; Windows 10 / 11 x64 &nbsp; · &nbsp; NTFS &nbsp; · &nbsp; <a href="SIGNING.md#verify-28-beta-3">Verify files</a>
</p>

<p align="center">
  <img src="docs/en/disk-example.svg" width="720" alt="Evolved on one PC, estimated 468 GB uncompressed and 242 GB on disk, 48.3% less"><br>
  One Evolved installation. Your maps and mods affect the result. <a href="TESTS.md">How we measured it</a>
</p>

## First launch

1. **Download the Windows ZIP** above. No GitHub account needed. You’ll need your own copy of ARK on Steam.
2. **Right-click the ZIP → Extract All**. Choose a new folder outside the game. Keep all seven files together.
3. **Double-click `ArkLite.exe`** and pick **Evolved** or **Ascended** at the top. Press <kbd>Ctrl</kbd> + <kbd>L</kbd> to change language.

<details>
<summary><strong>Can’t find ArkLite.exe?</strong></summary>

The green **Code → Download ZIP** button and **Source code** links give you the project files. [Download the Windows launcher instead][download]. Press **Ctrl + J** in your browser to find the ZIP. Windows may show the app as **ArkLite**.

</details>

<details>
<summary><strong>Already using ARK Lite?</strong></summary>

Open **Settings → ARK Lite updates → Check now → Update and restart**. If the launcher offers a side-by-side install, choose a new folder. Your game stays in place.

</details>

**No Steam sign-in inside ARK Lite** is needed to compress installed files or host a local server. Downloading game files via Steam Guard QR is experimental.

This beta has no Windows publisher signature. Keep Windows protection on and back up your saves before making changes.

## What to click first

**Survival Evolved** · Close the game and server, then let Steam finish its updates. Choose **Check and compress → Express → More files**. Use **Steam mods** to set up a modded world.

**Survival Ascended** · Select **Ascended** at the top. Use **Measure folder** to see the current disk usage or **Updates** to check your build. Automatic updates are off by default.

![ARK Lite 2.8 with Ascended selected and sample disk usage](docs/en/home.png)

## Guides

<details>
<summary><strong>Evolved · Pick a compression mode and resume later</strong></summary>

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
<summary><strong>Evolved · Build a mod set and change load order</strong></summary>

Switch between **Single-player** and **Server mods**. Import Workshop links or IDs, look for missing dependencies and give each set a name. Use the arrows to change load order. You confirm subscriptions in Steam. Open ARK once to finish installing mods and refresh the list.

![Evolved mod manager with an example load order](docs/en/mods.png)

</details>

<details>
<summary><strong>Ascended · Updates and disk space</strong></summary>

Choose **Updates** to check the build and estimate space for a patch. The experimental updater can reuse installed data on supported Steam builds. The estimate depends on your exact version, maps and files. Keep the recovery folder until a patch or rollback is complete.

**Notify me only** checks the current build without a saved login. Automatic installation needs separate permission to keep a Steam session. Read the [limits and recovery steps](docs/Ascended.md) before turning it on.

![Ascended local server and map settings](docs/en/ascended.png)

</details>

<details>
<summary><strong>Ascended · Save the world when you stop the server</strong></summary>

1. Open **Ascended → Local server → Start server**. Turn on **Save on stop** and launch.
2. Wait for **Ready to join**. Use **How to join** for the command to paste into ARK.
3. When everyone is done, choose **Stop server → Save and stop**. ARK Lite waits for a fresh write to the selected world before sending the exit command. If it cannot confirm the save, the server stays up.

This optional setting enables RCON, the server’s admin console. ARK Lite talks to it on this PC. Keep its port private and use a separate admin password. Do not share the server INI or its backups. [How it works and what we tested](docs/Ascended.md#save-on-stop).

![Start server with Save on stop enabled](docs/en/save-on-stop.png)

</details>

<details>
<summary><strong>Both games · Download and compress as you go</strong></summary>

For a standard Evolved installation, choose **Via Steam**. For the experimental mode, choose **Compress as you go**. For Ascended, open **ARK Ascended → New installation**. The Island is included.

For a fresh installation, ARK Lite can download from Steam and compress verified files as they finish. Large Ascended packages can skip empty regions on NTFS. You can stop and resume the same build with the same settings. Steam still controls future update space. Compressing a game installed by the Steam client starts after the client finishes.

The experimental download and optional Steam server directory use a Steam Guard QR code. Only scan the code you requested and check the device name. The launcher never asks for your Steam password. The download pipeline was tested with local Steam blocks. A complete signed-in installation still needs a real-world test.

</details>

<details>
<summary><strong>Evolved · Host a server and back up a world</strong></summary>

Under **Server**, choose your map and save folder. Check the password and adjust XP, taming, harvesting and breeding rates before selecting **Host and play**. Players need matching game versions, maps and mods. Use **Change world** to see profiles, map previews, the last ARK Lite launch or save time and a shortcut to backups. Importing a BAT file reads supported options without running the script.

In **Rates and breeding**, choose **Solo**, **Friends**, **Hardcore** or **Fast growth**, or reset to 1×. Adjust any of the six values before saving. Your map, mods, passwords, solo bonuses and advanced settings stay in place.

Before launching an existing world, ARK Lite creates and checks a backup. You can enable 30-minute backups for one world while the launcher is open. Stop ARK and the server before restoring. A restore keeps the previous directory alongside the restored one.

Open **Tools → Saves** and choose limits. The default keeps up to 5 automatic backups within 10 GB. When the selected world changes, a new archive is created and verified first. If either limit is exceeded, the oldest scheduled copies of that world are removed. Manual backups, pre-launch backups and legacy archives stay intact. Existing schedules keep their original behavior until you opt into limits. [Example](docs/en/backups.png).

![Server settings showing XP, taming, harvesting and breeding rates](docs/en/rates.png)

**World controls** uses RCON on the selected local server. Enable it under server security and block external access to the RCON port. Refresh players, disconnect a selected player after confirmation, save the world or set the time. Weather shortcuts depend on the map. Server support varies and these actions still need a live ARK test.

</details>

<details>
<summary><strong>Evolved · Invite friends and sync mods</strong></summary>

For the friends list, join the same [Radmin VPN](https://www.radmin-vpn.com/) network. Open **Together → My code and friends → Enable friends**. Send your one-time code privately and check the request before accepting it. Friends can see your status while both launchers are open and visibility is enabled. Server sharing is optional.

Open **Friends → Lobby**. Joining shares your readiness, game version, selected map and up to 20 mod IDs with accepted friends. Leave the lobby or close ARK Lite to stop. For larger sets, use a full ARK Lite invitation. Select **Compare** to inspect a friend's setup. **Sync mods** opens the missing Steam Workshop pages individually. Choose **Subscribe** in Steam, wait for downloads, open ARK to install and refresh the list. Existing subscriptions stay intact.

![Lobby with demo contacts and a missing mod](docs/en/lobby.png)

The two-client test ran on one PC. A real connection between two PCs through Radmin still needs testing.

</details>

<details>
<summary><strong>Evolved · Compare disk usage, loading times and FPS</strong></summary>

**Tools → Disk usage** counts files inside the ARK folder. Shared assets count toward the base game. Workshop caches elsewhere in Steam stay outside this total.

Choose **Measure folder** before and after a Steam update. **History** keeps up to 12 full scans for this installation. Pick an earlier scan to compare with the latest one. A plus sign means growth and a minus sign means freed space. Incomplete scans stay out of history. [Example with sample data](docs/en/history.png).

![Disk breakdown for one measured ARK installation](docs/en/size.png)

**Tools → In-game test** records two runs. Start ARK, stay at the main menu and prepare the test. Press **Ctrl + Shift + F8** when map loading begins and again when you can move. Remain in the same scene for 30 seconds. The launcher samples peak process memory. Optional FPS capture uses [Intel PresentMon](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1), downloaded separately after confirmation. A dash means no reading. You can save a PNG locally and decide whether to share it.

Keep the same game build, save, settings and mods. **Tools → Graphics and FPS** offers three presets, a hardware recommendation and undo. Changing presets between tests makes the comparison less useful.

</details>

<details>
<summary><strong>Verify the download or build from source</strong></summary>

Open **F1 → About and licenses** to see `v2.8.0-beta.3`. Compare the SHA-256 of the downloaded ZIP with the first line of [SHA256SUMS.txt][sums] on the release page. From PowerShell in the download folder, run

```powershell
Get-FileHash -LiteralPath '.\ARK-Lite-2.8-Windows-x64.zip' -Algorithm SHA256
```

The checksums inside the ZIP cover the six other files. See [verification](SIGNING.md#verify-28-beta-3) and [build instructions](BUILD.md). The application has no Windows publisher signature.

</details>

[Full guide](docs/en/Start.txt) · [Test results](TESTS.md) · [Source code](ArkLite/) · [Build instructions](BUILD.md)

## Did ARK Lite help?

[Leave a comment](https://github.com/TogenTN/ARK-Lite/issues/1) about what worked for you. Even a short thank-you helps me keep building ARK Lite.

[Report a bug][bug] · [Share your disk savings][results]

Please remove names, paths, IP addresses, QR codes and invite codes before posting. Keep passwords, full logs and configuration files private.

## License

Copyright © 2026 TogenTN. ARK Lite is available under the [GNU General Public License version 3 only](LICENSE) (<code>GPL-3.0-only</code>). You may run, share and modify the launcher. When distributing a modified version, keep it under GPLv3 and make the corresponding source available to recipients. [Scope and third-party sources](LICENSING.md).

<sub>Independent community project. ARK Lite has no affiliation with Valve, Studio Wildcard or the SteamKit developers.</sub>

[download]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.8.0-beta.3/ARK-Lite-2.8-Windows-x64.zip
[sums]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.8.0-beta.3/SHA256SUMS.txt
[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.8%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.8%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
