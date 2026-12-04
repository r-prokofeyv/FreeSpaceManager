# 07. Факты из исследования

> Только то, что не записано в 03/06 и может понадобиться в работе. **[не проверено]** — перед использованием проверить по первоисточнику.

## §1 Идеи аналогов (для будущих этапов)
| Продукт | Что взять |
|---|---|
| WizTree | Вкладка крупнейших файлов, список расширений, экспорт CSV, «неучтённое» место |
| WinDirStat (GPLv3 — только идеи) | Связанные виды (treemap + sunburst), «Physical Size», MFT-режим |
| SpaceSniffer | Синтаксис фильтров `*.jpg;>1mb;<3months` — для поиска P2 |
| DaisyDisk | Модель взаимодействия: клик = зум, центр = вверх, hover ↔ сайдбар, «N мелких объектов» |
| ncdu/gdu | Сортированный список с полосами долей |

## §2 Визуализация
- Sunburst лучше передаёт глубину; в сравнении Stasko et al. (2000) пользователи предпочли его treemap (51 vs 9 **[не проверено]**). Treemap лучше использует площадь, хуже показывает иерархию.
- Источники: https://faculty.cc.gatech.edu/~john.stasko/papers/ijhcs00.pdf ; squarified treemap — https://www.win.tue.nl/~vanwijk/stm.pdf

## §3 Windows: факты, не вошедшие в 03
- `FileSystemEnumerable<T>` использует `FileFullDirectoryInformation` с буфером 4 КБ и не отдаёт AllocationSize и FileId.
- `FSCTL_ENUM_USN_DATA` не даёт размеров → MFT-режиму нужен разбор `$MFT`. Ускорение MFT ~10–50× **[не проверено]**.
- Облачные атрибуты: `RECALL_ON_DATA_ACCESS` 0x400000, `RECALL_ON_OPEN` 0x40000, `OFFLINE` 0x1000.
- `GetFileInformationByName` помечена как prerelease, минимальная ОС в документации не указана (ожидается Win11 24H2+) **[не проверено]**; на стенде (26200) работает.
- `%V` в ключах меню Проводника на Learn не описан **[не проверено]**; на практике работает для Directory, Directory\Background, Drive.
- `SHOpenFolderAndSelectItems` выделяет только в пределах одной папки; `SHObjectProperties` — один объект.
- Под админом не работают drag&drop из Проводника (UIPI), `StartDragAsync`, старые `Windows.Storage.Pickers`.
- Toolkit DataGrid не портирован в 8.x, Labs DataTable — prerelease → `WinUI.TableView`.
- Память: компактные массивы + арена имён ~90–150 Б/узел (замер — `docs/perf.md`).
