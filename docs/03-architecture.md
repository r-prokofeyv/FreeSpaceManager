# 03. Архитектура и технический стек

> Версии проверены по nuget.org / learn.microsoft.com на **2026-11-20**. В итерации I0 агент перепроверяет актуальность (в пределах указанной мажорной/минорной линии) и фиксирует фактические версии в `Directory.Packages.props` — после этого **источник истины по версиям — `Directory.Packages.props`**, а таблица ниже обновляется. Смена мажорной версии — только через ADR.

## 1. Платформа

| Параметр | Значение | Обоснование |
|---|---|---|
| .NET | **.NET 10 (LTS)**, SDK 10.0.4xx (установлен 10.0.401); `global.json` с `rollForward: latestPatch` | LTS до 2028-11-14; .NET 8/9 вне поддержки с 2026-11-10; .NET 11 — STS (не использовать) |
| UI | **WinUI 3, Windows App SDK 2.7.x** | ADR-001; 1.8 — обслуживание завершено 2026-09-24 |
| TFM | `net10.0-windows10.0.26100.0` | SDK Windows 11 24H2 |
| TargetPlatformMinVersion | `10.0.22621.0` (Windows 11 22H2) | ADR-002 |
| Архитектуры | `win-x64` (основная), `win-arm64` (собирается, не тестируется) | |
| Упаковка | Unpackaged: `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`; `EnableMsixTooling=true` (без него PRI приложения не попадает в папку publish — I0, S3) | ADR-003 |
| Публикация | Папка, `PublishReadyToRun=true`; Native AOT — эксперимент P2 | |
| Манифест | `app.manifest`: `asInvoker`, `longPathAware=true`, DPI `PerMonitorV2`, supportedOS Win10/11 | |
| Версия приложения | SemVer в `Directory.Build.props` (`Version`), показывается в «О программе» | NFR-BUILD-01 |

Шаблона WinUI 3 в `dotnet new` из коробки нет: csproj приложения создаётся вручную по документации Learn (или шаблоном Visual Studio 2026, если доступен) — агент фиксирует итоговый csproj в I0.

## 2. NuGet-пакеты (Central Package Management)

| Пакет | Версия (2026-11-20) | Проект | Назначение | Примечание |
|---|---|---|---|---|
| Microsoft.WindowsAppSDK | 2.7.0 | App | WinUI 3, окна, пикеры, TitleBar | метапакет |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.2957 | App | Сборка | пинить только при конфликте |
| Microsoft.Windows.CsWin32 | 0.3.371 | Windows | P/Invoke и COM генерацией кода | `PrivateAssets=all` |
| CommunityToolkit.Mvvm | 8.4.2 | App | MVVM source generators | |
| CommunityToolkit.WinUI.Controls.SettingsControls | 8.2.251219 | App | `SettingsCard`/`SettingsExpander` | совместимость с WinAppSDK 2.x — спайк S1 (ADR-009) |
| CommunityToolkit.WinUI.Controls.Sizers | 8.2.251219 | App | `GridSplitter` | то же |
| CommunityToolkit.WinUI.Converters / Extensions | 8.2.251219 | App | опционально | предпочитать функции в `x:Bind` |
| Microsoft.Graphics.Win2D | 1.4.0 | App | GPU-рендер диаграмм | |
| WinUI.TableView | 1.5.2 | App | Сортируемые/фильтруемые таблицы | для AOT — `[GeneratedBindableCustomProperty]` |
| Microsoft.Extensions.Hosting | последняя **10.0.x** (10.0.15) | App | DI, конфигурация, ILogger | не поднимать до 11.x |
| Serilog, Serilog.Extensions.Hosting, Serilog.Sinks.File | 4.4.0 / 10.0.0 / 7.0.0 | App | Файловые логи | Extensions.Hosting 10.0.0 — линия Microsoft.Extensions 10.x (11.0.0 тянет 11.x) |
| MSTest | 4.5.3 | tests | Тесты на Microsoft.Testing.Platform | ADR-011 |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | tests | Покрытие (`--coverage`) | ADR-011 |
| System.IO.Hashing | актуальная 10.x | Core (P3) | XxHash3 для дубликатов | только P3 |

**Не используются:** коммерческие чарт-библиотеки (Syncfusion/Telerik/ComponentOne), LiveCharts2/ScottPlot (нет sunburst/treemap), Toolkit DataGrid (не портирован в 8.x), XAML `Path` для сегментов, SkiaSharp (CPU-рендер в `SKXamlCanvas`), WinUIEx (min-size и иконка есть в `AppWindow`), `Microsoft.VisualBasic.FileIO` для удаления (ADR-013).

## 3. Структура решения

```
FreeSpaceManager/
├─ AGENTS.md, CLAUDE.md (= @AGENTS.md)
├─ Directory.Build.props      # Nullable, TreatWarningsAsErrors, AnalysisLevel, Version, RestorePackagesWithLockFile
├─ Directory.Packages.props   # CPM — источник истины по версиям
├─ global.json, .editorconfig, .gitignore, FreeSpaceManager.slnx
├─ docs/                      # спецификация; perf.md, progress.md, checklists/, reviews/
├─ src/
│  ├─ FreeSpaceManager.Core/      # net10.0 — без Windows/WinUI: модель, агрегация, раскладки, hit-test, категории, политики, нормализация путей
│  ├─ FreeSpaceManager.Windows/   # net10.0-windows10.0.26100.0 — CsWin32: сканеры, тома, shell-операции, реестр
│  ├─ FreeSpaceManager.Presentation/ # net10.0 — ViewModel и логика представления без типов WinUI (CommunityToolkit.Mvvm)
│  └─ FreeSpaceManager.App/       # WinUI 3: Views, адаптеры сервисов UI (DispatcherQueue, пикеры, ресурсы), Win2D-рендеры, DI
├─ tests/
│  ├─ FreeSpaceManager.Core.Tests/
│  ├─ FreeSpaceManager.Presentation.Tests/ # тесты ViewModel на фейках сервисов
│  └─ FreeSpaceManager.Windows.Tests/   # интеграционные, только во временных папках
└─ tools/ScanBench/               # бенчмарк сканера + генератор синтетического датасета (seed)
```

Зависимости: `App → Presentation → Core`, `App → Windows → Core`. Win2D — только в App. Presentation (решение владельца в I2) не ссылается на WinUI и Windows: UI-поток, строки .resw, пикер папок и сбор памяти — через интерфейсы (`IUiDispatcher`, `IStringProvider`, `IFolderPicker`, `IMemoryCompactor`), реализации — в App.

## 4. Архитектурный стиль
- **MVVM** (CommunityToolkit.Mvvm), `x:Bind`; code-behind — только визуальная логика (рендер, pointer-события диаграммы).
- **DI**: `Host.CreateApplicationBuilder`; сервисы — интерфейсы в Core/Windows.
- **Модель и конкурентность:** один писатель — `ModelGate` (сериализует удаление, пересканирование поддерева, замену корня); каждая мутация увеличивает `ModelVersion`. Читатели (раскладка, топ файлов, списки) работают в фоне, захватывают версию в начале и отбрасывают результат, если версия изменилась (FR-MODEL-01). Мутации и чтения не пересекаются по памяти: писатель применяет изменения, когда активные чтения отменены и завершены (cancel + await), либо — по решению агента — читатели работают с неизменяемым снимком (обосновать в ADR при отклонении).
- **Конкурентность UI:** фоновые `Task` с `CancellationToken`, публикация через `DispatcherQueue.TryEnqueue`.

## 5. Ключевые компоненты

### 5.1 Модель дерева (Core) — `FileTree`
Компактное хранение (цель — NFR-PERF-02): struct-of-arrays или чанки `struct Node` (без LOH-фрагментации).

| Поле | Тип | Описание |
|---|---|---|
| Parent, FirstChild, NextSibling | `int` | индексы; -1 = нет |
| Generation | `int` | увеличивается при освобождении/повторном использовании слота |
| NameOffset / NameLength | `int` / `ushort` | имя в UTF-16 арене |
| Logical, Allocated | `long` | собственный (файл) или агрегат (папка) |
| FileCount, DirCount | `int` | агрегаты |
| ExtId | `int` | индекс в таблице расширений |
| Attributes | `uint` | FILE_ATTRIBUTE_* |
| ReparseTag | `uint` | 0, если нет |
| FileId | `UInt128` или отдельная таблица | для предпроверки удаления и hard links (можно хранить только для файлов с `NumberOfLinks > 1`, а для удаляемых объектов — запоминать при выделении; решение по замеру памяти) |
| LastWrite | `long` | FILETIME |
| Flags | `ushort` | IsDir, Incomplete, IsReparse, IsCloud, IsCloudNotLoaded, IsHardLinkDup, IsVirtual |

- **`NodeId`** = (index, generation). Ссылка недействительна, если слот освобождён или generation не совпадает. Удалённые слоты не переиспользуются до полного F5 (простота) — допустимо.
- Полный путь строится по цепочке родителей.
- После скана: детерминированная атрибуция hard links (FR-SCAN-09) → агрегация снизу вверх → сортировка детей.
- Операции: `RemoveSubtree(NodeId)` (вычитание по предкам, учёт hard links), `ReplaceSubtree(NodeId, FileTree)`.

### 5.2 Сканер (Windows) — `IScanner`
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
- Чтение: цикл `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)` с буфером 64 КБ на поток → EndOfFile, AllocationSize, FileId (128 бит), атрибуты, ReparsePointTag, время. Fallback — `FileIdBothDirectoryInfo` (нет ReparsePointTag → для reparse-записей тег не определяется → каталог не обходится).
- Параллелизм: work-stealing очередь каталогов; N = `min(ProcessorCount, 16)` для SSD/NVMe, 2 для HDD, 8 для сети; тип носителя — `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceSeekPenaltyProperty`), при ошибке — как SSD. Однопоточный режим (N=1) — для эталонного сравнения (FR-SCAN-04 КП2).
- Отмена: `CancellationToken` проверяется между пакетами; для сетевых/HDD — допускается `CancelSynchronousIo` для рабочих потоков.

**Таблица обхода reparse-точек (FR-SCAN-06) — источник истины:**
| Запись | Условие | Поведение |
|---|---|---|
| Каталог | `IsReparseTagNameSurrogate(tag)` (MOUNT_POINT/junction, SYMLINK и др. суррогаты) | Не обходить; лист 0 Б, значок ссылки, тултип с целью (P2) |
| Каталог | облачный тег `IO_REPARSE_TAG_CLOUD*` | Обходить (если не включена настройка «не раскрывать незагруженные» и стоит `RECALL_ON_DATA_ACCESS` → лист `IsCloudNotLoaded`) |
| Каталог | прочие не-суррогатные теги | Обходить; тег логировать на Debug |
| Файл | любой тег | Лист; размеры из записи каталога (WOF/DEDUP/CLOUD — реальный, у WOF с уточнением, см. ниже; SYMLINK, APPEXECLINK, LX_SYMLINK — как есть) |
| Файл | `RECALL_ON_DATA_ACCESS` / `RECALL_ON_OPEN` / `OFFLINE` | Никогда не открывать (ни для hard links, ни для чего-либо) |

**Жёсткие ссылки (FR-SCAN-09):** для обычных файлов (не reparse, не облачных) число ссылок:
1. `GetFileInformationByName(FileStatByNameInfo)` — без открытия хэндла; наличие функции проверяется через `GetProcAddress` (минимальная ОС в документации не указана; ожидается Windows 11 24H2+);
2. иначе — `CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)` + `GetFileInformationByHandleEx(FileStandardInfo)` — **без доступа к данным**.
При `NumberOfLinks > 1` (vol, FileId) и путь регистрируются в потокобезопасном словаре групп; атрибуция «владельца» — после скана (минимальный путь). Замер обоих путей → `docs/perf.md`, ADR-007.

**Сжатые/разреженные/WOF:** для NTFS-сжатых и sparse-файлов `AllocationSize` из перечисления корректен. Для WOF-сжатых (`compact /exe:…`, CompactOS) — **нет**: `wof.sys` скрывает reparse-точку (в записи каталога нет ни атрибута, ни тега), а `AllocationSize` = 0, тогда как `GetFileInformationByName`, `FileStandardInfo` и `GetCompressedFileSizeW` дают реальный размер (проверено в I1, 2026-11-21). Поэтому (решение владельца в I1, «вариант B»): если обычный локальный файл (`ReparsePolicy.MayQueryLinkCount`, не sparse) больше предела резидентных данных (1 КБ) и имеет `AllocationSize` = 0, размер на диске уточняется отдельным запросом тем же способом, что и число ссылок (FR-SCAN-09: `GetFileInformationByName` без хэндла, иначе хэндл с `FILE_READ_ATTRIBUTES`). При включённом учёте ссылок — из того же запроса. Облачные файлы не запрашиваются. Покрыто интеграционным тестом (`compact /c`, `compact /exe:lzx`). DEDUP, вероятно, ведёт себя так же **[не проверено]**.

**MftScanner (P2):** `\\.\X:` → `FSCTL_GET_NTFS_VOLUME_DATA` → run-list `$MFT` → последовательное чтение крупными блоками → fixups → `$STANDARD_INFORMATION`, `$FILE_NAME` (без DOS-имён; hard links — бесплатно), `$DATA` (resident → 0 allocated; non-resident → размеры), `$ATTRIBUTE_LIST` → дерево по parent FRN. Только NTFS + админ. Собственная реализация; референсы — только идеи (WinDirStat — GPLv3, код не копировать; `ntfs-reader` на Rust — MIT/Apache, структура). Обязательный сравнительный тест с ApiScanner.

### 5.3 Тома (Windows) — `IVolumeService`
`GetLogicalDrives`/`DriveInfo` для списка букв (мгновенно) + асинхронно с таймаутом 3 с на том: `GetDiskFreeSpaceExW`, `GetVolumeInformationW` (ФС, серийный номер, размер кластера), тип носителя. Наличие Корзины на томе — для предпроверки удаления (5.7). Событие «том недоступен» (NFR-REL-03): ошибки `ERROR_NOT_READY`/`ERROR_DEV_NOT_EXIST` при действиях и периодическая (раз в 5 с, когда окно активно) проверка тома текущего скана.

### 5.4 Раскладки (Core, чистые функции)
- **SunburstLayout**: вход — `FileTree`, фокус, режим размера, maxDepth, minAngle; выход — `SunburstSegment[]` (NodeId | aggregate, ring, startAngle, sweep, colorKey), по кольцам, отсортированы по startAngle. Граничные случаи — FR-MODEL-02.
- **SunburstHitTest**: (x, y) → полярные → кольцо → бинарный поиск по startAngle.
- **TreemapLayout (P2)**: squarified + параметры cushion; hit-test — спуск по прямоугольникам.
- **Анимация**: интерполяция между двумя раскладками по NodeId; появляющиеся/исчезающие сегменты — из/в нулевую дугу родителя. Во время анимации ввод кликов игнорируется.

### 5.5 Рендеринг (App) — Win2D
- `CanvasControl` + `Invalidate()`; на время анимации — `CompositionTarget.Rendering` (или `CanvasAnimatedControl` — выбор в I5 по замеру).
- Статика колец — в `CanvasCommandList`; поверх — hover/selection.
- Сегменты < 0,3 px не рисуются; текст — `CanvasTextLayout` с проверкой вмещаемости (FR-VIZ-06).
- Палитры — `ChartPalette` (Core) по теме/HC; смена темы → перерисовка.
- Потеря устройства (`CreateResources`), DPI.
- Доступность (P1): `AutomationProperties.Name` + `RaiseNotificationEvent` при смене выделения (FR-VIZ-07).

### 5.6 Категории (Core) — `FileCategoryClassifier`
Порядок классификации — FR-LIST-03. `categories.json` — embedded resource с полем `version`, цветом категории и списком расширений. **Стартовый набор** (агент расширяет до ~300 в I4, владелец проверяет):
| Категория | Примеры расширений |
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

### 5.7 Shell-операции (Windows) — `IShellService`
| Операция | API |
|---|---|
| Открыть | `ShellExecuteExW` (как в Проводнике, ADR-018; предупреждение для незагруженных облачных — во ViewModel, FR-ACT-01) |
| Показать в Проводнике | `SHParseDisplayName` → группировка по родителю → `SHOpenFolderAndSelectItems` на группу; fallback `explorer.exe /select,` |
| Свойства | `SHObjectProperties(hwnd, SHOP_FILEPATH, path, null)` — один объект |
| Открыть Корзину | `shell:RecycleBinFolder` |
| Нативное меню (P2) | `SHBindToParent` → `IShellFolder.GetUIObjectOf(IContextMenu)` → `TrackPopupMenuEx`; сабклассинг WndProc для `IContextMenu2/3` |

**Конвейер удаления (FR-ACT-06, ADR-017: только в Корзину) — источник истины:**
0. **Доступность кнопки (заранее, при смене выделения):** для каждого выделенного объекта — `DeletionPolicy` (5.8) на канонизированном пути и пригодность для Корзины (п. 3). Хотя бы один Block или «нельзя в Корзину», либо том недоступен (NFR-REL-03) → команда «Удалить» недоступна, подсказка с причиной. Сведения о Корзине тома кэшируются на время скана.
1. **Канонизация и политика (повторно, перед операцией):** Block → объект не удаляется, причина в итоге.
2. **Предпроверка существования:** открыть с `FILE_READ_ATTRIBUTES | FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS` (облачные — тоже допустимо: только атрибуты, без данных) → сравнить FileId (и для файлов — размер + LastWrite) со значениями модели. Расхождение → не удалять, сообщить «объект изменился после сканирования».
3. **Предпроверка Корзины:** объект пригоден, если том — локальный Fixed или Removable с NTFS/ReFS/exFAT/FAT32, `SHQueryRecycleBinW(root)` успешен, полная длина пути < 260 (ограничение shell); сетевые пути непригодны. Непригодный объект не удаляется (по п. 0 такая операция обычно и не начинается).
4. **Операция:** `IFileOperation` (CLSID_FileOperation) на выделенном STA-потоке с очередью сообщений; `SetOwnerWindow(hwnd)`; флаги `FOFX_RECYCLEONDELETE | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING`. `FOFX_ADDUNDORECORD` **не используется** до P3.
5. **Страховка:** `IFileOperationProgressSink.PreDeleteItem(dwFlags, item)` — если в `dwFlags` нет `TSF_DELETE_RECYCLE_IF_POSSIBLE`, вернуть `COPYENGINE_E_USER_CANCELLED`; по итогу S2 (ADR-013) это останавливает остаток операции → операция повторяется без этого объекта, объект — в итог «не удалось: Корзина недоступна».
6. **Результат:** `PostDeleteItem(hrDelete, psiNewlyCreated)`; успех — `SUCCEEDED(hrDelete)`: `psiNewlyCreated != null` → перемещено в Корзину; успех без `psiNewlyCreated` → уничтожено — ошибка страховки, логировать как Error. Неуспех (занят, нет прав) → «Не удалось удалить» с текстом ошибки Windows. Итог — по объектам из `PostDeleteItem`, а не по `PerformOperations`. Отмена пользователем — через sink между объектами.

COM через CsWin32 в режиме, совместимом с trimming (проверка — спайк S2, ADR-008).

### 5.8 Политика защищённых путей (Core) — `DeletionPolicy`
Чистая функция `Evaluate(canonicalPath, attributes, KnownPaths) → Allow | Warn(reason) | Block(reason, hint)`. Списки — FR-ACT-08. `KnownPaths` (Windows, профили, Known Folders, папка приложения и данных) передаются из Windows-слоя (`SHGetKnownFolderPath`, `ProfileList` в реестре — только чтение). Канонизация — `PathCanonicalizer` (Windows): `GetFinalPathNameByHandleW` + `GetLongPathNameW`, нормализация регистра и завершающих символов.

### 5.9 Интеграция с Проводником (Windows) — `IExplorerIntegration`
Источник истины по ключам реестра. Для каждого `<base>` из `Directory`, `Directory\Background`, `Drive`:
```
HKCU\Software\Classes\<base>\shell\FreeSpaceManager
    (Default)/MUIVerb = "Анализировать занятое место" (на текущем языке UI)
    Icon              = "<exe>,0"
    MultiSelectModel  = "Single"
    \command (Default) = "<exe>" "%V"
```
Аргумент для диска приходит как `C:"` → нормализуется (FR-SCAN-02). Регистрация/снятие — из настроек и CLI (FR-INT-01). При смене языка — перерегистрация текста. Чтение/запись — только этих ключей.

### 5.10 Настройки и состояние
ADR-012: JSON (`System.Text.Json` source-gen), `SchemaVersion`, атомарная запись, `.bak` при повреждении, миграции, last-writer-wins (FR-SET-03). Язык: `Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride` **задаётся при каждом старте до загрузки ресурсов** (в unpackaged значение не сохраняется между запусками); смена языка — после перезапуска.

### 5.11 Логирование и ошибки
Serilog → `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-{pid}-.log` (файл на процесс, ротация по дням и 5 МБ, хранить 10 файлов; при старте удалять файлы старше 14 дней). Уровень по умолчанию Information; полные пути — только Debug. Глобальные обработчики: `Application.UnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` → лог + `ContentDialog`.

## 6. Внутренние под-бюджеты
Пользовательские бюджеты — NFR-PERF (02). Внутренние ориентиры для профилирования: hit-test ≤ 0,1 мс; построение `CanvasCommandList` после смены фокуса ≤ 16 мс; публикация прогресса ≤ 10 раз/с.

## 7. Известные ограничения
- Под админом drag&drop из Проводника и `StartDragAsync` не работают (UIPI).
- Старые `Windows.Storage.Pickers` не работают под админом → только `Microsoft.Windows.Storage.Pickers`.
- Shell API ненадёжны для путей ≥ 260 → 5.7 п.3 и п.7.
- Удаление в Корзину не освобождает место до её очистки (ADR-010).
- Размеры открытых на запись файлов в записях каталога могут быть устаревшими.
- ADS не учитываются в P1 (MFT-сканер в P2).
- `System Volume Information` недоступна → попадает в «неучтённое».
- Перечисление незагруженной облачной папки подтягивает из облака список имён (не содержимое).
- Создание symlink в тестах без Developer Mode/админа невозможно → такие тесты `Inconclusive`.
