# ARK Lite · Code signing policy

**Windows status** · The current `ArkLite.exe` has no Windows Authenticode publisher signature. Keep Windows security enabled. If the origin or contents of your download are uncertain, stop before running it.

**Для Windows** · У текущего `ArkLite.exe` нет подписи издателя Authenticode. Оставь защиту Windows включённой. Если источник или содержимое архива вызывает сомнения, не запускай приложение.

[Release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1) · [Original build](https://github.com/TogenTN/ARK-Lite/actions/runs/52366868418) · [Source commit](https://github.com/TogenTN/ARK-Lite/commit/0bf37c154b9c6f899477c252aa3b9fa36eba1dd0)

## Release match v1

The GitHub Actions verification for ARK Lite 2.6 Beta 1 compares the exact published ZIP with the original Windows workflow artifact. It extracts the single `ArkLite.exe` entry without running it and checks its digest against the internal checksums. The published ZIP and the EXE are the two subjects of the signed statement. The verification runs after publication. Its signing commit identifies the verifier. The `source.commit` field records the original build.

The predicate type is `https://github.com/TogenTN/ARK-Lite/blob/main/SIGNING.md#release-match-v1`. The JSON records the repository and commit in `source`, the original workflow, run, attempt and artifact in `build`, the tag, release, ZIP asset and digest in `release`, and the extracted executable name and digest in `member`.

| File | SHA-256 |
| --- | --- |
| `ARK-Lite-2.6-Windows-x64.zip` | `5cda00ad46e02463a3024c8368fb9655cd923835b7a20b0af56448faf5efe533` |
| `ArkLite.exe` | `a685be566056500ac5184d4f1d0798fa136a652fa8846d87021a8b471a9205c7` |

The check establishes file identity. A GitHub signature does not certify the safety of an application or change Windows SmartScreen behavior.

GitHub сверяет ZIP с архивом исходной сборки и проверяет `ArkLite.exe` внутри. Подтверждение позволяет проверить, что у тебя те же файлы. Оно не гарантирует безопасность приложения и не меняет предупреждения Windows.
