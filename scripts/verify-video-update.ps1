param([switch]$Published, [switch]$Smoke, [switch]$Ui, [switch]$Replay)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
Set-Location $projectRoot
$reportDir = Join-Path $projectRoot 'docs/verification/20260926-overlay-settings'
New-Item -ItemType Directory -Force $reportDir | Out-Null
$env:DOTNET_ROOT = Join-Path $projectRoot 'work/dotnet'
$exe = if ($Published) { Join-Path $projectRoot 'runtime-package/Smm2ChallengeTracker.App.exe' } else { Join-Path $projectRoot 'src/Smm2ChallengeTracker.App/bin/Debug/net9.0-windows/Smm2ChallengeTracker.App.exe' }
$prefix = if ($Published) { 'runtime' } else { 'source' }
$kind = if ($Replay) { 'replay' } elseif ($Smoke) { 'smoke' } elseif ($Ui) { 'course-ui' } else { 'course' }
$report = Join-Path $reportDir "$prefix-$kind.json"
$dataDir = Join-Path $projectRoot "work/video-$prefix-$kind-data"
$arguments = if ($Replay) { "--video-replay `"$(Join-Path $projectRoot 'work/video-replay')`" --report `"$report`"" } else { "--$kind-test --report `"$report`" --data-dir `"$dataDir`"" }
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
try {
    if (-not $process.WaitForExit(240000)) { throw "$kind timed out (PID $($process.Id))" }
    Write-Output "ExitCode=$($process.ExitCode); report=$report"
    if (Test-Path $report) { $result = Get-Content $report -Raw | ConvertFrom-Json; $result.errors; $result.checks.PSObject.Properties | Where-Object { -not $_.Value } | Select-Object Name,Value }
    exit $process.ExitCode
} finally { if (-not $process.HasExited) { Stop-Process -Id $process.Id } }
