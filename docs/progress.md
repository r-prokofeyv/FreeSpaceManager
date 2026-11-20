# Журнал прогресса

## I0. Bootstrap и технические спайки — 2026-11-20 — ✅ подтверждено владельцем 2026-11-20

Итог подтверждения: I0 принята; ADR-009 переведён в «Принято»; ADR-008 и ADR-013 — «Требует проверки». Пункты «ждёт владельца» (том без Корзины, холодный старт, ручной интерактив S1) остаются открытыми — см. ниже.

### Сделано
- Репозиторий: `git init` (ветка `main`), `.gitignore` (шаблон VisualStudio + `.claude/settings.local.json`, `artifacts/`), `.editorconfig` (шаблон `dotnet new editorconfig`), `global.json` (SDK 10.0.401, `rollForward: latestPatch`, раннер тестов — Microsoft.Testing.Platform).
- `Directory.Build.props`: Nullable, ImplicitUsings, TreatWarningsAsErrors, `AnalysisLevel=latest-recommended`, EnforceCodeStyleInBuild, `Version=0.1.0`, `RestorePackagesWithLockFile`, CPM, `RuntimeIdentifiers=win-x64;win-arm64`.
- `Directory.Packages.props`: версии перепроверены на nuget.org 2026-11-20 (в пределах линий 03 §2) — WindowsAppSDK 2.7.0, CsWin32 0.3.371, Mvvm 8.4.2, Toolkit 8.2.251219, Win2D 1.4.0, TableView 1.5.2, Extensions.Hosting 10.0.15, Serilog 4.4.0, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0, MSTest 4.5.3, CodeCoverage 18.12.0. Таблица 03 §2 обновлена.
- Проекты: `FreeSpaceManager.Core` (net10.0), `.Windows` (CsWin32), `.App` (WinUI 3), `Core.Tests`, `Windows.Tests` (MSTest/MTP, по smoke-тесту), `tools/ScanBench` (заготовка), `FreeSpaceManager.slnx`; спайки — в `spikes/` (папка решения `spikes`).
- App: csproj вручную; unpackaged, self-contained, `app.manifest` (asInvoker, longPathAware, PerMonitorV2, supportedOS Win10/11); окно с `MicaBackdrop` и `TitleBar` (подзаголовок — версия); DI-хост (`Host.CreateApplicationBuilder`); Serilog (`fsm-{pid}-.log`, день / 5 МБ / 10 файлов, удаление старше 14 дней); глобальные обработчики (`Application`, `AppDomain`, `TaskScheduler`) → лог + `ContentDialog`; строки — `Strings/{en-US,ru-RU}/Resources.resw`; метрика старта в логе.
- Спайки S1, S2, S3 — итоги ниже; `docs/perf.md` (стенд, старт), `docs/checklists/` (заготовки).

### Результаты спайков
- **S1 (ADR-009):** Toolkit SettingsControls/Sizers 8.2, Win2D 1.4, WinUI.TableView 1.5.2 работают на WinAppSDK 2.7.0 — загрузка и отрисовка подтверждены (отчёт спайка + скриншот). Интерактив — ручной чек-лист `checklists/i0-s1-controls.md`. Наблюдение: модели строк TableView без `required`/`init`.
- **S2 (ADR-008, ADR-013):** COM через CsWin32 с COM source generators работает, trimmed-публикация без предупреждений от нашего кода. `IFileOperation` на STA: диалогов shell нет; `PostDeleteItem` различает «перемещено/уничтожено» по `psiNewlyCreated`; успех — `0x00270008`, поэтому нужна проверка `SUCCEEDED`. **Вето в `PreDeleteItem` останавливает всю оставшуюся операцию** (одиночный объект не отменить) — применяется запасной вариант 03 §5.7 п.5. Подробно — ADR-013.
- **S3:** publish ReadyToRun запускается из папки; первый запуск после publish 1379 мс, тёплый — медиана 325 мс (бюджет 1,5 с). Холодный (после перезагрузки) — ждёт владельца.

### Отклонения и уточнения (смысл требований не менялся)
1. Папка `spikes/` вне структуры 03 §3 — согласовано с владельцем перед началом I0.
2. `EnableMsixTooling=true` в csproj App: без него `FreeSpaceManager.pri` не копируется в publish → `XamlParseException` при старте. Добавлено в 03 §1.
3. `RuntimeIdentifiers` во всех проектах (Directory.Build.props): `publish -r win-x64` передаёт RID в ссылки, иначе `--locked-mode` падает с NU1004.
4. `.editorconfig`: CA1707 (подчёркивания в именах) отключено только для `tests/**`.
5. Serilog.Extensions.Hosting 10.0.0, а не 11.0.0 — чтобы не поднимать Microsoft.Extensions до 11.x.
6. `Microsoft.Windows.SDK.BuildTools` не подключён — конфликтов нет («пинить только при конфликте»).
7. Если окно не создано, XAML-исключение не гасится — процесс завершается, а не остаётся невидимым (найдено в S3).
8. Строки в коде спайков (заголовок окна S1, консольный вывод S2) — не продуктовый UI, в .resw не вынесены.
9. Папка publish — 281 МБ (языковые папки WinAppSDK); отсечение — I6 (`build/publish.ps1`).

### В Корзине
Спайк S2 поместил в Корзину **один** файл: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt` (исходное место — `%TEMP%\FsmSpike-de92f700-…\`). Корзина не очищалась, из неё ничего не удалялось. Временные папки спайков удалены.

### Открытые вопросы / ждёт владельца
1. **PreDeleteItem на томе без Корзины** (флешка/VHD) — ждёт владельца, закрыть в I5 до реализации удаления (`checklists/deletion.md`, п. 0).
2. **Холодный старт** после перезагрузки — `checklists/cold-start.md`.
3. Ручная проверка интерактива S1 — `checklists/i0-s1-controls.md`.
4. ~~Перевести ADR-009 в «Принято»?~~ — сделано по подтверждению владельца. ADR-008 и ADR-013 оставлены «Требует проверки».
5. `FreeSpaceManager.Windows` пока собран с `allowMarshaling: false` (только заготовка); COM-конфигурацию из S2 и `CsWin32PlatformTarget` переносить при первых shell-операциях (I5) — ADR-008.

### DoD I0
| Пункт | Статус |
|---|---|
| Окно с Mica запускается из папки publish | ✅ (скриншот, лог) |
| ADR-008/009/013 обновлены | ✅ |
| `dotnet restore --locked-mode` проходит | ✅ (и `publish -r win-x64 -p:RestoreLockedMode=true`) |
| `dotnet build` без предупреждений | ✅ 0 предупреждений, 0 ошибок |
| `dotnet test` зелёный | ✅ 2/2 (в т.ч. с `--coverage`) |
| Строки UI только в .resw | ✅ (App) |
| Остаток S2 (том без Корзины) | ⏳ ждёт владельца — разрешено планом (закрытие в I5) |
