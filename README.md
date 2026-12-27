# ARK Lite

**English** · [Русский](README.ru.md)

Free up disk space on your **ARK: Survival Evolved** installation and host a local dedicated server for friends. Windows reads the compressed files as you play, so you can close ARK Lite and launch the game through Steam.

[**Download 2.3 Beta 1 for Windows x64**][download] · [Release notes][release] · [Checksums](SHA256SUMS.txt) · [Test results](TESTS.md)

Windows 10 or 11 x64 · Local NTFS drive · Steam license for Survival Evolved · 87.6 MB (83.6 MiB)

**English instructions** · Open `Quick Start (English).html` in the extracted folder for an offline guide with screenshots. You can also [read the text guide here](docs/en/Quick-Start.txt) or open `START HERE - English.txt` in the ZIP.

> **Unsigned beta.** Keep Windows security enabled. Compression skips `ShooterGame\Saved`. If it holds your only copy of a local world, consider backing it up before testing. The download contains the launcher and its source code. It does not include the game or DLC. ARK: Survival Ascended is unsupported.

![ARK Lite in English with Play, My server, Join a friend and the compression controls](docs/en/home.png)

*The screenshots show demo data. Your disk usage and savings will depend on your installation.*

❤️ **Enjoying ARK Lite?** [Leave a comment](https://github.com/TogenTN/ARK-Lite/issues/1) and tell me what helped. Even a quick “thanks” means a lot to me and keeps me motivated to improve the launcher.

## Compress an existing Steam installation

1. Extract `ARK-Lite-2.3-Windows-x64.zip` outside your ARK folder. Close any older copy of ARK Lite and open `ArkLite.exe`. Press **Ctrl + L** to switch between English, Русский, Українська, Español and 简体中文.
2. Close ARK and the local server. Let Steam finish any updates. If you want to measure savings, record **Size on disk** in the ARK folder’s Windows properties.
3. Select **My game → Check and compress → Express → 2 MiB and up**. Review the file count and size, then select **Start Express**. Compressing an existing installation requires no new Steam sign-in.
4. When it finishes, close the launcher and start ARK in Steam. Check **Size on disk** again. If you tested it, [share your result][results].

**Installing for the first time?** Use **Via Steam** to select the branch and maps you own. The alternative QR sign-in and staged download are experimental. A complete fresh installation through that path still needs testing.

## Which files should I compress?

| Mode | What it does |
| --- | --- |
| **Express · 2 MiB and up** | Starts with larger assets and leaves small files alone. A good first pass. |
| **Express · 8 or 32 MiB and up** | Processes fewer files. You may save less space. |
| **Full compression** | Processes the remaining eligible files, including smaller assets. Already compressed files are skipped. |

Express uses XPRESS4K. The threshold applies to each file’s original size. Saves, settings and executables are excluded. For reference, 1 GiB is about 1.074 GB.

<details>
<summary><strong>Preview Express, resume a job or undo compression</strong></summary>

![Express showing size thresholds, file count and deferred files](docs/en/express.png)

**Pause** keeps a job open. After **Stop compression**, choose **Resume compression** to check what remains on disk. You can switch to a lower threshold or run a full pass later.

Keep `steamapps\ArkLite-346110\compression-v1.tsv` if you want to undo compression. Make room for the expanded files before choosing **All settings → Decompress**. Steam updates may replace compressed files.

</details>

<details>
<summary><strong>Host a local server and invite friends</strong></summary>

Under **Server**, choose your map and save folder. Check the password and adjust XP, taming, harvesting and breeding rates before selecting **Host and play**. Players need matching game versions, maps and mods.

![Server settings showing XP, taming, harvesting and breeding rates](docs/en/rates.png)

For the friends list, join the same [Radmin VPN](https://www.radmin-vpn.com/) network. Open **Together → My code and friends → Enable friends**. Send your one-time code privately and check the request before accepting it. Friends can see your status while both launchers are open and visibility is enabled. Server sharing is optional.

![Friends list with sample players and the Join world action](docs/en/friends.png)

The two-client test ran on one PC. A real connection between two PCs through Radmin still needs testing.

</details>

<details>
<summary><strong>Verify the download and find the source code</strong></summary>

From the download folder, run this in PowerShell and compare the result with [SHA256SUMS.txt](SHA256SUMS.txt).

```powershell
Get-FileHash -LiteralPath '.\ARK-Lite-2.3-Windows-x64.zip' -Algorithm SHA256
```

The Windows ZIP contains `ArkLite-Source.zip` with the .NET 10 project, build instructions, tests, SteamKit2 source and third-party notices in `ArkLite/Notices.txt`. GitHub’s automatic **Source code** archives for this release contain the project page and screenshots. The buildable launcher is inside the **Windows ZIP**.

</details>

## Help test the beta

[Report a bug][bug] or [share a compression result][results]. Include your drive type, compression mode, elapsed time, size on disk before and after, and whether the game launched from Steam. Please remove personal paths, IP addresses, QR codes, passwords and invite codes. Keep full logs and configuration files private.

ARK Lite is an independent project. It is not affiliated with Valve, Studio Wildcard or the SteamKit developers.

[download]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.3.0-beta.1/ARK-Lite-2.3-Windows-x64.zip
[release]: https://github.com/TogenTN/ARK-Lite/releases/tag/v2.3.0-beta.1
[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.3%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.3%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
