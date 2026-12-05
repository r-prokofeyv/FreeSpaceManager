# Full SonarQube analysis of the solution: begin -> build -> tests with coverage -> end.
# Needs a local SonarQube server, the dotnet-sonarscanner global tool and a user token
# in the SONAR_TOKEN environment variable (process or user scope). The token is never printed.
# Usage:
#   powershell -File tools/sonar-scan.ps1 [-SkipTests]
#   powershell -File tools/sonar-report.ps1
param(
    [string]$ProjectKey = 'FreeSpaceManager',
    [string]$HostUrl = 'http://localhost:9000',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$results = Join-Path $root 'artifacts\sonar\TestResults'

if (-not $env:SONAR_TOKEN) { $env:SONAR_TOKEN = [Environment]::GetEnvironmentVariable('SONAR_TOKEN', 'User') }
if (-not $env:SONAR_TOKEN) { throw 'SONAR_TOKEN is not set.' }

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE" }
}

Push-Location $root
try {
    # Old reports would be imported together with the new ones.
    if (Test-Path $results) { Remove-Item $results -Recurse -Force }

    $begin = @(
        'sonarscanner', 'begin', "/k:$ProjectKey", "/n:$ProjectKey",
        "/d:sonar.host.url=$HostUrl", "/d:sonar.token=$env:SONAR_TOKEN",
        '/d:sonar.scanner.skipJreProvisioning=true',
        # Spikes are throwaway experiments, not part of the application.
        '/d:sonar.exclusions=spikes/**,artifacts/**,TestResults/**,.vs/**',
        # The WinUI shell is checked by UI tests, not unit tests; its code is still analyzed.
        '/d:sonar.coverage.exclusions=src/FreeSpaceManager.App/**',
        "/d:sonar.cs.vscoveragexml.reportsPaths=$results\merged\*.coveragexml",
        "/d:sonar.cs.vstest.reportsPaths=$results\*.trx"
    )
    Invoke-Dotnet @begin

    # --no-incremental: the analyzers only see files that are actually compiled.
    Invoke-Dotnet build FreeSpaceManager.slnx -c Debug --no-incremental

    $testFailure = $null
    if (-not $SkipTests) {
        try {
            Invoke-Dotnet test --solution FreeSpaceManager.slnx -c Debug --no-build `
                --results-directory $results --report-trx `
                --coverage --coverage-output-format xml
        }
        catch { $testFailure = $_ }
        # MTP merges the reports of all test projects into merged\. The XML format has the .xml
        # extension, so rename it to something the import pattern cannot confuse with other files.
        Get-ChildItem (Join-Path $results 'merged') -Filter '*.xml' -ErrorAction SilentlyContinue |
            Rename-Item -NewName { $_.BaseName + '.coveragexml' }
    }

    Invoke-Dotnet sonarscanner end "/d:sonar.token=$env:SONAR_TOKEN"
    if ($testFailure) { throw "Analysis uploaded, but tests failed: $testFailure" }
}
finally {
    Pop-Location
}
