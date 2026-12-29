# ARK Lite 2.8 Beta 3 • Ascended

See [the local performance checks](Performance.md) for the 2.7 Beta 3 comparison, compatibility tests and the separate update replay. These measurements cover a specific installation.

This beta has no Windows publisher signature. See [download verification](../SIGNING.md#verify-28-beta-3), the [English guide](en/Start.txt) or [инструкцию на русском](ru/Start.txt).

## What to expect

| Action | What happens |
| --- | --- |
| New install | Choose a Steam library and maps. The Island is included. Approve your own Steam Guard QR code to download licensed files from Steam. Eligible data is compressed while installing. |
| Version check | An anonymous Steam query checks the public build and the installed map manifests. |
| Scan files | Compare game files with cached Steam hashes. During the same read-only pass, estimate empty space in eligible large packages. Skip saves, mods and unrelated files. |
| Low-space update | Optional beta path for a public Windows installation on NTFS with the same maps. Manual updates require a review of the estimate. Automatic installation requires explicit setup. |
| Auto-update | Off by default. Choose alerts with a one-time sign-in per patch or automatic installation with a saved session. |
| Compression | Small verified packages can use Windows compression. The large-file scan can reclaim fully empty ranges in compatible sparse .ucas files. Results vary. |
| Play and maps | Play opens the Steam game. The map list shows installed DLC and estimates the space recoverable by disabling maps in Steam. |
| Saves | Copy, verify, or restore a whole selected folder. Client and dedicated server backups are separate. The current world is kept as another copy on restore. |
| Mods | Search local CurseForge projects. Choose server order, paste project IDs or a single `-mods=` option, and check missing projects. Use the [in-game Mods List](https://support.curseforge.com/support/solutions/articles/9000232983-how-to-install-ark-survival-ascended-mods-in-game) to manage client installations. |
| Local server | Start the Steam dedicated server with a map, slots, port, mods and rates. Check an existing world backup before launch. Enable **Save on stop** to request and verify a world save before exit. |

## Automatic compression after Steam updates

Enable **Settings → Activity → Auto-compress · Ascended** to handle future updates. This works without signing in through ARK Lite. The launcher must be running. It waits at least 30 seconds for a stable installation after Steam and ARK close, compares the library, owner and map selection with the opt-in record, and checks each eligible replacement against Steam metadata. Only previously managed quick-mode packages qualify. Large sparse packages require a manual scan.

An interrupted attempt leaves the switch paused. Inspect the files through **Compress and restore**. Reset the paused switch and enable it again to handle future updates. A hard power cut can still damage files on disk. Keep backups of important worlds.

**Measure folder** inspects the entire game directory. The Steam size label comes from the installation record. Results can differ, particularly with mods, saves or sparse files. **History** keeps the latest 80 launcher events across both games.

## Choosing an update mode

Go to **ARK Ascended → Updates → Auto-update** or **Settings → ASA auto-update**. Open the installed public Windows edition first. Exit desktop Steam and close the game and server before confirming setup. Both choices set Ascended to [update when launched in Steam](https://help.steampowered.com/en/faqs/view/71ab-698d-57eb-178c). The global Steam schedule and other games keep their settings. This is a local change to `AutoUpdateBehavior` in the installation record for app 2399830. Steam can change it later. If the owner, library, installed maps or Steam setting change, review the mode before continuing.

| Mode | Sign-in | When game files can change |
| --- | --- | --- |
| Off | None for background work | No background checks or automatic patching. |
| Notify me only | No login to check. One-time Steam Guard QR to patch. | Only after approving a manual estimate. |
| Update automatically | Separate consent, then Steam Guard QR. | While ARK Lite is open, when Steam, the game and server are closed, the public and signed-in releases agree and the space and download checks pass. |

ARK Lite checks at startup and every 30 minutes while open, even minimized. A game or desktop Steam exit can trigger an earlier check. If Steam is running, use **Steam → Exit** when ready. The launcher never forces it closed. Opening the game before ARK Lite finishes can start a regular Steam update. Finish any existing Steam download there. Windows notification settings may hide alerts. The launcher shows update status in its header and on the Auto-update page.

The per-patch limit uses estimated bytes for missing compressed blocks. Metadata and retries can add traffic. The options are unlimited or 5, 10, 25, 50 and 100 decimal GB. A deferred estimate can postpone a patch without repeated account logins. It cannot authorize installation. The launcher checks a fresh plan when conditions allow. To change the limit, select the highlighted automatic mode. If you press Stop, recover any partial patch, then resume automatic installation explicitly.

Steam sessions from ordinary downloads, manual patches and the optional server directory are never reused for this option. With permission, [Windows DPAPI](https://learn.microsoft.com/en-us/dotnet/standard/security/how-to-use-data-protection?tabs=net) encrypts the saved account and session for the current profile. Anyone who can use that profile may be able to use the session. Keep `%LOCALAPPDATA%\ArkLite\ascended-auto-v1.dat` private. **Turn off and forget sign-in** removes the local copy, even if the game is unavailable. Restore the previous Steam setting separately with desktop Steam closed. Manage authorized devices in [Steam Guard](https://help.steampowered.com/en/faqs/view/06b0-26e6-2cf8-254c) to revoke access on Steam. An expired or rejected session falls back to alerts.

## Manual low-space updates

An update can involve hundreds of GB of local file processing even when the network download is small. [Valve's SteamPipe documentation](https://partner.steamgames.com/doc/sdk/uploading) describes why rebuilding a pack alongside the previous one can require significant space. Standard Steam updates still follow Steam's own rules. ARK Lite never disables Steam's checks or advances a download in progress.

1. Exit the game, dedicated server and desktop Steam client. If Steam has already started the download, finish that update in Steam.
2. Check for updates. ARK Lite needs local manifests for the installed release or a matching inventory from an earlier completed installation. The updater supports the public Steam branch and the same owner and map selection. A separate map update can have the same base build.
3. Approve the Steam Guard QR code for your PC. The short-lived session requests access to the installed depots and the current file lists. The quote separates network traffic, reusable data and the disk budget with a 3 GiB reserve.
4. Confirm explicitly. Approved large data packs are processed in 32 MiB windows when worthwhile. Incoming and displaced data are retained before overwriting any affected range. The file cursor and mirrored window checkpoints allow recovery after interruption. For Windows-compressed packages, the launcher checks reusable blocks from the original and builds a verified replacement beside it. This saves network traffic but can require more disk space. The replacement can be compressed again if there is room. Unchanged data is checked too.
5. Once the target files and live release agree, the updater replaces the local Steam appmanifest for app 2399830. The desktop client can still request validation or additional downloads. No fixed disk budget or successful live patch can be guaranteed.

### If interrupted

- Reopen ARK Lite with the same Windows account. Keep the game, server and desktop Steam client closed.
- Continue with the same Steam account, or restore the previous version offline while the old Steam record is still in place. If a newer patch appears, roll back the interrupted one and recalculate.
- After the Steam record has been replaced, recovery finishes validation and cleanup of the completed version. It cannot downgrade a completed release.
- Keep the library folder named ArkLite-2399830 intact. Its update-v1 subfolder can contain an installation record with the owner's Steam ID, local inventories and rollback bytes. Never share it. Moving files during recovery or external changes can prevent recovery.
- If recovery rejects a damaged journal, do not delete it or force the app to continue. Preserve a separate backup of saves and the recovery folder. Steam's integrity repair may be necessary and can require substantial free space.
- If Steam changed only a play or scheduling counter before publication, offline rollback preserves that change. If registration already completed, ARK Lite verifies all target files again before retiring recovery data. Changes to the account, depot list or other unrelated installation settings can prevent recovery.

### New downloads and saved worlds

For a first install, resume on the same drive, with the same Windows account, Steam owner and selected maps. The launcher records the identities of its private staging folders and files. A compatible newer Steam build can reuse partial packages in place. Moved blocks are checked against the new Steam hashes. Temporary memory for overlapping moves is capped at 32 MiB plus a single block. A missing block is fetched normally. Removed files, unexpected files, missing original receipts and unsupported map changes can require a clean library.

If all files were moved but the authorized Steam record was interrupted, reopen ARK Lite and choose **Verify and finish** at the prompt. The launcher checks the exact directory, inventory, file identities, content and pending record before registering the original download. It refuses to overwrite another Steam installation.

If a world restore stops between folder moves, select **Finish restoring** before playing or starting the server. ARK Lite checks both copies again and refuses to overwrite a newly created live folder. The previous world remains in backups.

## Save on stop

Open **Ascended → Local server → Start server**. Turn on **Save on stop** before launching. Finish a session with **Stop server → Save and stop**. The launcher waits for a new, nonempty world file at the expected map path and checks that the writer has closed it and the file has stabilized. If the save fails, times out, or gets cancelled before the exit command, ARK Lite withholds `DoExit`. Do not close the server yourself until you have saved. Checking the file does not prove the map can load on every server. Keep backups.

- RCON is the server's password-protected command channel. ARK Lite uses the loopback interface on the host PC, checks process identity and TCP listener ownership, and sends `SaveWorld` first. The server may listen on other interfaces. Keep the admin port private. ARK Lite does not forward ports, change the firewall or add the password to the command line.
- The setting defaults to off. When enabled, ARK Lite reuses a suitable server admin password or creates a random one if missing. Replacing an existing unsuitable password needs confirmation. Use a separate join password. Protect the server's INI files and their backups.
- Turning it off on the next launch disables RCON if ARK Lite enabled it. A manually configured console stays enabled. Servers without RCON still need a manual in-game save before closing. Closing only the launcher, power loss, server crashes and external shutdowns do not trigger this feature.

**По-русски.** В окне запуска включи **Сохранять при остановке**. Нажми **Остановить сервер → Сохранить и остановить**. Если файл мира не обновится, лаунчер не отправит команду выхода. Дождись сообщения об остановке. Не открывай порт RCON в интернет. При аварии или отключении питания эта опция не сработает.

## Dedicated server check

The Beta 3 test used a separate copy of server 27643206 with a saved The Island world. The launcher remembered the opt-in on the next run. The test cleared its in-memory session, verified the saved process identity and requested a stop without retyping the password. The map file updated about 0.8 seconds after confirmation while the server was still running. The process exited normally after about 15 seconds. All 32 original server save and settings files retained their earlier hashes. No player connected. These timings describe one machine.

### Earlier 2.8 Beta 2 checks

Steam completed the update of the dedicated server from build 27513674 to 27643206. Two local tests used a separate copy of the updated server and fresh password-protected worlds on The Island. The tests exercised the launch button in the Windows interface. The installed server's 32 saved files, including settings, matched their pre-test hashes.

- The map advertised readiness about 71 and 76 seconds after process creation. The server reported 10.45 and 9.79 GB of memory at that point. These measurements depend on the machine, map and other programs.
- ARK Lite checks that the current server owns its game port and has logged map readiness. The first engine startup message can arrive much earlier. The join panel supplied the command for this PC. No player or remote computer joined during the tests.
- The first run exposed a shutdown problem without a console. The fallback requests a normal window close for the verified server process. When RCON is off, first save in game and wait for the write to finish. The launcher cannot confirm that save.
- On the second copy only, **Save and stop** used local RCON and the test administrator password. The launcher waited about 13 seconds for the server to exit. The resulting world file contained 64,716,800 bytes. No automatic RCON setup is applied to an installed server.

## Earlier local verification

Installed client build 27640054 was current during the check. No live update was available. Both client and server installations were read only. No Steam credentials, external players, live game or server launch were used.

| Check | Result |
| --- | --- |
| Local Steam setting | A detached copy with a dummy owner was switched to update on launch. Exactly one byte changed. Restoration matched the initial copy byte for byte. The original stayed unchanged. |
| Online version check | A public Steam query matched all ten installed depots on client build 27640054 without any account login. |
| Automatic installation | Five consecutive offline test releases, including a map-only update and one with no new blocks. A simulated day above the selected limit triggered no signed-in requests. Revoking consent before a delayed reply prevented installation. Stopped updates required manual recovery. |
| Automatic compressed replay | A separate run used five packages of 15,349,450,535 bytes on disk copies. Of the old input, 1,121,390,476 unavailable bytes were generated. The patch used 14,226,929,929 local bytes and an estimated 875,042,400 bytes of downloads. Required room including the reserve was 11,266,630,844 bytes. All targets passed SHA-1 and SHA-256 checks. The patched copies saved 938,082,304 bytes before a successful restore. The earlier run took 23 min 16 s. The [2.7 Beta 3 rehearsal](Performance.md) took 4 min 19 s. Disk conditions varied between runs. Sign-in was simulated and all blocks came from local files. |
| Local file scan | 331 files, 372,124,472,279 bytes. Every expected Steam file hash matched. |
| Maps and mods | All eleven map names used for starting the server were found in the installed server package indexes. All eleven depot IDs appeared in Steam's public metadata. The ten maps present in the client matched its installation record. The launcher read 79 installed CurseForge projects, including one marked as cosmetic. |
| Play | The installed client resolved to `steam://run/2399830`, and Windows associated the scheme with the installed Steam client. No command was sent. Tests covered all three Play buttons, a changed install, an active transfer, an announced update and unfinished patch or world recovery. |
| Quick compression | All 20 eligible packages totalled 7,634,340,931 bytes. Compression saved 484,622,336 bytes on 17 copies. The other three stayed uncompressed. A repeat scan offered no work and reported the same disk saving. |
| Compression round trip | The same 20 packages and a 6,779,432,784-byte sparse package. Reclaiming empty ranges in that one file saved another 32,567,296 bytes. After restore, total allocation returned to the original value. SHA-256 matched all 21 copies both after compression and after restore. |
| Saves | Backup and restore on detached copies of five client and server groups, 52 files totalling 414,149,957 bytes. Restored contents matched by SHA-256. Original identities and hashes stayed unchanged. |
| Historical model | Two earlier sets of cached Steam manifests. 45 changed files totalling 319,275,795,723 bytes. 11 files supported windowed edits. Routing was checked in both directions. |
| Full-size replay | All 45 files were processed at full length on an isolated NTFS drive. A stop interrupted a write in the largest package. Resume, registration in the test library and the final inventory passed. Every target matched Steam's SHA-1 and a separate SHA-256 comparison with the client files. Including preparation and both checks, the test took 1 h 14 min 43 s. |
| Space during that replay | The largest increase over the test baseline at 169 checkpoints was 5,883,625,472 bytes. The working budget was 5,964,586,501 bytes before the reserve. The test measured extra allocation on a volume with ample free space. Behavior close to the limit still needs a live test. |
| Low-space boundary | On a small, generated package, the staging check was given a simulated free-space limit. At one byte below its threshold, the first attempt stopped before fetching any data. At the threshold, it proceeded. A restart with an existing cache respected the adjusted threshold and reused all previously fetched blocks. |
| Estimated space | With fully allocated originals, 313,501,578,213 bytes reused, 4,618,750,768 bytes of estimated downloads, 5,969,549,743 bytes of planned working space. Including reserve, 9,190,775,215 bytes. This is a historical estimate. |
| Large package survey | Nine eligible files totalling 311,980,204,800 bytes contained 16,471,687,168 bytes in aligned zero ranges. That figure is an estimate of recoverable space on this installation. Files were only read. |
| Scaled replay | All 45 changed files at 1 to 1024 scale on generated data, interruption, resume and rollback. |
| Repeated updates | Six consecutive test releases, including map-only and metadata-only updates. Two additional attempts were rolled back offline. A fresh file scan passed after each operation without Steam's manifest cache. |
| Full-length copies | Eight selected packages totalling 17,162,585,596 bytes. The completed copies matched the installed targets by SHA-1 and SHA-256. Rollback matched the test baseline. |
| Expanded rollback test | Ten full-sized files totalling 17,174,882,403 bytes. The launcher reused 9,437,184 additional bytes in three small index files. A simulated stop interrupted a write. All updated files matched the installed targets. Offline rollback restored the test baseline. The largest checkpoint sample was 651,968,512 extra bytes out of the 743,757,179-byte working budget. |
| Compressed copies | Three packages totalling 8,529,873,761 bytes. Two used Windows compression and one used sparse allocation. Both detached runs survived interruption, verified the resulting files against the installed targets, committed the test record and restored the files to ordinary allocation. |
| Reusing compressed files | A further five-file test totalled 15,349,450,535 bytes. Four used Windows compression, one was sparse. Reusing 6,469,561,577 additional bytes reduced the estimated Steam transfer from 6,964,367,728 to 875,042,400 bytes. The largest observed increase in allocation at a checkpoint was 7,039,692,800 bytes. The predicted working budget was 8,045,405,372 bytes before reserve. Resume, both file hashes, registration in the fixture and decompression passed. |
| Sparse test | A generated 5,453,643,776-byte package was interrupted beyond 5 GiB. Rollback restored the original 11 MiB allocation. The successful update added exactly 1 MiB of physical data. |
| Fresh install replay | Four real packages totalling 8,972,917,788 bytes and a 30-byte test stub. The detached installation occupied 8,564,842,496 bytes after compression. The transfer resumed after an interruption and recovered from another stop just before registration. Each real file matched the original by SHA-1 and SHA-256. |
| Build changed during installation | Three detached packages totalling 8,529,873,761 bytes. After a stop while moving blocks, the resumed installation reused 7,757,368,416 bytes and read 772,505,345 more bytes from local copies. 25 generated interrupted reorders also passed. |
| Recovery | 31 simulated patch interruption paths and fourteen separate child-process terminations. Seven interrupted patch operations, two interrupted world restores, two interrupted initial registrations and three automatic mode interruptions during enrollment, sign-in and transfer. None of the last three made another login request on restart. Further cases cover corrupted incoming data, changed file identity, wrong account, altered journal, insufficient space and interrupted Windows compression swaps. |
| Local server | Ten checks with a separate stand-in process on loopback. The test verified map, name, port, slots and mod order, rejected a busy port and a second instance, checked process identity, and received SaveWorld before DoExit. No ARK server was started. |

The complete previous game build was unavailable. The large test reconstructed 313,405,345,899 bytes of the old input from locally available common chunks. Generated data stood in for 5,656,290,173 unavailable old bytes. Full-size replays use real target bytes and no Steam download. Size samples at checkpoints cannot establish the exact peak. The previous Steam transfer counter and the model's network estimate describe different operations. There is no assumption that compression improves frame rate.

The full-size 45-file run used an earlier build of the updater with a network estimate of 4,623,887,360 bytes. The current algorithm reuses 9,437,184 more bytes in three small index files. The expanded ten-file replay includes all three, and the updated planning test covers all 45. The estimated space row above includes that change.

Unverified scenarios include a complete live QR installation or patch, Steam accepting that patch on restart, a playable session with anti-cheat, and an actual server connection between two computers. An installed dedicated server with an unfinished Steam update is deliberately blocked from launch. The earlier fixture checks are separate from the dedicated server runs above.

## Optional developer checks

Run the built Tests.exe from a disposable NTFS work directory outside Steam on a data drive. The default [build](../BUILD.md) uses synthetic fixtures, including the `auto27`, `auto-cycle27`, `auto-flow27` and `crash27` suites. The extra commands below require a compatible local installation and local depot cache unless noted. Pass the Steam client folder as a second argument except for host27 and sparse27.

| Command | Purpose |
| --- | --- |
| save28 | Test stale, wrong-map, cancelled, denied and delayed saves, port collisions and administrator credential handling without a Steam installation. |

| inventory27 | Inspect local build, DLC, mods and saves without printing names or account details. |
| auto-mirror27 | Confirm and reverse the per-game Steam setting on a sanitized, detached copy. |
| auto-public27 | Repeat the copy check and compare installed manifests with public Steam metadata online. No QR or credentials. |
| auto-packed27 | Test the automatic path with simulated sign-in, verified target bytes, compressed packages and sparse storage. Run separately on NTFS with at least 35 GB available. |
| verify27 | Run the read-only file scan. This reads the entire installation. |
| worlds27 | Exercise backup and restore on private copies of save folders. Leave space for several copies. |
| compress27 | Test quick compression on all eligible packages and sparse compression on one large package, followed by restore. Run on a spare NTFS disk with enough room for copies. |
| survey27 | Read eligible large files and count aligned zero blocks. This is a potential saving, not an on-disk measurement. |
| asa-replay26 | Replay a first installation and verify the detached registration with a non-executable stub. |
| refresh27 | Replay a release change during a first installation with real package data and generated substitutes for unavailable previous chunks. |
| partial27 | Test compatible build changes on generated downloads. No Steam argument. |
| metadata27 | Test a private copy of the Steam record with a dummy owner. |
| read27 | Compare historical layouts and validate forward and reverse routes. |
| model27 | Exercise the scaled historical fixture. |
| copy27 | Replay selected full-sized data packs on copies. Leave at least 35 GB free. |
| packed27 | Exercise Windows compression, sparse files and final metadata publication in a detached fixture. |
| full27 | Replay all 45 changed files in the selected history at their actual lengths. Only run on a spare NTFS data drive with more than 450 GB free. |
| help28 | Check local UDP ownership, server state, long logs, shutdown safeguards and hover help across five languages. |
| host27 | Run the test program as a local server stand-in on loopback. No Steam argument. Run it separately, with the game closed. |
| sparse27 | Generate a synthetic sparse file and test both recovery decisions. No Steam installation is needed. |

## Кратко по-русски

Автообновление по умолчанию выключено. Открой **ARK Ascended → Обновления → Автообновление**. В режиме **Только уведомлять** сам решаешь, когда подтвердить QR и установить патч. В режиме **Обновлять автоматически** нужно отдельно разрешить сохранение сеанса. Оба варианта переводят Ascended на обновление при запуске в Steam. Сначала открывай ARK Lite и дождись обновления. Пока оно идёт, не запускай Steam, игру или сервер. Лаунчер можно свернуть. После остановки сам выбери продолжение или откат. Чтобы удалить местную копию сеанса, открой настройки лаунчера и выбери **Автообновление ASA → Выключить и забыть вход**.

В «ARK Ascended» выбери «Обновления» и нажми «Проверить». Для проверки версии и локальных файлов вход не нужен. Расчёт по предыдущему патчу дал около 9,2 ГБ с резервом при исходных файлах полного размера. Это оценка по двум спискам Steam. Следующий патч может потребовать больше места.

Через Steam Guard на реальной игре обновление ещё не проверяли. До подтверждения изменений посмотри расчёт для конкретного патча. Перед запуском сделай независимую копию важных миров. При остановке сначала продолжи обновление через ARK Lite или верни старые файлы без интернета. Не запускай Steam и не трогай папку ArkLite-2399830 до завершения. После записи новой версии в Steam отмена завершённого патча недоступна.

Клиентские моды устанавливай в игре, а в лаунчере выбирай порядок модов для сервера. Если Steam ещё обновляет выделенный сервер, сначала заверши эту загрузку. Подробные шаги есть в [русской инструкции](ru/Start.txt).
