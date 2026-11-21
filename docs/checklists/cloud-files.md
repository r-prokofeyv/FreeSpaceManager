# Облачные файлы (FR-SCAN-07) — ручная проверка, итерация I1

Проверяется сканер (UI появится в I2) через ScanBench на существующей папке OneDrive владельца. Сканер и скрипты ниже **только читают**: атрибуты берутся из записи каталога, облачные файлы не открываются. Регистрация sync root запрещена — используется установленный клиент OneDrive.

На стенде агента (2026-11-21) в `%OneDrive%` один файл и нет заглушек, поэтому проверка автоматически не выполнена. **Ждёт владельца.**

## Подготовка (владелец)
1. В Проводнике в папке OneDrive выбрать папку с несколькими файлами общим размером ≥ 50 МБ → «Освободить место» (файлы станут «только в сети», значок облака). Для п. 4 — ещё одну папку целиком «Освободить место» и убедиться, что её содержимое не открывалось.
2. Собрать сборку: `dotnet build FreeSpaceManager.slnx -c Release`.
3. Снять атрибуты **до** скана (PowerShell; `Get-ChildItem` читает запись каталога, гидратации нет):

```powershell
$root = "$env:OneDrive\<папка>"
Get-ChildItem $root -Recurse -Force -File | ForEach-Object { '{0:X8} {1,12} {2}' -f [int]$_.Attributes, $_.Length, $_.FullName } | Set-Content "$env:TEMP\cloud-before.txt"
(Get-Content "$env:TEMP\cloud-before.txt" | Where-Object { ([Convert]::ToInt32($_.Substring(0,8),16) -band 0x400000) -ne 0 }).Count
```

## Проверки

| # | Действие | Ожидание | Итог |
|---|---|---|---|
| 1 | `tools\ScanBench\bin\Release\net10.0-windows10.0.26100.0\ScanBench.exe scan "$env:OneDrive" --runs 1`, затем повторить снятие атрибутов в `cloud-after.txt` и `Compare-Object (Get-Content $env:TEMP\cloud-before.txt) (Get-Content $env:TEMP\cloud-after.txt)` | Различий нет: у заглушек остался атрибут `0x400000` (`RECALL_ON_DATA_ACCESS`); OneDrive не показывает загрузку файлов (значок в трее, «Загрузка…» в Проводнике) | ☐ |
| 2 | В выводе ScanBench | `cloud` > 0 (число облачных файлов); ошибок, связанных с папкой OneDrive, нет | ☐ |
| 3 | Размеры: `scan "$env:OneDrive\<папка>" --runs 1` | «logical» ≈ сумме размеров файлов (как в свойствах папки), «on disk» ≈ 0 для заглушек | ☐ |
| 4 | `scan "$env:OneDrive" --runs 1 --no-expand-cloud` на папке, освобождённой целиком (у каталога `RECALL_ON_DATA_ACCESS`) | `dirs`/`files` меньше, чем в п. 1 (незагруженные каталоги — листья «не загружено»); гидратации нет (повторить сравнение атрибутов) | ☐ |
| 5 | Process Monitor (необязательно): фильтр `Process Name is ScanBench.exe`, `Path begins with %OneDrive%` | Нет `CreateFile` к файлам-заглушкам (только к каталогам — `FILE_LIST_DIRECTORY`) | ☐ |

## Результат
Дата, сборка (коммит), итог по пунктам, примечания — сюда.

После проверки файлы можно вернуть в состояние «Всегда хранить на устройстве» — по желанию владельца; агент этого не делает.
