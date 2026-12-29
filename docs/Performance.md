# ARK Lite 2.7 Beta 3

## Что изменилось

Проверку Evolved и замер папки можно свернуть кнопкой **В фон**. Нажми индикатор вверху, чтобы вернуться. Если в это время открыта форма, результат проверки дождётся, пока ты закончишь. При скачивании больших пакетов общая шкала показывает прогресс всей установки, а поле **Текущий файл** показывает ход его проверки.

**Быстрый** режим на SSD может обрабатывать до шести крупных файлов одновременно. При ограниченном свободном месте лаунчер уменьшает число одновременных операций. Для меньшей нагрузки включи **Щадящая обработка** в настройках. Пункты меню Ascended используют проверенные локальные списки файлов. При изменении списка прошлый расчёт пересчитывается.

## Замеры на одном ПК

В столбцах указано время выполнения. Проверки папки, списков и модов повторялись после первого чтения. Пример сжатия использует отдельные копии на NVMe.

| Операция | Beta 2 | Beta 3 |
| --- | ---: | ---: |
| Замер всей папки Evolved, 130 040 файлов | 5,32 с | 1,36 с |
| Анализ ресурсов Evolved, 80 354 файла | 3,45 с | 2,25 с |
| Чтение журнала сжатия | 80 мс | 38 мс |
| Быстрое сжатие 32 файлов, 273,59 МБ | 300 мс | 258 мс |
| Чтение списков Ascended, 10 пакетов Steam | 189 мс | 18 мс |
| Поиск 79 модов Ascended | 73 мс | 28 мс |
| Расчёт прошлого патча при первом обращении | 1,72 с | 1,04 с |
| Повторный расчёт прошлого патча | 1,07 с | 21 мс |
| Подготовка 20 экранов интерфейса | 377 мс | 290 мс |

На диске уже лежала сжатая игра. По всей папке Evolved размер без сжатия оценён в 468,38 ГБ, занято 242,00 ГБ. Разница составила 226,38 ГБ, или 48,33%. Замер учитывает размер кластера. Обе версии получили одинаковые результаты. Новая версия не выполняла повторного сжатия установленной игры.

В тесте быстрого режима время уменьшилось на 14%. По короткому тесту нельзя предсказать длительность сжатия всей игры. Первый обход папки после долгого перерыва может занять минуты. Время при первом чтении сильно зависит от кэша Windows. Влияние на FPS и загрузку карт здесь не измерялось.

## Benchmark notes

These local measurements compare the two Windows builds on one PC. They cover the launcher and file operations. In-game performance, an online Steam download and a live update were outside this test.

- The harness ran the two builds in the order Beta 2, Beta 3, Beta 3, Beta 2. Samples use the same local inputs. Each pass started a new test process. No OS cache was flushed. The comparison uses medians of six repeated samples per build, four for whole-folder measurement and eight for the Fast compression sample. First estimates use the first call in each of two processes per build. Times are rounded for display.
- The Evolved inventory matched for all 80,354 candidates, including 69,251 owned files and 11,103 previously unhelpful attempts. Both versions returned identical whole-folder reports. The first inventory in the series needed 251 seconds on the earlier build. Subsequent calls benefited from cached filesystem metadata. There is no matched cold-start comparison.
- The Fast compression test wrote fresh copies of 32 Evolved resources totaling 273,586,059 bytes on a separate NVMe volume. The median time fell from 299.5 to 257.5 ms. All 16 runs saved 156,876,800 bytes. SHA-256 was checked after each run. The timed segment excludes sample preparation and the independent post-run verification. The launcher's own integrity checks stayed enabled.
- On the first Ascended catalog read, managed allocations fell from 144.88 to 4.27 MB. Reading the same catalogs again took 18.3 ms versus 189.3 ms previously. Enumerating 79 installed mods took 28.4 ms versus 72.7 ms. The UI check measures WPF layout of 20 sample pages, excluding GPU rendering.
- The historical estimate ran with 331 files and 368,059 chunks. The estimate for 45 changes remained identical. Reopening it requires up-to-date local inputs. Only an immutable summary is reused, after checking the installed build, depot selection, cluster size, current and prior manifest digests, and any local receipt. Actual transfers and commits still validate complete plans.
- Full index construction varied considerably. In the mixed test it took 187 ms versus 157 ms in Beta 2. In an isolated test with 18 repeated samples per build it took 157 ms versus 169 ms. All index digests matched. Managed allocations fell from 80.84 to 72.50 MB. The timings do not establish a reliable speed improvement for this step.
- Managed allocations are the cumulative bytes allocated during the measured operation. They do not measure total RAM use.

## Update and recovery

For a five-file rehearsal on isolated copies, 14.23 GB out of a 15.35 GB target came from existing blocks. The simulated older installation included 1.12 GB of generated data. A simulated Steam login and local block source replaced the network. The transfer estimate was 875 MB. SHA-1, SHA-256, metadata and restoration of disk allocation passed. The test finished in 4 min 19 s including setup and restoration. This is a single run.

A separate interruption during a first install used 7.76 GB of local blocks for an 8.53 GB target after a version change. A scaled test covered all 45 changed files, including interruption, reopening and rollback. Tests also exercised altered and locked manifests, corrupted files, pause and cancellation, and keeping verified files locked until commit. See [Ascended](Ascended.md) for limits and recovery.

## Repeating the checks

The [build script](../scripts/build.ps1) runs `fast27` against generated fixtures. From a disposable NTFS working directory outside Steam on a data drive, the optional test executable accepts the following arguments.

| Command arguments | Purpose |
| --- | --- |
| `perf27 ase <SteamRoot> 4` | Read installed Evolved metadata and compare inventory digests |
| `perf27 journal <SteamRoot> 4` | Read the existing compression ledger |
| `perf27 asa <SteamRoot> 4` | Read the Ascended catalog, inventory and mods |
| `perf27 patch <SteamRoot> 4` | Read a compatible pair of local depot histories and estimate the previous patch |
| `perf27 index <SteamRoot> 10` | Measure full installed index construction separately |
| `perf27 ui <SteamRoot> 4` | Measure preview layout |
| `disk24 <EvolvedFolder>` | Produce the whole-folder report |
| `compat27 <SteamRoot>` | Compare saved index and recovery layout identities between builds |
| `pack-speed27 <SteamRoot> Fast auto auto auto auto` | Compress only fresh copies of a bounded sample and verify their contents |
| `hash-speed27` | Compare streaming reads on one generated 256 MB fixture |

Run the optional tests separately from active gameplay and Steam transfers. The copy-based tests require free space and can be I/O intensive. They do not sign into Steam or change the installed games.
