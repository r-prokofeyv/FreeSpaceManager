# 07. Заметки по исследованию (2026-11-20)

> Справочный документ: на что опирается спецификация. Пометка **[не проверено]** — факт не подтверждён первоисточником; перед использованием проверить.

## 1. Аналоги — что брать
| Продукт | Взять | Избежать |
|---|---|---|
| WizTree 4.34 | Скорость (MFT), вкладка крупнейших файлов, список расширений, экспорт CSV, «зарезервированное/неучтённое» место | Дубликаты только по имени/размеру |
| WinDirStat 2.9.x (GPLv3) | Связанные виды (treemap + sunburst + flame), вкладка Largest Files, «Physical Size», hard links, исключения reparse points, MFT-режим | Перегруженный UI; код GPL не копировать |
| TreeSize | Колонки размера/доли в дереве | Paywall функций |
| SpaceSniffer | Синтаксис фильтров (`*.jpg;>1mb;<3months`) — для P2 | «Шумный» treemap |
| DaisyDisk (macOS) | **Модель взаимодействия**: клик = зум, центр = вверх, hover ↔ сайдбар, «N мелких объектов», Collector (у нас — «Отложенное»), защищённые папки, «скрытое место» | — |
| Filelight / Scanner | Радиальные кольца, раскраска по ветке | Старый UI, нет списков |
| ncdu/gdu | Сортированный список с полосами — всегда полезен | — |
| Параметры Windows → Память | Категории, «Освобождается X» | Нет детализации |

Пробелы рынка, которые закрывает приложение: современный Fluent sunburst + «Отложенное» на Windows, честный переключатель «на диске / логический», корректная работа с OneDrive-заглушками.

## 2. Визуализация
- Sunburst лучше передаёт **глубину** и в исследовании Stasko et al. (2000) предпочтён пользователями (51 vs 9) при равной или лучшей эффективности задач; treemap лучше использует площадь и показывает «где масса», но хуже читается иерархия.
- Мелочь агрегировать (угол < ~1°), подписи — только на крупных дугах.
- Рендер: Win2D (GPU, Direct2D) — рекомендовано; SkiaSharp `SKXamlCanvas` — CPU; Composition ShapeVisual — для оверлеев; XAML Path — нет.
- Hit-test — математика по раскладке (полярные координаты + бинарный поиск).

## 3. Сканирование — ключевые факты
- `FileSystemEnumerable<T>` использует `NtQueryDirectoryFile(FileFullDirectoryInformation)`, буфер по умолчанию 4 КБ; **не отдаёт AllocationSize и FileId** публично.
- `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo/FileIdBothDirectoryInfo)` — единственный документированный Win32-способ получить логический и allocated размер, FileId и атрибуты пакетом без открытия файлов.
- `FSCTL_ENUM_USN_DATA` не даёт размеров → для MFT-режима нужен разбор `$MFT`.
- Атрибуты облачных заглушек: `RECALL_ON_DATA_ACCESS` (0x400000), `RECALL_ON_OPEN` (0x40000), `OFFLINE` (0x1000); файлы с ними нельзя открывать/читать. У **каталога** `RECALL_ON_DATA_ACCESS` означает, что его содержимое виртуализировано: перечисление подтягивает из облака список (не содержимое файлов).
- Reparse: каталоги OneDrive (CfAPI) сами несут облачный тег → критерий «не обходить» — только теги-суррогаты имени (`IsReparseTagNameSurrogate`: junction, symlink). Файлы с WOF/DEDUP/CLOUD-тегами — реальные файлы, считать. Политика — ADR-014, таблица — 03 §5.2.
- WOF (`compact /exe:lzx`): `wof.sys` скрывает reparse-точку — в `FileIdExtdDirectoryInfo` атрибуты без `REPARSE_POINT`, тег 0, `AllocationSize` = 0; `GetFileInformationByName(FileStatByNameInfo)`, `FileStandardInfo`, `GetCompressedFileSizeW` дают сжатый размер (файл 1,1 МБ → 12 288 Б). Проверено в I1 (Win11 26200), см. 03 §5.2.
- Hard links: `GetFileInformationByName(FileStatByNameInfo)` (без хэндла; помечено prerelease; минимальная ОС в документации не указана — ожидается Win11 24H2+ **[не проверено]**) или хэндл с `FILE_READ_ATTRIBUTES` + `FileStandardInfo`.
- Неучтённое место = занято (`GetDiskFreeSpaceExW`) − сумма скана.
- .NET 5+ System.IO сам поддерживает длинные пути; для своих P/Invoke — префикс `\\?\` и `longPathAware` в манифесте.
- Удаление в Корзину — `IFileOperation` + `FOFX_RECYCLEONDELETE`. Если Корзина недоступна (USB, сеть, квота, путь ≥ 260), shell удаляет объект безвозвратно (с вопросом при `FOF_WANTNUKEWARNING`, иначе — молча). `SHFileOperation` и `Microsoft.VisualBasic.FileIO` (обёртка над ним) не используются — ADR-013.
- Показать в Проводнике — `SHOpenFolderAndSelectItems` (мультивыделение только в пределах одной папки). `SHObjectProperties` — один объект.
- Контекстное меню: `"%V"` для диска даёт `"C:\"` → по правилам разбора командной строки аргумент `C:"` — нормализовать. Официальное описание `%V` на Learn не найдено **[не проверено]**, на практике работает для Directory, Directory\Background, Drive.
- `PrimaryLanguageOverride` в unpackaged-приложении не сохраняется между запусками — задавать при каждом старте.
- Память: наивные классы ~150–250 Б/узел; компактные массивы + арена имён ~90–100 Б/узел **[оценка]**.
- MFT-режим: ускорение ~10–50× относительно API-обхода **[не проверено]** — единственная оценка в спецификации; цель задана в NFR-PERF-01.

## 4. Платформа
- Поддержка: 2.x — до 2027-04-29; 1.8 — обслуживание завершено 2026-09-24; 1.7 — вне поддержки с 2026-03-18.
- WinAppSDK: 1.7 — `TitleBar`; 1.8 — метапакет, `Microsoft.Windows.Storage.Pickers` (работают под админом); 2.0 — semver, `SystemBackdropElement`; 2.1.3 — авто drag-регионы `TitleBar`; 2.2 — `ApplicationData.GetForUnpackaged()`; 2.7.0 — текущий stable (2026-11-17).
- Single-file publish поддерживается для unpackaged self-contained (с 1.5); Native AOT — с 1.6 (CsWinRT ≥ 2.1.1).
- Под админом: drag&drop из Проводника заблокирован UIPI; `StartDragAsync` не поддерживается.
- Toolkit DataGrid не портирован в 8.x; Labs DataTable — prerelease → `WinUI.TableView`.

## 5. Источники
- Release channels WinAppSDK: https://learn.microsoft.com/windows/apps/windows-app-sdk/release-channels
- WinAppSDK 2.0 release notes: https://learn.microsoft.com/windows/apps/windows-app-sdk/release-notes/windows-app-sdk-2-0
- Unpackaged / single-file: https://learn.microsoft.com/windows/apps/package-and-deploy/unpackage-winui-app
- Self-contained deploy: https://learn.microsoft.com/windows/apps/package-and-deploy/self-contained-deploy/deploy-self-contained-apps
- Политика поддержки .NET: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- Explorer context menu (packaged): https://learn.microsoft.com/windows/apps/desktop/modernize/integrate-packaged-app-with-file-explorer
- Sparse packages: https://learn.microsoft.com/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps
- ItemsView: https://learn.microsoft.com/windows/apps/develop/ui/controls/itemsview
- Toolkit DataGrid (archive): https://learn.microsoft.com/dotnet/communitytoolkit/archive/windows/datagrid
- FileSystemEnumerator source: https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/IO/Enumeration/FileSystemEnumerator.Windows.cs
- Custom enumeration (Jeremy Kuhne): https://learn.microsoft.com/archive/blogs/jeremykuhne/custom-directory-enumeration-in-net-core-2-1
- FindFirstFileExW: https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-findfirstfileexw
- FSCTL_ENUM_USN_DATA: https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_enum_usn_data
- GetCompressedFileSizeW: https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getcompressedfilesizew
- GetFileInformationByName: https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-getfileinformationbyname
- File attribute constants: https://learn.microsoft.com/windows/win32/fileio/file-attribute-constants
- Placeholders guidance: https://learn.microsoft.com/windows-hardware/drivers/ifs/placeholders_guidance
- File path formats (.NET): https://learn.microsoft.com/dotnet/standard/io/file-path-formats
- IFileOperation::SetOperationFlags: https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags
- SHOpenFolderAndSelectItems: https://learn.microsoft.com/windows/win32/api/shlobj_core/nf-shlobj_core-shopenfolderandselectitems
- AssocGetPerceivedType: https://learn.microsoft.com/windows/win32/api/shlwapi/nf-shlwapi-assocgetperceivedtype
- RecycleOption: https://learn.microsoft.com/dotnet/api/microsoft.visualbasic.fileio.recycleoption
- Win2D: https://learn.microsoft.com/windows/apps/develop/win2d , https://github.com/microsoft/win2d
- Mica: https://learn.microsoft.com/windows/apps/design/style/mica
- WizTree what's new: https://diskanalyzer.com/whats-new
- WinDirStat changelog: https://github.com/windirstat/windirstat/blob/master/CHANGELOG.md
- DaisyDisk guide: https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/ , https://daisydiskapp.com/guide/4/en/DeletingFiles/
- Stasko & Zhang 2000 (InfoVis, метод sunburst): https://faculty.cc.gatech.edu/~john.stasko/papers/infovis00.pdf
- Stasko et al. 2000 (IJHCS, сравнительная оценка sunburst vs treemap; цифры 51 vs 9 **[не проверено]**): https://faculty.cc.gatech.edu/~john.stasko/papers/ijhcs00.pdf
- Squarified treemaps: https://www.win.tue.nl/~vanwijk/stm.pdf
- NuGet: https://www.nuget.org/packages/Microsoft.WindowsAppSDK , …/CommunityToolkit.Mvvm , …/Microsoft.Graphics.Win2D , …/WinUI.TableView , …/Microsoft.Windows.CsWin32
