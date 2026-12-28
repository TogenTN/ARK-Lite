# ARK Lite

**English** · [Русский](README.ru.md)　[![Windows build](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml)

Save disk space in **ARK: Survival Evolved** and host a local dedicated server for friends. After compression you can close ARK Lite and launch the game from Steam.

[**Download 2.3 Beta 1 for Windows x64**][download] · [Release notes][release] · [Checksums](SHA256SUMS.txt) · [2.3.1 builds](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml?query=branch%3Amain+event%3Apush) · [Source](ArkLite/) · [Build it yourself](BUILD.md)

Windows 10 or 11 x64 · Local NTFS drive · Steam license for Survival Evolved

> **No Steam sign-in is required to compress an installed game, measure its folder or start a local server.** To play or install through Steam, sign in as usual in the Steam client. ARK Lite uses a Steam Guard QR code for the experimental staged download of the game and DLC, and for the optional built-in Steam server directory. ARK Lite never asks for your Steam password. [See the sign-in guide](docs/en/steam.png).

## How much space can you save?

On one large installation the **ARK folder used 242.0 GB on disk**. We estimate the same files would use 468.4 GB uncompressed. That saved **226.4 GB (48.3%)**. The launcher’s Steam-based figure rounds to 49%. Your result depends on the maps, mods and compression mode.

We expect similar FPS in a loaded, GPU-limited scene. Map loading can take more or less time depending on your drive and CPU. We have no paired gameplay measurements yet. [See the exact numbers, method and FPS notes](TESTS.md).

![ARK Lite 2.3.1 showing the Steam-based size estimate, savings, folder measurement and Steam sign-in help](docs/en/home.png)

*The screenshots preview 2.3.1. Choose a successful main build in [GitHub Actions](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml?query=branch%3Amain+event%3Apush) to try it. The older Beta 1 download has different Express labels. Both versions are unsigned. Keep Windows security enabled.*

❤️ **Enjoying ARK Lite?** [Leave a comment](https://github.com/TogenTN/ARK-Lite/issues/1) and tell me what helped. Even a quick “thanks” means a lot to me and keeps me motivated to improve the launcher.

## Compress an existing Steam installation

1. Extract the ZIP outside your ARK folder. Open `ArkLite.exe` and press **Ctrl + L** to switch between English, Русский, Українська, Español and 简体中文.
2. Close ARK and the server. Let Steam finish any updates. Choose **My game → Measure folder** in 2.3.1 or record **Size on disk** in the folder’s Windows properties. Measuring the folder changes no files.
3. Choose **Check and compress → Express → More files**. In 2.3 Beta 1 this preset is called **2 MiB and up**. Check the file count and select **Start Express**.
4. Measure the same folder again, then launch ARK in Steam. [Share your result][results] if you like.

Saves, settings and executables are excluded from compression. Keep a separate backup if `ShooterGame\Saved` holds your only copy of a world. To undo compression, keep `steamapps\ArkLite-346110\compression-v1.tsv` and make room for the expanded files. Choose **All settings → Decompress**. Steam updates can replace compressed files.

**Installing for the first time?** Choose **Via Steam** and select the branch and maps you own. The experimental QR installation still needs a full end-to-end test. The download includes no game files or DLC. ARK: Survival Ascended is unsupported.

[2.3.1 quick start](docs/en/Start.txt) · [Beta 1 text guide](docs/en/Quick-Start.txt) · [Русская инструкция](docs/ru/Start.txt)

<details>
<summary><strong>Which compression mode should I use?</strong></summary>

| 2.3.1 preset | Files processed |
| --- | --- |
| **Express → More files** | Files at least 2 MiB in size. A good first pass. |
| **Express → Large files** | At least 8 MiB. Fewer files to process. |
| **Express → Largest files** | At least 32 MiB. Leaves more files for later. |
| **Full compression** | All remaining eligible files, including smaller ones. |

![The Express dialog showing three presets and their file count](docs/en/express.png)

Express uses XPRESS4K. Hover over a preset for its precise threshold. **Pause** keeps a job open. After **Stop compression**, choose **Resume compression** to check the files on disk. Already compressed files are skipped.

</details>

<details>
<summary><strong>Host a local server and invite friends</strong></summary>

Under **Server**, choose your map and save folder. Check the password and adjust XP, taming, harvesting and breeding rates before selecting **Host and play**. Players need matching game versions, maps and mods.

![Server settings showing XP, taming, harvesting and breeding rates](docs/en/rates.png)

For the friends list, join the same [Radmin VPN](https://www.radmin-vpn.com/) network. Open **Together → My code and friends → Enable friends**. Send your one-time code privately and check the request before accepting it. Friends can see your status while both launchers are open and visibility is enabled. Server sharing is optional.

![Friends list with sample players and the Join world action](docs/en/friends.png)

The two-client test ran on one PC. A real connection between two PCs through Radmin still needs testing.

</details>

## Inspect the code and build

Browse the [C# launcher](ArkLite/), [tests](Tests/), [third-party notices](ArkLite/Notices.txt) and [GitHub Actions workflow](.github/workflows/build.yml). A push to `main` runs tests and builds a self-contained `ArkLite.exe` on a GitHub-hosted Windows runner. [Follow the steps to build locally](BUILD.md).

For a recent build, open a successful [main run](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml?query=branch%3Amain+event%3Apush), sign in to GitHub and download the **ARK-Lite-Windows-x64** artifact. Compare the executable’s SHA-256 with the run summary. The artifact also contains the source and two quick-start guides.

<details>
<summary><strong>Verify the original 2.3 Beta 1 ZIP</strong></summary>

From your download folder, run this in PowerShell and compare the result with [SHA256SUMS.txt](SHA256SUMS.txt).

```powershell
Get-FileHash -LiteralPath '.\ARK-Lite-2.3-Windows-x64.zip' -Algorithm SHA256
```

The original release predates the source import. Its matching code is inside `ArkLite-Source.zip` in the Windows download. The automatic source downloads for that older tag contain only the documentation and screenshots.

</details>

## Help test the beta

[Report a bug][bug] or [share a compression result][results]. Include your drive type, compression mode, elapsed time, size on disk before and after, and whether the game launched from Steam. Please remove personal paths, IP addresses, QR codes, passwords and invite codes. Keep full logs and configuration files private.

ARK Lite is an independent project. It is not affiliated with Valve, Studio Wildcard or the SteamKit developers.

[download]: https://github.com/TogenTN/ARK-Lite/releases/download/v2.3.0-beta.1/ARK-Lite-2.3-Windows-x64.zip
[release]: https://github.com/TogenTN/ARK-Lite/releases/tag/v2.3.0-beta.1
[bug]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.3%5D%20Bug%20%E2%80%94%20&body=%23%23%23%20What%20happened%3F%0A%0A%23%23%23%20What%20did%20you%20expect%3F%0A%0A%23%23%23%20Steps%20to%20reproduce%0A1.%20%0A%0A%23%23%23%20Setup%0AWindows%20version%2C%20drive%20type%2C%20ARK%20branch%2C%20launcher%20version%20and%20compression%20mode%0A%0A%23%23%23%20Error%20message%0ARemove%20names%2C%20paths%2C%20IP%20addresses%2C%20QR%20codes%2C%20passwords%2C%20tokens%20and%20invite%20codes.%20Do%20not%20attach%20complete%20logs%20or%20config%20files.
[results]: https://github.com/TogenTN/ARK-Lite/issues/new?title=%5B2.3%5D%20Compression%20results%20%E2%80%94%20&body=%23%23%23%20Setup%0A-%20Windows%20and%20drive%20type%20%28HDD%2C%20SATA%20SSD%20or%20NVMe%29%0A-%20ARK%20branch%2C%20maps%20and%20mods%0A-%20Compression%20mode%20and%20threshold%0A-%20Was%20any%20content%20already%20compressed%3F%0A%0A%23%23%23%20Result%0A-%20Size%20on%20disk%20before%20and%20after%2C%20with%20units%0A-%20Elapsed%20time%2C%20excluding%20pauses%0A-%20Did%20ARK%20start%20from%20Steam%20with%20ARK%20Lite%20closed%3F%0A-%20Did%20the%20same%20save%20load%3F%20Did%20a%20Steam%20update%20change%20anything%3F%0A%0APlease%20omit%20names%2C%20paths%2C%20network%20details%2C%20QR%20codes%2C%20passwords%20and%20raw%20logs.
