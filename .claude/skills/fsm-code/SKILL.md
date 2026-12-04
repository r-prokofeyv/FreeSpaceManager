---
name: fsm-code
description: Правила написания кода FreeSpaceManager — C#, XAML, тесты, сборка, коммиты. Использовать перед любой правкой файлов в src/, tests/, tools/ и spikes/.
---

# Код FreeSpaceManager

Запреты безопасности — в AGENTS.md, они действуют всегда; здесь не повторяются.

## Перед правкой
- Прочитай свой пункт плана (`docs/plan.md`, заголовок `#### I3.2 …`) и только разделы из его «Где смотреть».
- Слои и зависимости — ARC-03, стиль и конкурентность — ARC-04 (`docs/architecture.md`).

## Правила
- Nullable, предупреждения = ошибки, анализаторы `latest-recommended`, `.editorconfig`.
- MVVM на CommunityToolkit.Mvvm, `x:Bind`; code-behind — только рендер, раскладка и pointer-события диаграммы.
- Core и Presentation (`net10.0`) — без Windows/WinUI; Win32/COM — только в `FreeSpaceManager.Windows` через CsWin32 (ADR-008).
- Async до конца, `CancellationToken` везде, без `.Result`/`.Wait()` на UI-потоке; в UI — через `DispatcherQueue` (`IUiDispatcher` в Presentation).
- Ссылки на узлы — только `NodeId`; фоновые расчёты сверяют `ModelVersion` (ADR-016).
- Строки UI — только в `Strings/{ru-RU,en-US}/Resources.resw`. Версии пакетов — только в `Directory.Packages.props`.
- Полные пути пользователя в логе — только на уровне Debug (NFR-LOG-01).
- В комментариях ссылайся на ключи документов: `FR-ACT-06`, `ARC-11`, `UX-09`, `ADR-017`.

## Тесты
- MSTest на MTP. ID требования — `[TestProperty("Requirement", "FR-ACT-06")]`; ручные — `[TestCategory("Manual")]`; требующие привилегий — `Inconclusive` без них.
- Новая логика Core и ViewModel — с тестами; ViewModel — на фейках сервисов (`tests/FreeSpaceManager.Presentation.Tests`).
- Интеграционные (Windows) — только во `%TEMP%\FsmTest-<GUID>`, удалять за собой, с повторами до 2 с (Defender держит свежие файлы).

## Цикл
Задача → сборка → тесты → коммит. Сообщение: `I3.2: FR-ACT-06 recycle bin pipeline`.
```
dotnet build FreeSpaceManager.slnx -c Debug
dotnet test FreeSpaceManager.slnx
# покрытие (Core ≥ 80%): удалить TestResults, затем
dotnet test --solution FreeSpaceManager.slnx --coverage --coverage-output-format cobertura
powershell -File tools/coverage-summary.ps1 [-Package FreeSpaceManager.Presentation]
dotnet run --project tools/ScanBench -c Release -- <команда>   # без аргументов — справка; docs/perf.md
dotnet publish src/FreeSpaceManager.App -c Release -r win-x64
```

## Готово, когда
- 0 предупреждений, все тесты зелёные, покрытие Core ≥ 80%.
- Новые строки UI есть в обоих `.resw`.
- Если менялся UI: задержки UI-потока ≤ 50 мс (`FSM_UI_LAG_PROBE=1`, методика — `docs/perf.md` «UI-поток»).
- Поведение разошлось с документом — правь документ по правилам AGENTS.md или спроси владельца.
