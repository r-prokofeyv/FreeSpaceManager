# Холодный старт (NFR-PERF-03)

Бюджет: ≤ 1,5 с от старта процесса до первого `Loaded` (publish ReadyToRun).

1. `dotnet publish src/FreeSpaceManager.App -c Release -r win-x64`.
2. Перезагрузить ПК, подождать ~2 минуты простоя.
3. Запустить `FreeSpaceManager.exe` из папки publish, закрыть окно.
4. В последнем `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-<pid>-*.log` найти `Startup: first Loaded after N ms`.
5. Записать N в `docs/perf.md`.

| Дата | Сборка | N, мс | Итог |
|---|---|---|---|
| | 0.1.0 (I0) | | ☐ ждёт владельца |
