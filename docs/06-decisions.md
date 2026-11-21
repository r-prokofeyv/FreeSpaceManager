# 06. Архитектурные решения (ADR)

> Формат: контекст → решение → последствия. Статусы: Принято / Требует проверки / Заменено. Новое решение — новый номер; старое помечается «Заменено ADR-NNN». Версии здесь указываются без патч-номеров (источник истины — `Directory.Packages.props`).

### ADR-001. WinUI 3 + Windows App SDK 2.x + .NET 10 LTS — Принято
**Контекст:** требование владельца — WinUI 3. На 2026-11-20 WinAppSDK 2.7 — stable; 1.8 снят с обслуживания; .NET 10 — LTS, .NET 8/9 вне поддержки.
**Решение:** WinAppSDK 2.7.x, `net10.0-windows10.0.26100.0`. Обновления внутри 2.x — без ADR.

### ADR-002. Только Windows 11 (22H2+) — Принято
**Решение:** `TargetPlatformMinVersion=10.0.22621.0`. Новые API (`GetFileInformationByName`) — с проверкой наличия и fallback.

### ADR-003. Unpackaged self-contained, без MSIX — Принято
**Решение:** `WindowsPackageType=None`, `WindowsAppSDKSelfContained`, `SelfContained`, публикация папкой с ReadyToRun. Single-file не используется (распаковка замедляет первый старт). Native AOT — эксперимент P2.
**Последствия:** нет package identity → нет меню Win11 верхнего уровня (ADR-005); настройки — ADR-012; язык задаётся при каждом старте (03 §5.10).

### ADR-004. Sunburst + Treemap, собственная реализация на Win2D — Принято
**Контекст:** готовых WinUI-библиотек sunburst/treemap с нужной интерактивностью нет; XAML Path медленен.
**Решение:** раскладки и hit-test — чистый C# в Core; отрисовка — Win2D `CanvasControl`.

### ADR-005. Контекстное меню Проводника через HKCU — Принято
**Контекст:** меню Win11 верхнего уровня требует `IExplorerCommand` + package identity.
**Решение:** P1 — классические ключи `HKCU` (03 §5.9) с `MultiSelectModel=Single`, CLI для снятия. P3 — опционально sparse package.

### ADR-006. Сканер: Win32 в P1, MFT в P2 через общий `IScanner` — Принято
**Решение:** P1 — `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)` + параллельная очередь (`FileSystemEnumerable` не отдаёт AllocationSize/FileId). P2 — `MftScanner`. Код GPL-проектов не копировать. Оценка ускорения MFT — 07 §3.

### ADR-007. Учёт жёстких ссылок — Принято (2026-11-21, решение владельца по итогам замера I1)
**Решение (предварительно):** детерминированная атрибуция (минимальный путь); включено по умолчанию для сканов на системном томе. Замер обоих путей получения числа ссылок; если накладные расходы > 30% времени скана — по умолчанию выключено, в UI подсказка у WinSxS. Итог записать сюда.
**Итог замера I1 (2026-11-21, `docs/perf.md`), Требует проверки:** накладные расходы превышают 30% обоими способами. Тёплый кэш, NVMe, 16 потоков: `C:\Windows` (216 тыс. файлов) — ByName +42%, ByHandle +202%; весь `C:\` (1,5 млн файлов) — ByName +85% (12,7 → 23,4 с), ByHandle +286%. Атрибуция детерминирована: `WinSxS` и `System32` совпадают во всех сканах; `WinSxS` 19,14 → 10,63 ГБ. ByName предпочтительнее и по скорости, и по полноте (ByHandle не открывает 2 файла). Умолчание — решение владельца.
**Решение владельца (2026-11-21):** учёт жёстких ссылок **по умолчанию выключен** на всех томах, включая системный (запасной путь этого ADR); в UI — подсказка у `WinSxS` (I3/I4). При включении пользователем — ByName (`HardLinkMethod.Auto`), ByHandle — только если `GetFileInformationByName` недоступна или ФС не поддерживает класс.

### ADR-008. P/Invoke и COM через CsWin32 — Требует проверки (I0, S2)
**Решение (предварительно):** все Win32/COM — через `Microsoft.Windows.CsWin32` в режиме, совместимом с trimming. Если COM-генерация не подходит — ручные интерфейсы `[GeneratedComInterface]`/`ComWrappers`. `Microsoft.VisualBasic.FileIO` не используется (ADR-013).
**Итог спайка S2 (2026-11-20, `spikes/Spike.S2.Delete`):**
- Рабочая конфигурация CsWin32 0.3: `<CsWin32RunAsBuildTask>true</CsWin32RunAsBuildTask>` + `NativeMethods.json`: `allowMarshaling: true`, `comInterop.useComSourceGenerators: true`, `preserveSigMethods` для `IFileOperation` и `IFileOperationProgressSink`. Генерируются `[GeneratedComInterface]`; sink реализуется как `[GeneratedComClass] partial class`; CLSID — `FileOperation.CreateInstance<IFileOperation>()`. Ручные `ComImport`-интерфейсы не понадобились. Проект собран с `DisableRuntimeMarshalling` и `IsAotCompatible` без предупреждений.
- Trimming: `PublishTrimmed=true` — **0 предупреждений** от нашего кода и кода CsWin32; trimmed-сборка отработала все сценарии без Корзины идентично обычной. 35 предупреждений IL2081 — из проекции Windows SDK (`WinRT.Runtime`, `Microsoft.Windows.SDK.NET`, CsWinRT), которую тянет TFM `net10.0-windows10.0.26100.0`; для P1 не важно (trimming не используется, ADR-003), учесть в P2-11 (AOT).
- `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)` через CsWin32: `FileId` (128 бит), `EndOfFile`, `AllocationSize`, атрибуты, `ReparsePointTag` получены; пути > 260 через `\\?\` работают; `EndOfFile` совпадает с `FileInfo.Length`.
- Структуры с архитектурно-зависимой упаковкой (например, `SHQUERYRBINFO`) генерируются только при заданной архитектуре: в `FreeSpaceManager.Windows` понадобится `<CsWin32PlatformTarget>x64</CsWin32PlatformTarget>` (упаковка x64 и arm64 совпадает) или RID. Конфигурацию COM-генерации переносить в `FreeSpaceManager.Windows` — при реализации shell-операций (I5).
- Статус остаётся «Требует проверки» до подтверждения владельцем.

### ADR-009. UI-зависимости: CommunityToolkit.WinUI 8.2 + WinUI.TableView — Принято (2026-11-20, по итогам S1, подтверждено владельцем)
**Решение (предварительно):** SettingsControls, Sizers 8.2; таблицы — WinUI.TableView 1.5.
**Итог спайка S1 (2026-11-20, `spikes/Spike.S1.Controls`):** на WinAppSDK 2.7.0 + .NET 10 (unpackaged, self-contained) собираются без предупреждений, загружаются и отрисовываются: `SettingsCard`, `SettingsExpander` (8.2.251219), `GridSplitter` (8.2.251219), Win2D `CanvasControl` (1.4.0, вызван `Draw`, `ReadyToDraw=True`), `WinUI.TableView` (1.5.2, 1000 строк, текстовая и числовая колонки). Несовместимостей не найдено, переход на 8.3-preview не нужен.
Наблюдение: XAML-компилятор генерирует сеттеры для типов строк, используемых в `{Binding}` (XamlTypeInfo) → у моделей строк TableView не должно быть `required`/`init`-свойств (CS9035/CS8852).
Не проверено автоматически: перетаскивание `GridSplitter`, сортировка и фильтр TableView, AOT (`[GeneratedBindableCustomProperty]`, P2) — ручной чек-лист `docs/checklists/i0-s1-controls.md`.
Владелец подтвердил итог I0 2026-11-20 → «Принято».

### ADR-010. Честная семантика «освобождено» — Принято
**Решение:** после удаления в Корзину — «Перемещено в Корзину X — место освободится после её очистки» + «Открыть Корзину». Модель обновляется сразу. Отмена и очистка Корзины из приложения — P3.

### ADR-011. Тестирование: MSTest 4 на Microsoft.Testing.Platform — Принято
**Решение:** MSTest 4.x (MTP-раннер), покрытие — `Microsoft.Testing.Extensions.CodeCoverage` (`dotnet test --coverage`), порог Core ≥ 80% в DoD I1/I3/I6. Smoke-тест в каждом тестовом проекте. Тесты, требующие привилегий (symlink), — `Inconclusive` без них; ручные — `[TestCategory("Manual")]`, исключены из CI-прогона. UI-автотесты — не в P1.

### ADR-012. Настройки в JSON — Принято
**Решение:** `%LOCALAPPDATA%\FreeSpaceManager\settings.json`, System.Text.Json source-gen, поле `SchemaVersion` (начиная с 1), атомарная запись (temp + replace, 3 повтора), повреждённый файл → `settings.json.bak` + умолчания, last-writer-wins между процессами.

### ADR-013. Безопасность удаления — Требует проверки (I0 S2 / I5)
**Контекст:** если объект нельзя переместить в Корзину, shell удаляет его безвозвратно (с подтверждением или молча, в зависимости от флагов). Ревью 2026-11-20, F-01/F-02.
**Решение:** многоуровневая защита (03 §5.7): (1) предпроверка Корзины тома и длины пути — непригодные объекты исключаются и предлагаются только через «Удалить навсегда» с двухшаговым подтверждением; (2) флаги `FOF_SILENT | FOF_NOERRORUI | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING` + `FOFX_RECYCLEONDELETE`; (3) страховка в `PreDeleteItem`; (4) проверка «перемещено/уничтожено» в `PostDeleteItem`; (5) сверка FileId перед удалением. `Microsoft.VisualBasic.FileIO` и `SHFileOperation` не используются. Поведение страховки фиксируется здесь после S2.
**Итог спайка S2 (2026-11-20, только в `%TEMP%\FsmSpike-<GUID>`, том C: NTFS с Корзиной) — Требует проверки:**
1. **Диалоги shell:** во всех сценариях (в Корзину, навсегда, вето, занятый файл) видимых окон процесса не появилось (опрос `EnumWindows` каждые 10 мс во время `PerformOperations`). Проверено без `SetOwnerWindow` (консоль); с окном приложения — повторить в I5 (`docs/checklists/deletion.md`).
2. **`PreDeleteItem.dwFlags`:** в Корзину — `0x282` (есть `TSF_DELETE_RECYCLE_IF_POSSIBLE` = 0x80), навсегда — `0x202`. Флаг надёжно отличает режимы на томе с Корзиной.
3. **`PostDeleteItem`:** перемещение в Корзину — `hrDelete=0x00270008` (`COPYENGINE_S_DONT_PROCESS_CHILDREN`, успех) и `psiNewlyCreated` = `C:\$Recycle.Bin\<SID>\$R….txt`; удаление навсегда — тот же `hrDelete`, `psiNewlyCreated=null`. **Успех проверять через `SUCCEEDED(hr)`, не `hr == S_OK`.** Различение «перемещено/уничтожено» по `psiNewlyCreated` подтверждено.
4. **Вето в `PreDeleteItem` (ответ на вопрос 03 §5.7 п.5):** отменить один объект и продолжить **нельзя**. Ненулевой код возврата помечает объект неудачным (`PostDeleteItem.hrDelete` = возвращённый код), а **все следующие объекты операции не обрабатываются**; уже обработанные остаются удалёнными. `PerformOperations` возвращает код вето. `GetAnyOperationsAborted` = `TRUE` только для `COPYENGINE_E_USER_CANCELLED` (0x80270000), для `E_ABORT`/`E_FAIL`/`HRESULT_FROM_WIN32(ERROR_CANCELLED)` = `FALSE`. Значит, работает запасной вариант 03 §5.7 п.5: при срабатывании страховки отменить остаток операции и повторить её без этого объекта. Для вето предлагается `COPYENGINE_E_USER_CANCELLED`.
5. **Занятый файл (навсегда):** `hrDelete=0x80270027` (`COPYENGINE_E_SHARING_VIOLATION_SRC`), файл на месте, диалога нет; `PerformOperations` = `S_OK`, но `GetAnyOperationsAborted = TRUE` → итог операции брать **по объектам из `PostDeleteItem`**, а не из `PerformOperations`.
6. **Не проверено — ждёт владельца (до реализации удаления в I5):** вызывается ли `PreDeleteItem` без `TSF_DELETE_RECYCLE_IF_POSSIBLE` **до** безвозвратного удаления на томе без Корзины (флешка/VHD); в этом окружении такого тома нет, создать VHD без прав администратора нельзя.
В Корзине оставлен один файл спайка: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt`.

### ADR-014. Политика обхода reparse-точек и облачных папок — Принято
**Контекст:** каталоги OneDrive сами являются reparse-точками с облачным тегом; перечисление незагруженного каталога подтягивает список имён (не содержимое).
**Решение:** не обходить только каталоги с тегами-суррогатами имени (`IsReparseTagNameSurrogate`); облачные каталоги обходить; облачные файлы никогда не открывать; настройка «Не раскрывать незагруженные облачные папки». Таблица — 03 §5.2.

### ADR-015. Сетевые тома в MVP — Принято
**Решение:** UNC и сетевые диски поддерживаются в P1 (8 потоков, пометка «медленно», асинхронный опрос с таймаутом). Удаление на сетевых томах — только «навсегда» (нет Корзины). Запрет касается интернет-сервисов и телеметрии, не SMB-доступа к выбранным пользователем путям.

### ADR-016. Стабильные ссылки на узлы — Принято
**Решение:** `NodeId` = (index, generation), `ModelVersion` для фоновых читателей, правила FR-MODEL-01. Слоты удалённых узлов не переиспользуются до полного F5.
