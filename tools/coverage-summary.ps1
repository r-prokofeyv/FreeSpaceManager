# Сводка покрытия строк по сборке (NFR-QA-01) из отчётов cobertura всех тестовых проектов.
# Использование:
#   Remove-Item TestResults -Recurse -ErrorAction SilentlyContinue   # иначе учтутся старые отчёты
#   dotnet test --solution FreeSpaceManager.slnx --coverage --coverage-output-format cobertura
#   powershell -File tools/coverage-summary.ps1 [-Package FreeSpaceManager.Core] [-ResultsDir TestResults]
param(
    [string]$Package = 'FreeSpaceManager.Core',
    [string]$ResultsDir = (Join-Path $PSScriptRoot '..\TestResults')
)

$files = Get-ChildItem -Path $ResultsDir -Filter '*.cobertura.xml' -Recurse -ErrorAction SilentlyContinue
if (-not $files) { Write-Error "No cobertura reports in $ResultsDir"; exit 1 }

# Объединение по (файл, строка): строка покрыта, если покрыта хотя бы в одном отчёте.
$lines = @{}
foreach ($f in $files) {
    [xml]$xml = Get-Content -LiteralPath $f.FullName -Raw
    foreach ($pkg in $xml.coverage.packages.package | Where-Object { $_.name -eq $Package }) {
        foreach ($cls in $pkg.classes.class) {
            foreach ($line in $cls.lines.line) {
                $key = "$($cls.filename)|$($line.number)"
                $hit = [int]$line.hits -gt 0
                if (-not $lines.ContainsKey($key)) { $lines[$key] = $hit } elseif ($hit) { $lines[$key] = $true }
            }
        }
    }
}

$total = $lines.Count
$covered = ($lines.Values | Where-Object { $_ }).Count
if ($total -eq 0) { Write-Error "Package $Package not found"; exit 1 }
$pct = [math]::Round(100.0 * $covered / $total, 1)
Write-Output "$Package line coverage: $covered / $total = $pct %"

# Файлы с наименьшим покрытием — для доработки тестов.
$lines.GetEnumerator() |
    Group-Object { $_.Key.Split('|')[0] } |
    ForEach-Object {
        $c = ($_.Group | Where-Object { $_.Value }).Count
        [pscustomobject]@{ File = Split-Path $_.Name -Leaf; Covered = $c; Total = $_.Count; Pct = [math]::Round(100.0 * $c / $_.Count, 1) }
    } |
    Sort-Object Pct | Format-Table -AutoSize | Out-String | Write-Output
