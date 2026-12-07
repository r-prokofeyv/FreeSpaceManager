# Checks the branch before a pull request: build (warnings = errors, analyzers), tests and a full
# SonarQube analysis of the current commit, then checks the Quality Gate of that analysis and compares
# the open issues on the server before and after it.
# Writes the verdict to artifacts/sonar/pre-pr.md - paste it into the pull request description.
# Publishes the verdict as the commit status "sonar/local" on GitHub (needs the commit to be pushed
# and the `gh` CLI signed in). Only the verdict goes to GitHub, never the code or the report.
# Without GitHub Pro a status cannot block a merge (branch protection is unavailable for private
# repositories), but the pull request page shows whether this exact commit passed.
# Needs the local SonarQube server running and SONAR_TOKEN (see tools/sonar-scan.ps1). The token is never printed.
# Exit code: 0 - everything passed, 1 - a check failed.
# Usage:
#   powershell -File tools/pre-pr-check.ps1 [-SkipTests] [-NoStatus]
#   powershell -File tools/pre-pr-check.ps1 -PublishOnly   # no new scan: verify that the server already
#                                                          # analyzed HEAD, then publish the status
param(
    [string]$ProjectKey = 'FreeSpaceManager',
    [string]$HostUrl = 'http://localhost:9000',
    [switch]$SkipTests,
    [switch]$NoStatus,
    [switch]$PublishOnly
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

# Publishes the verdict for the commit on GitHub. A failure here is only a warning: the verdict itself stands.
function Publish-CommitStatus([string]$sha, [string]$state, [string]$description) {
    if ($description.Length -gt 140) { $description = $description.Substring(0, 137) + '...' }
    try {
        $repo = (& gh repo view --json nameWithOwner -q .nameWithOwner).Trim()
        & gh api "repos/$repo/statuses/$sha" -f "state=$state" -f 'context=sonar/local' `
            -f "description=$description" -f "target_url=$HostUrl/dashboard?id=$ProjectKey" --silent
        if ($LASTEXITCODE -ne 0) { throw "gh exited with code $LASTEXITCODE" }
        Write-Host "GitHub commit status sonar/local = $state published for $($sha.Substring(0, 7))."
    }
    catch {
        Write-Warning "The commit status was not published (is the commit pushed? is gh signed in?): $($_.Exception.Message)"
    }
}

# A stopped server must fail loudly, not pass silently.
try { $status = (Get-Api 'system/status').status }
catch { throw "SonarQube is not reachable at $HostUrl. Start it first: $($_.Exception.Message)" }
if ($status -ne 'UP') { throw "SonarQube status is '$status', expected 'UP'." }

Push-Location $root
try {
    $sha = (& git rev-parse HEAD).Trim()
    $commit = $sha.Substring(0, 7)
    $branch = (& git rev-parse --abbrev-ref HEAD).Trim()
    $dirty = [bool](& git status --porcelain)

    $baselineExists = $null -ne (Get-Api "components/show?component=$ProjectKey").component
    $before = if ($PublishOnly) { @{} } else { Get-IssueKeys }

    # A plain build first: the scanner's build below does not fail on warnings. Then
    # sonar-scan.ps1 = begin -> build -> tests with coverage -> end; it throws on a build or test failure.
    $scanFailure = $null
    if (-not $PublishOnly) {
        try {
            & dotnet build FreeSpaceManager.slnx -c Debug --no-incremental -warnaserror
            if ($LASTEXITCODE -ne 0) { throw "the build has warnings or errors (dotnet build exited with code $LASTEXITCODE)" }
            & (Join-Path $PSScriptRoot 'sonar-scan.ps1') -ProjectKey $ProjectKey -HostUrl $HostUrl -SkipTests:$SkipTests
        }
        catch { $scanFailure = $_.Exception.Message }
    }

    $new = @(); $gate = 'unknown'; $after = @{}; $analysisRevision = $null
    if (-not $scanFailure) {
        # Wait until the server has processed the uploaded analysis.
        for ($i = 0; (Get-Api "ce/component?component=$ProjectKey").queue.Count -gt 0; $i++) {
            if ($i -ge 60) { throw 'The server did not finish processing the analysis.' }
            Start-Sleep -Seconds 2
        }
        # The newest analysis records the commit it was made on; its Quality Gate is the verdict.
        $analysis = (Get-Api "project_analyses/search?project=$ProjectKey&ps=1").analyses | Select-Object -First 1
        if ($analysis) {
            $analysisRevision = $analysis.revision
            $gate = (Get-Api "qualitygates/project_status?analysisId=$($analysis.key)").projectStatus.status
        }
        $after = Get-IssueKeys
        if (-not $PublishOnly) {
            $new = @($after.Keys | Where-Object { -not $before.ContainsKey($_) } | ForEach-Object { $after[$_] })
        }
    }
}
finally {
    Pop-Location
}

$problems = @()
if ($scanFailure) { $problems += "build, tests or analysis failed: $scanFailure" }
if (-not $scanFailure -and $analysisRevision -ne $sha) { $problems += "the newest Sonar analysis is not of this commit (analyzed: $(if ($analysisRevision) { $analysisRevision.Substring(0, 7) } else { 'none' }))" }
if (-not $scanFailure -and $gate -ne 'OK') { $problems += "Quality Gate: $gate" }
if ($new.Count -gt 0) { $problems += "$($new.Count) new Sonar issue(s)" }
if (-not $PublishOnly -and -not $baselineExists) { $problems += 'no earlier analysis on the server, so "new issues" cannot be told from old ones' }
if ($dirty) { $problems += 'the working tree has uncommitted changes: the result may not match the commit' }

$passed = ($problems.Count -eq 0)
$build = if ($PublishOnly) { 'build not run here' } else { 'build and analyzers without warnings' }
$tests = if ($PublishOnly) { 'tests not run here' } elseif ($SkipTests) { 'tests skipped' } else { 'tests passed' }
$issues = if ($PublishOnly) { "open Sonar issues: $($after.Count)" } else { "new Sonar issues: 0 (open before: $($before.Count), after: $($after.Count))" }
$line = if ($passed) {
    "Pre-PR check passed on $commit ($branch), $(Get-Date -Format 'yyyy-MM-dd HH:mm'): $build, $tests, " +
        "Sonar Quality Gate $gate, $issues."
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

# With uncommitted changes the analysis does not describe the commit, so nothing is published for it.
if ($NoStatus) { }
elseif ($dirty) { Write-Host 'GitHub status not published: commit or stash the changes first.' }
elseif ($passed) { Publish-CommitStatus $sha 'success' "Quality Gate $gate, $issues" }
else { Publish-CommitStatus $sha 'failure' ($problems -join '; ') }

if (-not $passed) { exit 1 }
