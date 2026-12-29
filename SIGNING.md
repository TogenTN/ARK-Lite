# ARK Lite · Code signing policy

[Verify 2.8 Beta 3](#verify-28-beta-3) · [Release files](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.8.0-beta.3) · [Privacy policy](#privacy-policy)

**Windows status** · The current `ArkLite.exe` has no Windows Authenticode publisher signature. Keep Windows security enabled. If the origin or contents of your download are uncertain, stop before running it.

**Для Windows** · У текущего `ArkLite.exe` нет подписи издателя Authenticode. Оставь защиту Windows включённой. Если источник или содержимое архива вызывает сомнения, не запускай приложение.

## Verify 2.8 Beta 3

Use the Windows ZIP and `SHA256SUMS.txt` from the [2.8 Beta 3 release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.8.0-beta.3). Compare the ZIP’s SHA-256 with the entry for that filename. See [build provenance](#build-provenance-for-newer-builds) to check GitHub's attestation against the release commit. The source archives GitHub adds automatically do not contain the Windows executable.

```powershell
Get-FileHash .\ARK-Lite-2.8-Windows-x64.zip -Algorithm SHA256
```

**Для 2.8 Beta 3** скачай ZIP и `SHA256SUMS.txt` из одного релиза. Сверь результат команды со строкой архива. Подтверждение сборки GitHub позволяет проверить происхождение файлов. Предупреждение Windows о неизвестном издателе может сохраниться.

## Earlier release only · 2.6 Beta 1

The script `Verify-Release.ps1` and the following fixed hashes are specific to 2.6 Beta 1. [Historical attestation](https://github.com/TogenTN/ARK-Lite/attestations/88040149) · [Signed statement](docs/verification/ark-lite-2.6.sigstore.json)

[Successful verification](https://github.com/TogenTN/ARK-Lite/actions/runs/52380584123/job/162019770439) · [Privacy policy](#privacy-policy) · [Removal](#removal) · [Release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1) · [Original build](https://github.com/TogenTN/ARK-Lite/actions/runs/52366868418) · [Source commit](https://github.com/TogenTN/ARK-Lite/commit/0bf37c154b9c6f899477c252aa3b9fa36eba1dd0)

## Verify a file

For a quick check, open the [GitHub attestation](https://github.com/TogenTN/ARK-Lite/attestations/88040149) and match the SHA-256 beside the file name to the output of PowerShell in your downloads folder.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ARK-Lite-2.6-Windows-x64.zip
```

For a cryptographic check, use PowerShell 7.2 or later and a current [GitHub CLI](https://cli.github.com/). From this repository's main checkout, point the [verification script](scripts/Verify-Release.ps1) at either downloaded file. Use your own path. It reads the file without running it.

```powershell
./scripts/Verify-Release.ps1 -Path 'D:\Downloads\ARK-Lite-2.6-Windows-x64.zip'
./scripts/Verify-Release.ps1 -Path 'D:\Downloads\ARK Lite\ArkLite.exe' -Online
```

The default uses the signed statement in this repository. GitHub CLI can contact Sigstore to refresh trust data. With `-Online`, the script fetches the statement for the known digest directly from GitHub. No account or file upload is required. Both modes verify the signature, repository and owner IDs, hosted runner, workflow, [verification revision](https://github.com/TogenTN/ARK-Lite/commit/6079cdb2c37b78943150a3bd8bb57b7a9a12741f), original build and both file digests. This check is specific to 2.6 Beta 1.

## Проверка файлов

Открой [подтверждение GitHub](https://github.com/TogenTN/ARK-Lite/attestations/88040149) и найди имя файла. Выполни команду `Get-FileHash` выше в папке загрузок. Сравни все 64 символа SHA-256. Регистр букв не важен. Если значения отличаются, не запускай файл.

Для проверки самой подписи нужны PowerShell 7.2 или новее, [GitHub CLI](https://cli.github.com/) и файлы ветки `main`. Выбери одну из команд выше и впиши свой путь к ZIP или EXE. Вариант с `-Online` получает подтверждение с GitHub по известной контрольной сумме. Сам файл остаётся на компьютере. При успехе появится строка `Verified GitHub signature`.

## Release match v1

The GitHub Actions verification for ARK Lite 2.6 Beta 1 compares the exact published ZIP with the original Windows workflow artifact. It extracts the single `ArkLite.exe` entry without running it and checks its digest against the internal checksums. The published ZIP and the EXE are the two subjects of the signed statement. The verification runs after publication. Its signing commit identifies the verifier. The `source.commit` field records the original build.

The predicate type is `https://github.com/TogenTN/ARK-Lite/blob/main/SIGNING.md#release-match-v1`. The JSON records the repository and commit in `source`, the original workflow, run, attempt and artifact in `build`, the tag, release, ZIP asset and digest in `release`, and the extracted executable name and digest in `member`.

| File | SHA-256 |
| --- | --- |
| `ARK-Lite-2.6-Windows-x64.zip` | `5cda00ad46e02463a3024c8368fb9655cd923835b7a20b0af56448faf5efe533` |
| `ArkLite.exe` | `a685be566056500ac5184d4f1d0798fa136a652fa8846d87021a8b471a9205c7` |

The first run issued the statement, then the online lookup failed on a custom predicate filter. The [follow-up check](https://github.com/TogenTN/ARK-Lite/actions/runs/52380584123/job/162019770439) retrieved the same signed statement by digest, verified both copies of the evidence and rejected a modified executable. The check establishes file identity. A GitHub signature does not certify the safety of an application or change Windows SmartScreen behavior.

GitHub сверяет ZIP с архивом исходной сборки и проверяет `ArkLite.exe` внутри. Подтверждение позволяет проверить, что у тебя те же файлы. Оно не гарантирует безопасность приложения и не меняет предупреждения Windows.

## Build provenance for newer builds

For a new successful `main` build, [the Windows workflow](.github/workflows/build.yml) checks the source commit and all six file hashes, then creates [GitHub build provenance](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) for the exact ZIP and EXE. The verification job checks both files with the GitHub CLI. Compare the commit with the release before trusting any build. Different builds can have the same file name.

```powershell
gh attestation verify .\ArkLite.exe --repo TogenTN/ARK-Lite --signer-workflow TogenTN/ARK-Lite/.github/workflows/build.yml --source-ref refs/heads/main --source-digest COMMIT_SHA --deny-self-hosted-runners
```

Replace `COMMIT_SHA` with the full **new build's** commit. For the published **2.6 Beta 1**, use [the earlier instructions](#verify-a-file). Its verification happened after the original build and uses a separate statement.

## Windows signing plan

The [SignPath Foundation](https://signpath.org/terms) integration is prepared and disabled. ARK Lite has no Foundation approval or Windows publisher certificate. ARK Lite uses [GPL-3.0-only](LICENSE) for its own work. See [licensing scope and dependency sources](LICENSING.md). The 2.6 Beta 1 ZIP predates this licensing update.

The repository owner [TogenTN](https://github.com/TogenTN) maintains the source. Proposed roles for a future signing process are author and reviewer of outside contributions, and release approver, all assigned to the owner pending confirmation. No SignPath signing role is active. Before activation the maintainer must confirm the roles, enable MFA on both services, verify all component and artwork rights and obtain project approval. External contributions require review. Each signature request needs manual approval and covers only the launcher built from this repository.

A signed candidate must pass the [Windows verification checks](signing/README.md) before release. Signing a new version changes the Windows executable and the ZIP checksum. Existing downloads keep their original identity. The workflow never publishes a release automatically.

## Privacy policy

- **Local files.** ARK Lite stores preferences and optional friend records under `%LOCALAPPDATA%\ArkLite`. Compression, folder measurements and local backups work on the PC. Keep your backup locations, game saves, server passwords and private invitations out of public issues.
- **Updates.** By default the launcher requests the releases list from GitHub on startup. GitHub receives the connecting IP address and the launcher version in the user agent. Turn this off under **Settings → ARK Lite updates → Check at startup**. Manual checks and downloads still contact GitHub. [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement)
- **Steam.** Local compression and local hosting require no Steam sign-in inside the launcher. Optional downloads, Steam metadata, Workshop and server lookup use Steam services. A requested Steam Guard QR session identifies the device with the computer name. Verify the device before approving it. Manual sign-ins request a nonpersistent session. [Valve privacy policy](https://store.steampowered.com/privacy_agreement/)
- **2.8 features.** Opening News requests the selected app's announcements from Steam, exposing the IP address, app ID and ARK Lite user agent to Steam. News is cached in memory. The **Copy link** button copies a Steam URL to the clipboard only when clicked. The local activity history records event times, game builds and space measurements. A local fingerprint tracks changes to each installation. Enabling Ascended auto-compression stores a fingerprint of the selected installation, account and maps. None of these files contain login tokens. Friends online notifications use the existing opted-in connection.
- **2.8 Beta 3.** ASA auto-update is off by default. When enabled, an anonymous Steam version check runs at startup and periodically while the launcher is open. Only the automatic installation option requests explicit permission for a persistent Steam Guard session. The account name, Steam ID and refresh token are encrypted locally with Windows DPAPI for the current profile. Anyone able to run programs in that profile may be able to use the session. Do not share or back up `%LOCALAPPDATA%\ArkLite\ascended-auto-v1.dat`. Use **Turn off and forget sign-in** to remove ARK Lite’s saved session, then restore the previous Steam setting if desired. To revoke access at Steam, use Steam Guard’s authorized devices.
- **Save on stop.** Opting in during an Ascended launch enables RCON. The launcher connects to the local server through loopback. The RCON listener may be reachable on other interfaces, so restrict access and never forward its port publicly. The INI and its backups may contain plaintext passwords. Protect them. ARK Lite stores non-secret launch details in `steamapps/ArkLite-2430930/save-session-v1.json` and does not include credentials in this file or in the game invitation.
- **Multiplayer.** Friends are off by default. When enabled, peers communicate over the selected private network. Contacts can see presence, and sharing a world or lobby may expose its map, ports and mod choices. Network peers can see each other's network addresses. Disable the friends feature to stop presence updates. Server status requests go to the selected server. Radmin VPN is a separate optional service with its own [privacy policy](https://www.radmin-vpn.com/privacy/).
- **Verification.** The companion verification script reads the selected download locally. Online mode queries GitHub by the known file digest. GitHub CLI may refresh signing trust data from Sigstore.

**По-русски.** При запуске GitHub получает сетевой адрес и версию лаунчера. Отключить проверку можно в **Настройки → Обновления ARK Lite → Проверять при запуске**. Загрузки, Мастерская и поиск серверов используют Steam. При входе по QR Steam получает имя компьютера. Функция друзей по умолчанию отключена. При её включении контакты могут видеть сетевой адрес и статус, а при совместной игре ещё карту и список модов. Не публикуй приглашения, пароли и необработанные журналы.

## Removal

In 2.8 Beta 3, finish any pending recovery first. Before removing the launcher, turn off ASA auto-update and forget the saved login. Choose whether to restore Steam’s previous per-game setting.

В 2.8 Beta 3 перед удалением заверши восстановление. В **Настройки → Автообновление ASA** выбери **Выключить и забыть вход**. При желании верни прежнюю настройку Steam. Сеанс хранится только после отдельного согласия. Доступ к профилю Windows может дать доступ к нему. Не передавай файл `ascended-auto-v1.dat`. Для отзыва доступа в самом Steam проверь авторизованные устройства в Steam Guard.

For 2.8 builds, finish or reverse any interrupted Ascended update before removing the launcher. Keep the recovery folder intact until completion. The low-space updater requests Steam metadata and, if you approve the QR login, licensed game data. It keeps local inventories and a user-bound recovery journal. A pending journal may contain a copy of the local Steam installation record, including the owner's Steam ID. Keep it private. Client and server world backups stay under the corresponding Steam library outside the games.

В локальной 2.8 сначала заверши обновление Ascended или верни прежнюю версию. До этого сохрани папку восстановления. В ней может находиться копия записи об установке со Steam ID владельца. Не публикуй её.

Stop the server and close ARK Lite. Remove the extracted launcher folder and its shortcut. To reset local preferences and friends, back up any needed data in `%LOCALAPPDATA%\ArkLite` first. Leave Steam, saves and backup folders alone. Removing the launcher leaves existing compression in place. To undo it, use the launcher's restore controls first, with enough free space. Keep the related records in `steamapps\ArkLite-346110` and `steamapps\ArkLite-2399830`.

**Удаление.** Останови сервер и закрой программу. Удали папку распакованного лаунчера и ярлык. Удаление лаунчера сохраняет сжатие. Если хочешь распаковать файлы игры, сначала сделай это через лаунчер. Сохрани копии миров, резервные копии и журналы сжатия в папках `ArkLite-346110` и `ArkLite-2399830` внутри `steamapps`. Настройки и друзья хранятся в `%LOCALAPPDATA%\ArkLite`.
