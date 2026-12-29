# ARK Lite 2.8 Beta 3 for Windows

The `studio28` suite checks in-app settings, notification timing, file processing limits, interruption handling, news parsing and automatic compression on a disposable Steam library. `ui` exercises navigation and opt-in controls. `lang` renders the full set of examples in five languages, including compact mode and recovery. The build uses local fixtures and makes no Steam requests.

Optional checks are separate. From an empty scratch directory, run `Tests.exe tray28` on an interactive Windows desktop to test icon registration, hiding and restoring a hidden window. Run `Tests.exe news28` to contact Steam for both games without signing in. Run `Tests.exe snap28 ru 34 195 196` to generate previews from fixture data.

The build also runs `fast27` on disposable files. See [performance checks](docs/Performance.md) for optional read-only benchmarks and copy tests. None of those optional measurements run during an ordinary build.

The `save28` tests cover fresh and stale saves, failure handling, cancellation and RCON consent. `host27` runs a temporary stand-in server on loopback. `help28` checks the Windows controls, disabled actions, map readiness and the save confirmation. Read [the release verification instructions](SIGNING.md#verify-28-beta-3) before running an installer or executable.

The standard script also runs `room26`, `login26`, `asa27`, `patch27`, `crash27`, `safety27`, `partial27`, `auto27`, `auto-cycle27` and `auto-flow27`. Temporary fixtures cover backups, mods, server setup, successive releases, interrupted updates and downloads, Windows compression and recovery after a child process deliberately exits. The automatic updater uses fictitious credentials, Windows DPAPI, local blocks and isolated copies of Steam records. No login or installed game is needed. Run the checks on NTFS with the Windows Overlay Filter available.

The build script now includes `suite26`, `asa26` and `scenario`. They test Workshop presets, ordered mod lists, a simulated Steam update, sparse writes above 200 GB, cancellation, resume, file integrity and guarded handover using temporary fixtures. A normal build requires no game or credentials. Local source packages contain both start guides.

Optional tests from a separate scratch folder on NTFS use the locally compiled Tests.exe. `asa-read26 <Steam client path>` reads cached metadata. `asa-replay26 <Steam client path>` replays a sample from a compatible installed Ascended build to a temporary folder. It needs approximately 20 GB of scratch space. The probes `asa-trial26`, `asa-large26`, `asa-sparse26` and `asa-probe26` take the Steam library root containing Ascended. Run them only on a compatible layout with no updates in progress. The sample-based tests are intentionally separate from the standard build.

[Launcher source](ArkLite/) · [Tests](Tests/) · [Workflow](.github/workflows/build.yml) · [Build script](scripts/build.ps1) · [Component notices](ArkLite/Notices.txt)

## Build locally

Use Windows 10 or 11 x64, a local NTFS folder, PowerShell 7.2 or newer and the x64 [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) version in [global.json](global.json). Extract the source into its own folder. Close any running game or local ARK server for the compression fixture. The tests need no game installation or Steam account.

When comparing a build from the extracted source ZIP with a local executable, use the same SDK, target architecture and source revision metadata. A ZIP has no Git directory. If the original product version has a 40-character hexadecimal suffix after the plus sign, set `$env:SourceRevisionId` to that suffix in a new PowerShell session before building. This preserves the version field, which by itself does not authenticate a build. For a local working tree, the suffix identifies the base commit. The archive contains the changes made after that commit.

From the source root, run

```powershell
pwsh -NoProfile -File .\scripts\build.ps1
```

The script restores NuGet packages in locked mode and runs the compression, storage history, update, backup, diagnostics, interaction and localization suites against temporary files and preview data. It then publishes a self-contained, single-file x64 Windows application, runs `ArkLite.exe --self-check` and packages the result in `artifacts/Windows-x64/`. On the disposable GitHub-hosted Windows Server machine only, the synthetic compression fixture runs on the OS volume because the separate checkout disk rejects Windows Overlay Filter requests. Local tests stay in the working tree. No filter or driver settings are changed. Intermediate output and test screenshots stay under `artifacts/work/`. A fresh run creates a separate work directory.

The Windows job checks out the exact triggering revision with read-only access. It builds, runs the tests, verifies the product version and checks the unsigned package. For official `main` builds a separate job issues [GitHub build provenance](SIGNING.md) with a short-lived identity and verifies it for both the ZIP and EXE. This job has no release write permission. The original [2.6 Beta 1 release workflow](https://github.com/TogenTN/ARK-Lite/blob/0bf37c154b9c6f899477c252aa3b9fa36eba1dd0/.github/workflows/build.yml) is preserved at its source commit. The new [SignPath process](signing/README.md) is disabled pending approval and only stages candidates for manual review.

Open a successful [main build](https://github.com/TogenTN/ARK-Lite/actions/workflows/build.yml?query=branch%3Amain+event%3Apush) and check that the commit matches the revision you want. Sign in to GitHub to download the **ARK-Lite-Windows-x64** artifact. The retention period is 30 days. Use a build from the project’s main branch, since a pull request can contain changes that have not been reviewed.

## License in new builds

The root [LICENSE](LICENSE) applies to the original ARK Lite work described in [LICENSING.md](LICENSING.md). Both files are bundled inside `ArkLite-Source.zip`. The launcher embeds the full license under **F1 → About and licenses → Licenses**. The seven-file update format stays unchanged. The original public 2.6 Beta 1 archive predates these changes.

## Check your download

Download [2.8 Beta 3](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.8.0-beta.3) without a GitHub account. Verify the ZIP against the release's `SHA256SUMS.txt`, then verify the contents with the file inside the ZIP. A checksum identifies a particular file. It cannot tell you whether software is safe to run.

In the extracted artifact folder, compare the following result with the **ArkLite.exe** hash in the workflow summary and `SHA256SUMS.txt`.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ArkLite.exe
```

The checksum applies to that executable. The GitHub download archive has a separate digest. Changing the SDK, source revision, build path or packaging may change a local hash. This project does not claim bit-for-bit reproducibility or ship an Authenticode signature.

### Check a release candidate

After a local build, run the actual updater package reader on the unmodified ZIP. Supply the SHA-256 from the trusted workflow summary and the version without the leading `v`. Run from a disposable test directory on NTFS with the paths adjusted for your checkout.

```powershell
& 'D:\ARK-Lite\Tests\bin\Release\net10.0-windows\Tests.exe' package24 'D:\Downloads\ARK-Lite-2.8-Windows-x64.zip' 'REPLACE_WITH_64_HEX_CHARACTERS' '2.8.0-beta.3'
```

The test checks the archive digest, the seven expected entries, six checksums and the executable's product version without launching the downloaded program. Check the [signed evidence](SIGNING.md) separately.

## Inspect the code

- [Pre-launch checks and local crash hints](ArkLite/Health.cs), [last world and server](ArkLite/ContinuePlay.cs), [folder history](ArkLite/SpaceHistory.cs).
- [Update and rollback](ArkLite/AppSwitch.cs), [restart handoff](ArkLite/UpdateHandoff.cs), [automatic backup limits](ArkLite/AutoCopies.cs), [server presets](ArkLite/WorldRates.cs).
- [Release feed and download checks](ArkLite/GitHubFiles.cs), [package verification](ArkLite/UpdatePackage.cs), [in-game measurements](ArkLite/FrameMonitor.cs), [lobby](ArkLite/Lobby.cs) and [mod synchronization](ArkLite/ModSync.cs).

- [File selection](ArkLite/PathRules.cs), [compression and restore](ArkLite/Maintenance.cs), [Windows file operations](ArkLite/Storage.cs).
- [Read-only space report and Steam explanations](ArkLite/SpaceReport.cs), [home screen](ArkLite/Simple.cs).
- [Optional QR session](ArkLite/SteamSession.cs), [staged install](ArkLite/Operations.cs), [server directory](ArkLite/FriendsPanel.cs), [local server](ArkLite/HostOperations.cs).
- [Locked dependencies](ArkLite/packages.lock.json), [test dependencies](Tests/packages.lock.json) and [NuGet sources](NuGet.Config).

The application uses the unmodified SteamKit2 NuGet package. [SteamKit source](third-party/SteamKit-source.zip) is a separate archive of the [upstream revision](https://github.com/SteamRE/SteamKit/tree/49387aec55c24104946af7a7b160148358e538b4) for redistribution. To relink with a modified compatible version, build SteamKit2 separately, replace its package reference in `ArkLite/ArkLite.csproj` with a reference to that project or your local package, and review the NuGet lock file changes after `dotnet restore Tests/Tests.csproj --force-evaluate`. Then rerun the build script. See [Notices.txt](ArkLite/Notices.txt) for the third-party terms.

### Optional FPS capture

The build and ZIP have no PresentMon dependency. A user can request the official [Intel PresentMon 2.6.1 x64 console](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) separately. ARK Lite checks its pinned SHA-256 before running it, passes the selected game process ID and a 30-second duration and reads the output locally. It does not install a service or request elevation. If Windows denies access, the FPS reading stays empty. [Console options](https://github.com/GameTechDev/PresentMon/blob/v2.6.1/README-ConsoleApplication.md).

## Сборка на русском

На Windows x64 установи PowerShell 7 и версию .NET SDK из `global.json`. Распакуй исходники в отдельную папку на NTFS. Из неё запусти `pwsh -NoProfile -File .\scripts\build.ps1`. Игра и аккаунт Steam для сборки не нужны. Тесты работают на временных файлах, игру и локальный сервер на время проверки лучше закрыть.

Готовая программа, исходники, инструкции и контрольные суммы появятся в `artifacts/Windows-x64/`. В GitHub Actions выбери успешный запуск для ветки `main`. Внизу страницы скачай архив из **Artifacts** и сверь SHA-256 файла `ArkLite.exe` с результатом сборки. Для скачивания артефакта нужен вход в GitHub. Сборки из запросов на слияние могут содержать непроверенные изменения.

Архив из [релиза 2.8 Beta 3](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.8.0-beta.3) можно скачать без входа. Сверь его с контрольной суммой на странице релиза. Файл SHA256SUMS.txt внутри архива проверяет содержимое. Задача сборки Windows имеет доступ на чтение. Для опубликованной беты доступно [подтверждение GitHub](SIGNING.md#проверка-файлов). Новые сборки из основной ветки получают отдельную проверку происхождения ZIP и EXE. Публикация релиза остаётся ручной. Для сборки и запуска лаунчера PresentMon не нужен. Его можно отдельно загрузить в разделе «Тест в игре».
