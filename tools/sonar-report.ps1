# Exports the results of the last SonarQube analysis to artifacts/sonar/report:
# issues.csv (every open issue), summary.md (measures, rules, files). Read-only on the server.
# Needs SONAR_TOKEN (process or user scope), a user token. The token is never printed.
# Usage: powershell -File tools/sonar-report.ps1
param(
    [string]$ProjectKey = 'FreeSpaceManager',
    [string]$HostUrl = 'http://localhost:9000'
)

$ErrorActionPreference = 'Stop'
$token = $env:SONAR_TOKEN
if (-not $token) { $token = [Environment]::GetEnvironmentVariable('SONAR_TOKEN', 'User') }
if (-not $token) { throw 'SONAR_TOKEN is not set.' }
$headers = @{ Authorization = "Bearer $token" }
$out = Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\sonar\report'
New-Item -ItemType Directory -Force $out | Out-Null

function Get-Api([string]$path) {
    # Windows PowerShell 5.1 assumes Latin-1 when the response names no charset.
    $response = Invoke-WebRequest "$HostUrl/api/$path" -Headers $headers -UseBasicParsing
    [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json
}

# The report must not show the previous analysis while the server still processes the new one.
for ($i = 0; (Get-Api "ce/component?component=$ProjectKey").queue.Count -gt 0; $i++) {
    if ($i -ge 60) { throw 'The server did not finish processing the analysis.' }
    Start-Sleep -Seconds 2
}

$issues = @()
$rules = @{}
for ($page = 1; ; $page++) {
    $r = Get-Api "issues/search?componentKeys=$ProjectKey&resolved=false&additionalFields=rules&ps=500&p=$page"
    foreach ($rule in $r.rules) { $rules[$rule.key] = $rule.name }
    $issues += $r.issues
    if ($page * 500 -ge $r.paging.total) { break }
}

$rows = $issues | ForEach-Object {
    [pscustomobject]@{
        Quality  = ($_.impacts.softwareQuality -join '+')
        Severity = ($_.impacts.severity -join '+')
        Rule     = $_.rule
        File     = $_.component.Substring($_.component.IndexOf(':') + 1)
        Line     = $_.line
        Message  = $_.message
    }
} | Sort-Object Rule, File, Line
$rows | Export-Csv (Join-Path $out 'issues.csv') -NoTypeInformation -Encoding UTF8

$metrics = 'alert_status,ncloc,coverage,line_coverage,branch_coverage,tests,test_failures,skipped_tests,' +
    'duplicated_lines_density,complexity,cognitive_complexity,security_hotspots,' +
    'software_quality_security_issues,software_quality_reliability_issues,software_quality_maintainability_issues'
$measures = (Get-Api "measures/component?component=$ProjectKey&metricKeys=$metrics").component.measures
$hotspots = (Get-Api "hotspots/search?project=$ProjectKey&ps=500").hotspots

$md = @("# SonarQube: $ProjectKey", '', '## Measures', '', '| Metric | Value |', '|---|---|')
$md += $measures | Sort-Object metric | ForEach-Object { "| $($_.metric) | $($_.value) |" }
$md += '', '## Rules', '', '| Count | Main | Tests | Rule | Quality | Severity | Name |', '|---|---|---|---|---|---|---|'
$md += $rows | Group-Object Rule | Sort-Object Count -Descending | ForEach-Object {
    $tests = @($_.Group | Where-Object File -like 'tests/*').Count
    $first = $_.Group[0]
    "| $($_.Count) | $($_.Count - $tests) | $tests | $($_.Name) | $($first.Quality) | $($first.Severity) | $($rules[$_.Name]) |"
}
$md += '', '## Files with most issues', '', '| Count | File |', '|---|---|'
$md += $rows | Group-Object File | Sort-Object Count -Descending | Select-Object -First 25 |
    ForEach-Object { "| $($_.Count) | $($_.Name) |" }
$md += '', "## Security hotspots: $(@($hotspots).Count)"
$md += $hotspots | ForEach-Object { "- $($_.component):$($_.line) $($_.message)" }
Set-Content (Join-Path $out 'summary.md') $md -Encoding UTF8

Write-Output "$(@($rows).Count) issues -> $out"
