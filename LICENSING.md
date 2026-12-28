# ARK Lite licensing

Copyright (C) 2026 TogenTN

**SPDX-License-Identifier: GPL-3.0-only**

The original ARK Lite launcher, tests, build scripts, translations, documentation and original project artwork in this revision are available under the [GNU General Public License version 3 only](LICENSE), except where a file or component carries separate terms. You may run, share and modify the launcher. When distributing a modified version, keep it under GPLv3 and make the corresponding source available to recipients. The software comes without warranty to the extent permitted by law. The license text controls.

The game, its DLC, mods, third-party names, logos and trademarks remain with their respective owners. The project license grants no rights to ARK or Steam content. You need your own entitlement to play. A fork does not carry the original project's signing credentials or endorsement.

## Sources and component notices

New Windows packages include this file, the full license, build instructions and application source inside `ArkLite-Source.zip`. The license can also be read in **F1 → About and licenses → Licenses**. The unmodified [2.6 Beta 1 release](https://github.com/TogenTN/ARK-Lite/releases/tag/v2.6.0-beta.1) was packaged before these notices were added. Its ZIP, source tag and GitHub verification statement remain unchanged.

The following components retain their own terms. See [third-party notices](ArkLite/Notices.txt), `THIRD-PARTY-NOTICES.txt` in the package and [build and relinking instructions](BUILD.md). The links point to source revisions listed by the packages. Use the NuGet lock files and the SDK in [global.json](global.json) when rebuilding.

| Component | Terms | Corresponding source |
| --- | --- | --- |
| SteamKit2 3.5.0 | LGPL 2.1 | [Included archive](third-party/SteamKit-source.zip) · [Upstream](https://github.com/SteamRE/SteamKit/tree/49387aec55c24104946af7a7b160148358e538b4) |
| QRCoder 1.10.0 | MIT | [Source](https://github.com/Shane32/QRCoder/tree/5b9e5213b89adacf5354a7297b1c32ffb6507676) |
| protobuf-net and protobuf-net.Core 3.4.30 | Apache 2.0 | [Source](https://github.com/protobuf-net/protobuf-net/tree/f24c4c97bb146d763425a04b6b8dd7fd89219ef3) |
| ZstdSharp.Port 0.8.8 | MIT | [Source](https://github.com/oleg-st/ZstdSharp/tree/2cd0c019693bc786a5fe5c3be94e107b24e7267e) |
| .NET and Windows Desktop runtime 10.0.13 | MIT and upstream notices | [Source](https://github.com/dotnet/dotnet/tree/4099f83977f4d29604a9aeb971fb0a7bc1d5f699) |
| System.IO.Hashing 10.0.12 | MIT | [Source](https://github.com/dotnet/dotnet/tree/95017c711e6afc1085133d440e42b4bd78155701) |

## По-русски

Собственный код ARK Lite и другие авторские материалы этой редакции распространяются по [GPL-3.0-only](LICENSE). Лаунчером можно пользоваться, делиться и вносить изменения. При распространении изменённой версии сохрани GPLv3 и предоставь получателям доступ к соответствующему исходному коду. Программа поставляется без гарантий в пределах, разрешённых законом.

Игры, DLC, моды и товарные знаки принадлежат их правообладателям. У библиотек остаются их собственные лицензии. Ссылки на исходники приведены в таблице выше. Для сборки и замены SteamKit2 см. [BUILD.md](BUILD.md).

В новых сборках полный текст лицензии можно открыть через **F1 → О программе и лицензии → Лицензии**. Файлы `LICENSE` и `LICENSING.md` входят в `ArkLite-Source.zip`. Опубликованный архив 2.6 Beta 1 собран раньше и оставлен без изменений.
