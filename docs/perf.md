# Производительность: стенд и замеры

> Методика — 02, раздел NFR-PERF. Все замеры — Release. «Тёплый» — второй и последующие запуски подряд; «холодный» — первый запуск после перезагрузки.

## Стенд

| Параметр | Значение (2026-11-20) |
|---|---|
| Машина | ноутбук |
| CPU | Intel Core i7-11800H @ 2.30 GHz, 8 ядер / 16 потоков |
| RAM | 31,7 ГБ |
| Диск | KIOXIA KBG40ZNS512G, NVMe SSD, 512 ГБ (один том C:, NTFS) |
| GPU | Intel UHD Graphics + NVIDIA GeForce RTX 3050 Laptop GPU |
| ОС | Windows 11 Pro 25H2, сборка 10.0.26200.9974 |
| Схема питания | Сбалансированная |
| Антивирус | Microsoft Defender (исключения не проверялись) |
| .NET SDK / runtime | 10.0.401 / Microsoft.NETCore.App 10.0.12 |
| Windows App SDK | 2.7.0 (self-contained) |

## NFR-PERF-03 — старт до первого `Loaded` (I0, спайк S3)

Сборка: `dotnet publish src/FreeSpaceManager.App -c Release -r win-x64` (ReadyToRun, self-contained, unpackaged). Окно — пустое (Mica + TitleBar), DI-хост и Serilog уже инициализируются.
Метрика из лога: `Startup: first Loaded after N ms from process start` (время от старта процесса до `Loaded` корневого элемента окна). Внешняя метрика — время от `Start-Process` до появления `MainWindowHandle`.

| Запуск | Условия | first Loaded, мс | Окно появилось (внешне), мс |
|---|---|---|---|
| 1 | первый после publish (файлы только что записаны → **не** холодный) | 1379 | 1448 |
| 2–6 | тёплый | 325 / 349 / 318 / 346 / 323 (медиана **325**) | 296 / 315 / 296 / 330 / 295 |
| Холодный (после перезагрузки) | — | **ждёт владельца** | — |

Бюджет NFR-PERF-03 — ≤ 1,5 с (холодный). Первый запуск уже близок к границе (1,38 с) — следить при добавлении стартового экрана (I2).

Размер папки publish: 556 файлов, 281 МБ. Большая часть — языковые папки Windows App SDK (~88 культур); их отсечение — в `build/publish.ps1` (I6).

**Как снять холодный замер (владелец):** перезагрузить ПК, подождать ~2 минуты простоя, запустить `FreeSpaceManager.exe` из папки publish, закрыть, найти строку `first Loaded` в последнем `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-<pid>-*.log`.

## NFR-PERF-01/02/04/05/06
Замеры — с I1 (ScanBench) и I3.
