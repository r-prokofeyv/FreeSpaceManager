# Checks the branch before a pull request: build (warnings = errors, analyzers), tests and a full
# SonarQube analysis, then compares the open issues on the server before and after the analysis.
# Writes the verdict to artifacts/sonar/pre-pr.md - paste it into the pull request description.
# Needs the local SonarQube server running and SONAR_TOKEN (see tools/sonar-scan.ps1). The token is never printed.
# Exit code: 0 - everything passed, 1 - a check failed.
# Usage: powershell -File tools/pre-pr-check.ps1 [-SkipTests]
param(
    [string]$ProjectKey = 'FreeSpaceManager',
    [string]$HostUrl = 'http://localhost:9000',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$outFile = Join-Path $root 'artifacts\sonar\pre-pr.md'

$token = $env:SONAR_TOKEN
if (-not $token) { $token = [Environment]::GetEnvironmentVariable('SONAR_TOKEN', 'User') }
if (-not $token) { throw 'SONAR_TOKEN is not set.' }
$headers = @{ Authorization = "Bearer $token" }

function Get-Api([string]$path) {
    # Windows PowerShell 5.1 assumes Latin-1 when the response names no charset.
    $response = Invoke-WebRequest "$HostUrl/api/$path" -Headers $headers -UseBasicParsing
    [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json
}

# Keys of all open issues. The key of an issue stays the same between analyses, so a key
# that is present after the analysis and absent before it is a new issue.
function Get-IssueKeys {
    $keys = @{}
    for ($page = 1; ; $page++) {
        $r = Get-Api "issues/search?componentKeys=$ProjectKey&resolved=false&ps=500&p=$page"
        foreach ($issue in $r.issues) { $keys[$issue.key] = "$($issue.rule) $($issue.component.Substring($issue.component.IndexOf(':') + 1)):$($issue.line) $($issue.message)" }
        if ($page * 500 -ge $r.paging.total) { break }
    }
    $keys
}

# A stopped server must fail loudly, not pass silently.
try { $status = (Get-Api 'system/status').status }
catch { throw "SonarQube is not reachable at $HostUrl. Start it first: $($_.Exception.Message)" }
if ($status -ne 'UP') { throw "SonarQube status is '$status', expected 'UP'." }

Push-Location $root
try {
    $commit = (& git rev-parse --short HEAD).Trim()
    $branch = (& git rev-parse --abbrev-ref HEAD).Trim()
    $dirty = [bool](& git status --porcelain)

    $baselineExists = $null -ne (Get-Api "components/show?component=$ProjectKey").component
    $before = Get-IssueKeys

    # sonar-scan.ps1 = begin -> build -> tests with coverage -> end. It throws on a build or test failure.
    $scanFailure = $null
    try { & (Join-Path $PSScriptRoot 'sonar-scan.ps1') -ProjectKey $ProjectKey -HostUrl $HostUrl -SkipTests:$SkipTests }
    catch { $scanFailure = $_.Exception.Message }

    $new = @(); $gate = 'unknown'; $after = @{}
    if (-not $scanFailure) {
        # Wait until the server has processed the uploaded analysis.
        for ($i = 0; (Get-Api "ce/component?component=$ProjectKey").queue.Count -gt 0; $i++) {
            if ($i -ge 60) { throw 'The server did not finish processing the analysis.' }
            Start-Sleep -Seconds 2
        }
        $after = Get-IssueKeys
        $new = @($after.Keys | Where-Object { -not $before.ContainsKey($_) } | ForEach-Object { $after[$_] })
        $gate = (Get-Api "qualitygates/project_status?projectKey=$ProjectKey").projectStatus.status
    }
}
finally {
    Pop-Location
}

$problems = @()
if ($scanFailure) { $problems += "build, tests or analysis failed: $scanFailure" }
if (-not $scanFailure -and $gate -ne 'OK') { $problems += "Quality Gate: $gate" }
if ($new.Count -gt 0) { $problems += "$($new.Count) new Sonar issue(s)" }
if (-not $baselineExists) { $problems += 'no earlier analysis on the server, so "new issues" cannot be told from old ones' }
if ($dirty) { $problems += 'the working tree has uncommitted changes: the result may not match the commit' }

$passed = ($problems.Count -eq 0)
$tests = if ($SkipTests) { 'tests skipped' } else { 'tests passed' }
$line = if ($passed) {
    "Pre-PR check passed on $commit ($branch), $(Get-Date -Format 'yyyy-MM-dd HH:mm'): build and analyzers without warnings, $tests, " +
        "Sonar Quality Gate $gate, new Sonar issues: 0 (open before: $($before.Count), after: $($after.Count))."
}
else {
    "Pre-PR check FAILED on $commit ($branch), $(Get-Date -Format 'yyyy-MM-dd HH:mm'): " + ($problems -join '; ') + '.'
}

New-Item -ItemType Directory -Force (Split-Path $outFile) | Out-Null
$md = @($line)
if ($new.Count -gt 0) { $md += '', 'New issues:'; $md += $new | ForEach-Object { "- $_" } }
$md | Set-Content $outFile -Encoding UTF8

Write-Host ''
Write-Host $line -ForegroundColor $(if ($passed) { 'Green' } else { 'Red' })
$new | ForEach-Object { Write-Host "  new: $_" -ForegroundColor Yellow }
Write-Host "Written to $outFile"
if (-not $passed) { exit 1 }
