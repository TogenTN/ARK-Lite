# ARK Lite · Code signing policy

[GitHub attestation for both files](https://github.com/TogenTN/ARK-Lite/attestations/88040149) · [Signed proof](docs/verification/ark-lite-2.6.sigstore.json) · [Проверка файлов](#проверка-файлов)

**Windows status** · The current `ArkLite.exe` has no Windows Authenticode publisher signature. Keep Windows security enabled. If the origin or contents of your download are uncertain, stop before running it.

**Для Windows** · У текущего `ArkLite.exe` нет подписи издателя Authenticode. Оставь защиту Windows включённой. Если источник или содержимое архива вызывает сомнения, не запускай приложение.

[Release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1) · [Original build](https://github.com/TogenTN/ARK-Lite/actions/runs/52366868418) · [Source commit](https://github.com/TogenTN/ARK-Lite/commit/0bf37c154b9c6f899477c252aa3b9fa36eba1dd0)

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

The check establishes file identity. A GitHub signature does not certify the safety of an application or change Windows SmartScreen behavior.

GitHub сверяет ZIP с архивом исходной сборки и проверяет `ArkLite.exe` внутри. Подтверждение позволяет проверить, что у тебя те же файлы. Оно не гарантирует безопасность приложения и не меняет предупреждения Windows.
