# Архитектура

> Как устроено: платформа, проекты, компоненты, API Windows. Поведение — requirements.md, почему так — decisions.md. Версии пакетов — только `Directory.Packages.props`.

## ARC-01 Платформа
- **.NET 10 (LTS)**, `global.json` с `rollForward: latestPatch`. .NET 11 (STS) не использовать.
- **WinUI 3, Windows App SDK 2.x** (ADR-001). TFM `net10.0-windows10.0.26100.0`, `TargetPlatformMinVersion` `10.0.22621.0` (ADR-002).
- `win-x64` — основная; `win-arm64` собирается, не тестируется.
- **Unpackaged, self-contained** (ADR-003): `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`, `EnableMsixTooling=true` (без него PRI не попадает в publish → `XamlParseException`). Публикация папкой, `PublishReadyToRun=true`; Native AOT — эксперимент P2.
- `app.manifest`: `asInvoker`, `longPathAware=true`, DPI `PerMonitorV2`.
- Версия приложения — `Version` в `Directory.Build.props` (NFR-BUILD-01).

## ARC-02 Зависимости
| Пакет | Проект | Зачем |
|---|---|---|
| Microsoft.WindowsAppSDK | App | WinUI 3, окна, пикеры, TitleBar |
| Microsoft.Windows.CsWin32 | Windows | P/Invoke и COM генерацией кода (ADR-008) |
| CommunityToolkit.Mvvm | Presentation, App | MVVM source generators |
| CommunityToolkit.WinUI.Controls.SettingsControls, .Sizers | App | `SettingsCard`/`SettingsExpander`, `GridSplitter` (ADR-009) |
| Microsoft.Graphics.Win2D | App | GPU-рендер диаграмм (ADR-004) |
| WinUI.TableView | App | Сортируемые таблицы; у моделей строк нет `required`/`init` (ADR-009) |
| Microsoft.Extensions.Hosting | App | DI, конфигурация; линия 10.x, не 11.x |
| Serilog (+ Extensions.Hosting 10.x, Sinks.File) | App | Файловые логи |
| MSTest, Microsoft.Testing.Extensions.CodeCoverage | tests | ADR-011 |
| System.IO.Hashing | Core | только P3 (дубликаты) |

**Не используются:** коммерческие чарт-библиотеки, LiveCharts2/ScottPlot (нет sunburst/treemap), Toolkit DataGrid (не портирован в 8.x), XAML `Path` для сегментов, SkiaSharp (CPU-рендер), WinUIEx, `Microsoft.VisualBasic.FileIO` и `SHFileOperation` (ADR-013).

## ARC-03 Проекты
- `src/FreeSpaceManager.Core` (`net10.0`, без Windows/WinUI) — модель, агрегация, раскладки, hit-test, категории, политики, нормализация путей, настройки.
- `src/FreeSpaceManager.Windows` (CsWin32) — сканеры, тома, shell-операции, реестр.
- `src/FreeSpaceManager.Presentation` (`net10.0`) — ViewModel без типов WinUI; UI-поток, строки, пикер, сбор памяти — через интерфейсы (`IUiDispatcher`, `IStringProvider`, `IFolderPicker`, `IMemoryCompactor`), реализации — в App.
- `src/FreeSpaceManager.App` — WinUI 3: Views, адаптеры сервисов UI, Win2D-рендеры, DI.
- `tests/*.Tests` — Core, Presentation (на фейках сервисов), Windows (интеграционные, только во временных папках).
- `tools/ScanBench` — бенчмарк сканера и модели; `spikes/` — спайки I0.

Зависимости: `App → Presentation → Core`, `App → Windows → Core`. Win2D — только в App.

## ARC-04 Архитектурный стиль
- **MVVM** (CommunityToolkit.Mvvm), `x:Bind`; code-behind — только рендер и pointer-события диаграммы.
- **DI**: `Host.CreateApplicationBuilder`; сервисы — интерфейсы в Core/Windows.
- **Модель и конкурентность:** один писатель — `ModelGate` (удаление, пересканирование поддерева, замена корня); каждая мутация увеличивает `ModelVersion`. Читатели (раскладка, топ файлов, списки) работают в фоне, захватывают версию в начале и отбрасывают результат, если она изменилась (FR-MODEL-01). Писатель применяет изменения, когда активные чтения отменены и завершены (cancel + await); альтернатива — неизменяемый снимок (обосновать в ADR).
- **UI:** фоновые `Task` с `CancellationToken`, публикация через `DispatcherQueue.TryEnqueue`.

## ARC-05 Модель дерева (Core) — `FileTree`
Компактное хранение (NFR-PERF-02): массивы узлов кусками ≤ 64 КБ (без LOH), имена — в UTF-16 арене.

| Поле | Тип | Описание |
|---|---|---|
| Parent, FirstChild, NextSibling | `int` | индексы; -1 = нет |
| Generation | `int` | растёт при освобождении слота |
| NameOffset / NameLength | `int` / `ushort` | имя в арене |
| Logical, Allocated | `long` | собственный (файл) или агрегат (папка) |
| FileCount, DirCount | `int` | агрегаты |
| ExtId | `int` | индекс в таблице расширений |
| Attributes | `uint` | FILE_ATTRIBUTE_* |
| ReparseTag | `uint` | 0, если нет |
| FileId | `UInt128` или отдельная таблица | предпроверка удаления и hard links |
| LastWrite | `long` | FILETIME |
| Traits | `ushort` | IsDir, Incomplete, IsReparse, IsCloud, IsCloudNotLoaded, IsHardLinkDup, IsVirtual |

- **`NodeId`** = (index, generation); недействителен, если слот освобождён или generation не совпадает. Удалённые слоты не переиспользуются до полного F5 (ADR-016).
- Индекс потомка > индекса родителя → агрегация одним проходом снизу вверх. Полный путь — по цепочке родителей.
- После скана: атрибуция hard links (FR-SCAN-09) → агрегация → сортировка детей (размер ↓, имя без учёта регистра).
- Мутации — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`: `RemoveSubtree(NodeId)` (вычитание по предкам, учёт hard links), `ReplaceSubtree(NodeId, FileTree)` (цель сохраняет `NodeId`).

## ARC-06 Сканер (Windows) — `IScanner`
```csharp
public interface IScanner
{
    ScannerKind Kind { get; }                       // Api, Mft
    bool CanScan(ScanTarget target);
    Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options,
                               IProgress<ScanProgress> progress, CancellationToken ct);
}
```
**ApiScanner (P1):**
- Открытие **каталога**: `CreateFileW(\\?\path, FILE_LIST_DIRECTORY | SYNCHRONIZE, FILE_SHARE_READ|WRITE|DELETE, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT)`.
- Чтение: цикл `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)`, буфер 64 КБ на поток → EndOfFile, AllocationSize, FileId (128 бит), атрибуты, ReparsePointTag, время. Fallback — `FileIdBothDirectoryInfo` (нет тега → reparse-каталог не обходится).
- Параллелизм: work-stealing очередь каталогов; N = `min(ProcessorCount, 16)` для SSD/NVMe, 2 для HDD, 8 для сети; тип носителя — `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceSeekPenaltyProperty`), при ошибке — как SSD. N=1 — эталон для сравнения (FR-SCAN-04 КП2).
- Отмена: `CancellationToken` между пакетами; для сети/HDD допустим `CancelSynchronousIo`.

**Таблица обхода reparse-точек (FR-SCAN-06, ADR-014) — источник истины:**
| Запись | Условие | Поведение |
|---|---|---|
| Каталог | `IsReparseTagNameSurrogate(tag)` (junction, symlink и др.) | Не обходить; лист 0 Б, значок ссылки, тултип с целью (P2) |
| Каталог | облачный тег `IO_REPARSE_TAG_CLOUD*` | Обходить (при настройке «не раскрывать незагруженные» и `RECALL_ON_DATA_ACCESS` → лист `IsCloudNotLoaded`) |
| Каталог | прочие теги | Обходить; тег — в лог на Debug |
| Файл | любой тег | Лист; размеры из записи каталога (WOF — с уточнением, см. ниже; SYMLINK, APPEXECLINK, LX_SYMLINK — как есть) |
| Файл | `RECALL_ON_DATA_ACCESS` / `RECALL_ON_OPEN` / `OFFLINE` | Никогда не открывать |

**Жёсткие ссылки (FR-SCAN-09, ADR-007):** для обычных файлов (не reparse, не облачных) число ссылок:
1. `GetFileInformationByName(FileStatByNameInfo)` — без хэндла; наличие — через `GetProcAddress`;
2. иначе (или ФС не поддерживает класс) — `CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)` + `GetFileInformationByHandleEx(FileStandardInfo)`, без доступа к данным.
При `NumberOfLinks > 1` FileId и путь — в потокобезопасный словарь групп; владелец — минимальный путь, после скана. Ключ — FileId без серийного номера тома (скан не пересекает тома; для P2 добавить номер).

**WOF-сжатые файлы** (`compact /exe:…`, CompactOS): в записи каталога нет ни атрибута, ни тега, `AllocationSize` = 0. Поэтому у обычного не-sparse файла > 1 КБ с `AllocationSize` = 0 размер на диске уточняется тем же запросом, что и число ссылок (при включённом учёте — из того же запроса). Облачные не запрашиваются. NTFS-сжатые и sparse — корректны и без уточнения. DEDUP, вероятно, ведёт себя так же **[не проверено]**.

**MftScanner (P2):** `\\.\X:` → `FSCTL_GET_NTFS_VOLUME_DATA` → run-list `$MFT` → чтение крупными блоками → fixups → `$STANDARD_INFORMATION`, `$FILE_NAME` (без DOS-имён), `$DATA`, `$ATTRIBUTE_LIST` → дерево по parent FRN. Только NTFS + админ. Своя реализация (код WinDirStat — GPLv3, не копировать). Обязательный сравнительный тест с ApiScanner.

## ARC-07 Тома (Windows) — `IVolumeService`
Буквы — `GetLogicalDrives` (мгновенно); сведения — асинхронно, таймаут 3 с на том: `GetDiskFreeSpaceExW`, `GetVolumeInformationW` (ФС, серийный номер, кластер), тип носителя, `GetDriveKind`. Наличие Корзины на томе — для удаления (5.7). «Том недоступен» (NFR-REL-03): `ERROR_NOT_READY`/`ERROR_DEV_NOT_EXIST` при действиях и проверка тома текущего скана раз в 5 с, когда окно активно.

## ARC-08 Раскладки (Core, чистые функции)
- **SunburstLayout**: вход — `FileTree`, фокус, режим размера, maxDepth, minAngle; выход — `SunburstSegment[]` (NodeId | агрегат, ring, startAngle, sweep, colorKey) по кольцам, по возрастанию startAngle. Граничные случаи — FR-MODEL-02.
- **SunburstHitTest**: (x, y) → полярные → кольцо → бинарный поиск по startAngle.
- **TreemapLayout (P2)**: squarified + cushion; hit-test — спуск по прямоугольникам.
- **Анимация**: интерполяция двух раскладок по NodeId; появляющиеся/исчезающие сегменты — из/в нулевую дугу родителя; клики во время анимации игнорируются.

## ARC-09 Рендеринг (App) — Win2D
- `CanvasControl` + `Invalidate()`; на время анимации — `CompositionTarget.Rendering` (или `CanvasAnimatedControl` — выбрать по замеру).
- Статика колец — в `CanvasCommandList`, поверх — hover/selection.
- Сегменты < 0,3 px не рисуются; текст — `CanvasTextLayout` с проверкой вмещаемости (FR-VIZ-06).
- Палитры — `ChartPalette` (Core) по теме/HC; смена темы → перерисовка. Потеря устройства (`CreateResources`), DPI.
- Доступность (P1): `AutomationProperties.Name` + `RaiseNotificationEvent` при смене выделения (FR-VIZ-07).

## ARC-10 Категории (Core) — `FileCategoryClassifier`
Порядок классификации — FR-LIST-03. `categories.json` — embedded resource: `version`, цвет категории, расширения. Стартовый набор (расширить до ~300, владелец проверяет):
| Категория | Примеры |
|---|---|
| Видео | mp4 mkv avi mov wmv webm m4v mpg mpeg ts m2ts flv 3gp |
| Аудио | mp3 flac wav aac m4a ogg opus wma aiff alac mid |
| Изображения | jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 cr3 nef arw dng psd svg ico |
| Документы | pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt md epub djvu one |
| Архивы | zip 7z rar tar gz tgz bz2 xz zst cab lz4 |
| Образы дисков и ВМ | iso img vhd vhdx vmdk vdi qcow2 wim esd avhdx |
| Программы и библиотеки | exe dll msi msix appx sys ocx so jar apk |
| Код и dev-артефакты | cs cpp h py js ts java go rs pdb obj lib nupkg snupkg o class ipch |
| Базы данных | db sqlite sqlite3 mdf ldf ndf bak pst ost accdb mdb |
| Системные | атрибут System; etl evtx dmp tmp log cache |
| Прочее | всё остальное |

Fallback `AssocGetPerceivedType` — в Windows-слое, кэш на расширение.

## ARC-11 Shell-операции (Windows) — `IShellService`
Все вызовы — на выделенном STA-потоке с очередью сообщений (`StaThread`).

| Операция | API |
|---|---|
| Открыть | `ShellExecuteExW`, действие по умолчанию (ADR-018); предупреждение для незагруженных облачных — во ViewModel |
| Показать в Проводнике | `SHParseDisplayName` → группировка по родителю (`ExplorerSelection.Group`) → `SHOpenFolderAndSelectItems` на группу; fallback `explorer.exe /select,` |
| Свойства | `SHObjectProperties(hwnd, SHOP_FILEPATH, path, null)` — один объект |
| Открыть Корзину | `shell:RecycleBinFolder` |
| Нативное меню (P2) | `SHBindToParent` → `IShellFolder.GetUIObjectOf(IContextMenu)` → `TrackPopupMenuEx`; сабклассинг WndProc для `IContextMenu2/3` |

**Конвейер удаления (FR-ACT-06, ADR-013, ADR-017) — источник истины:**
0. **Доступность команды** (при смене выделения): для каждого объекта — `DeletionPolicy` (5.8) на каноническом пути и пригодность для Корзины (п. 3). Хотя бы один Block, «нельзя в Корзину» или том недоступен → «Удалить» недоступна с подсказкой. Сведения о Корзине тома кэшируются на время скана.
1. **Политика повторно** перед операцией: Block → не удалять, причина в итоге.
2. **Существование:** открыть с `FILE_READ_ATTRIBUTES | FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS` (облачные — тоже можно: только атрибуты) → сравнить FileId (у файлов — и размер + LastWrite) с моделью. Расхождение → не удалять, «объект изменился после сканирования».
3. **Пригодность для Корзины:** том локальный Fixed или Removable с NTFS/ReFS/exFAT/FAT32, `SHQueryRecycleBinW(root)` успешен, полный путь < 260; сетевые пути непригодны.
4. **Операция:** `IFileOperation` (CLSID_FileOperation) на STA-потоке; `SetOwnerWindow(hwnd)`; флаги `FOFX_RECYCLEONDELETE | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING`. `FOFX_ADDUNDORECORD` не использовать до P3.
5. **Страховка:** в `IFileOperationProgressSink.PreDeleteItem(dwFlags, item)` нет `TSF_DELETE_RECYCLE_IF_POSSIBLE` (0x80) → вернуть `COPYENGINE_E_USER_CANCELLED`. Это останавливает **весь остаток** операции (ADR-013), поэтому операция повторяется без этого объекта, а он — в итог «не удалось: Корзина недоступна».
6. **Итог** — по объектам из `PostDeleteItem(hrDelete, psiNewlyCreated)`, а не по `PerformOperations`. Успех — `SUCCEEDED(hrDelete)` (не `== S_OK`: при перемещении приходит `0x00270008`): `psiNewlyCreated != null` → в Корзине; без него → уничтожено — ошибка страховки, лог Error. Неуспех (занят — `0x80270027`, нет прав) → «Не удалось удалить» с текстом Windows. Отмена пользователем — через sink между объектами.

## ARC-12 Защищённые пути (Core) — `DeletionPolicy`
Чистая функция `Evaluate(canonicalPath, attributes, KnownPaths) → Allow | Warn(reason) | Block(reason, hint)`. Списки — FR-ACT-08. `KnownPaths` (Windows, профили, Known Folders, папки приложения и данных) — из Windows-слоя (`SHGetKnownFolderPath`, `ProfileList` в реестре — только чтение). Канонизация — `PathCanonicalizer` (Windows): `GetFinalPathNameByHandleW` + `GetLongPathNameW`, регистр, завершающие символы.

## ARC-13 Интеграция с Проводником (Windows) — `IExplorerIntegration`
Источник истины по ключам реестра; читать и писать — только их. Для каждого `<base>` из `Directory`, `Directory\Background`, `Drive`:
```
HKCU\Software\Classes\<base>\shell\FreeSpaceManager
    (Default)/MUIVerb = "Анализировать занятое место" (на языке UI)
    Icon              = "<exe>,0"
    MultiSelectModel  = "Single"
    \command (Default) = "<exe>" "%V"
```
Для диска приходит `C:"` → нормализуется (FR-SCAN-02). Регистрация/снятие — из настроек и CLI (FR-INT-01); при смене языка — перерегистрация.

## ARC-14 Настройки и язык
Настройки — ADR-012, `src/FreeSpaceManager.Core/Settings/`. Язык: `ApplicationLanguages.PrimaryLanguageOverride` задаётся **при каждом старте до загрузки ресурсов** (в unpackaged не сохраняется); смена — после перезапуска.

## ARC-15 Логирование и ошибки
Serilog → `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-{pid}-.log` (файл на процесс, ротация по дням и 5 МБ, 10 файлов; при старте удалять старше 14 дней). Уровень Information; полные пути — только Debug. Глобальные обработчики `Application.UnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` → лог + `ContentDialog`. Диагностика: `FSM_UI_LAG_PROBE=1` — детектор задержек UI-потока, `FSM_LOG_DEBUG=1` — уровень Debug.

## ARC-16 Внутренние под-бюджеты
Пользовательские бюджеты — NFR-PERF-01..06. Ориентиры: hit-test ≤ 0,1 мс; `CanvasCommandList` после смены фокуса ≤ 16 мс; прогресс ≤ 10 раз/с.

## ARC-17 Известные ограничения
- Под админом drag&drop из Проводника и `StartDragAsync` не работают (UIPI); старые `Windows.Storage.Pickers` — тоже, поэтому только `Microsoft.Windows.Storage.Pickers`.
- Shell API ненадёжны для путей ≥ 260 и имён с точкой/пробелом в конце → удаление недоступно (5.7 п. 3), остальные действия при отказе показывают причину.
- Удаление в Корзину не освобождает место до её очистки (ADR-010).
- Размеры открытых на запись файлов в записях каталога могут быть устаревшими.
- ADS не учитываются в P1.
- `System Volume Information` недоступна → попадает в «неучтённое».
- Перечисление незагруженной облачной папки подтягивает из облака список имён (не содержимое).
- Symlink в тестах без Developer Mode/админа не создать → такие тесты `Inconclusive`.
- Defender ненадолго держит только что записанные файлы → очистка в тестах с повторами (до 2 с).

## ARC-18 Факты Windows (справка; [не проверено] — проверить перед использованием)
- `FileSystemEnumerable<T>` использует `FileFullDirectoryInformation` с буфером 4 КБ и не отдаёт AllocationSize и FileId.
- `FSCTL_ENUM_USN_DATA` не даёт размеров → MFT-режиму нужен разбор `$MFT`. Ускорение MFT ~10–50× **[не проверено]**.
- Облачные атрибуты: `RECALL_ON_DATA_ACCESS` 0x400000, `RECALL_ON_OPEN` 0x40000, `OFFLINE` 0x1000.
- `GetFileInformationByName` помечена как prerelease, минимальная ОС в документации не указана (ожидается Win11 24H2+) **[не проверено]**; на стенде (26200) работает.
- `%V` в ключах меню Проводника на Learn не описан **[не проверено]**; на практике работает для Directory, Directory\Background, Drive.
- `SHOpenFolderAndSelectItems` выделяет только в пределах одной папки; `SHObjectProperties` — один объект.
- Toolkit DataGrid не портирован в 8.x, Labs DataTable — prerelease → `WinUI.TableView`.
