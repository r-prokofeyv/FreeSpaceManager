# AGENTS.md — правила для ИИ-агента (FreeSpaceManager)

Персональный анализатор занятого места на диске для Windows 11: WinUI 3 (Windows App SDK 2.x), C#, .NET 10. Ключевая функция — интерактивная sunburst-диаграмма размеров папок/файлов с быстрым переходом к действиям (Проводник, удаление в Корзину).

## Источник истины (читать перед работой)
1. [docs/01-vision.md](docs/01-vision.md) — цели, не-цели, решения владельца.
2. [docs/02-requirements.md](docs/02-requirements.md) — требования с ID и КП; NFR — бюджеты производительности.
3. [docs/03-architecture.md](docs/03-architecture.md) — стек, структура, компоненты; таблица reparse-тегов (§5.2), конвейер удаления (§5.7), ключи реестра (§5.9).
4. [docs/04-ux-design.md](docs/04-ux-design.md) — макет, взаимодействие; горячие клавиши (§6).
5. [docs/05-implementation-plan.md](docs/05-implementation-plan.md) — итерации и DoD. **Работай только в рамках текущей итерации.**
6. [docs/06-decisions.md](docs/06-decisions.md) — ADR. [docs/07-research-notes.md](docs/07-research-notes.md) — факты и источники.
7. `docs/progress.md` — журнал (создаётся в I0). `docs/perf.md` — стенд и замеры. `docs/checklists/` — ручные проверки. `docs/reviews/` — ревью спецификации.

## Порядок работы
- Перед итерацией: перескажи цель, задачи и DoD; уточни неясное.
- Малые шаги: задача → сборка → тесты → коммит (`I3: FR-VIZ-04 click-to-zoom animation`).
- В конце итерации: обнови `docs/progress.md`, покажи результаты, жди подтверждения владельца.

## Правка документов
- **Сам** (с записью в `progress.md`): уточнения, не меняющие смысла — опечатки, ссылки, фактические версии пакетов в пределах линии, результаты замеров, итоги спайков в ADR со статусом «Требует проверки».
- **Только с согласия владельца:** изменение смысла требования, КП, фазы, бюджета, новые зависимости, смена мажорных версий, новые/заменённые ADR со статусом «Принято».
- Если код и документы расходятся по смыслу — остановись и спроси.

## Команды
```
dotnet build FreeSpaceManager.slnx -c Debug
dotnet test FreeSpaceManager.slnx --coverage
dotnet run --project tools/ScanBench -c Release -- <path|--generate S|L>
dotnet publish src/FreeSpaceManager.App -c Release -r win-x64
```

## Правила кода
- Nullable, предупреждения = ошибки, анализаторы `latest-recommended`, `.editorconfig`.
- MVVM на CommunityToolkit.Mvvm, `x:Bind`; code-behind — только рендер и pointer-события диаграммы.
- Core (`net10.0`) без Windows/WinUI; Win32/COM — только в `FreeSpaceManager.Windows` через CsWin32.
- Async до конца, `CancellationToken` везде, без `.Result`/`.Wait()` на UI-потоке; UI — через `DispatcherQueue`.
- Ссылки на узлы — только `NodeId`; фоновые расчёты проверяют `ModelVersion`.
- Строки UI — только в `.resw` (ru-RU, en-US). Версии пакетов — только в `Directory.Packages.props`.
- Тесты: MSTest (MTP), ID требования в атрибуте; ручные — `[TestCategory("Manual")]`.

## Жёсткие запреты (безопасность данных пользователя)
- **Чтение и сканирование** реальных путей (в т.ч. `C:\`) разрешено. **Изменяющие операции** (создание, запись, перемещение, удаление) — только во временных папках, созданных тестом/спайком (`Path.GetTempPath()` + `Fsm*-<GUID>`), и в папках данных приложения (`%LOCALAPPDATA%\FreeSpaceManager`).
- **Не открывать файлы с доступом к данным** (`GENERIC_READ`, `FILE_READ_DATA`, `File.Open*`, `FileStream`) в сканере и UI. Открытие с `FILE_READ_ATTRIBUTES` (+ `FILE_FLAG_OPEN_REPARSE_POINT`) допустимо, кроме облачных файлов (`RECALL_ON_DATA_ACCESS`, `RECALL_ON_OPEN`, `OFFLINE`) — их не открывать вовсе (FR-SCAN-07).
- **Корзина Windows:** не очищать, не восстанавливать и не удалять из неё ничего. Спайк/тест может поместить туда только собственный файл `Fsm*-<GUID>` и обязан сообщить об этом владельцу.
- Никаких удалений вне явной команды пользователя с подтверждением; конвейер удаления — строго по 03 §5.7; `Microsoft.VisualBasic.FileIO` и `SHFileOperation` не использовать.
- Не обходить `DeletionPolicy` и канонизацию путей.
- Реестр: запись только в ключи из 03 §5.9; регистрация sync root, служб, задач планировщика — запрещена.
- Без обращений к интернет-сервисам и телеметрии (SMB к выбранному пользователем пути — разрешён).
- Не запускать приложение/спайки с правами администратора без просьбы владельца.
- Не копировать код из GPL-проектов (WinDirStat и др.) — только идеи.
