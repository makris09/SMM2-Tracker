$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$reportDir = Join-Path $projectRoot 'docs/verification/20260922-course-exit'
$exe = Join-Path $projectRoot 'runtime-package/Smm2ChallengeTracker.App.exe'
$smokeReport = Join-Path $reportDir 'runtime-course.json'
$smoke = Start-Process -FilePath $exe -ArgumentList "--course-test --report `"$smokeReport`"" -WindowStyle Hidden -PassThru
if (-not $smoke.WaitForExit(120000)) { Stop-Process -Id $smoke.Id; throw 'Course test timed out.' }
if ($smoke.ExitCode -ne 0) { throw "Smoke test failed: $($smoke.ExitCode)" }
$dataDir = Join-Path $projectRoot 'work/course-exit-launch-data'
$app = Start-Process -FilePath $exe -ArgumentList "--data-dir `"$dataDir`" --verify-window-close" -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Seconds 8
    $app.Refresh()
    $result = [ordered]@{ verifiedAt = [DateTimeOffset]::Now; pid = $app.Id; exitedEarly = $app.HasExited; responding = (-not $app.HasExited -and $app.Responding); executable = $exe }
    $result | ConvertTo-Json | Set-Content (Join-Path $reportDir 'runtime-launch.json') -Encoding utf8
    if (-not $result.responding) { throw 'Published application did not remain responsive for 8 seconds.' }
    if (-not $app.WaitForExit(10000)) { throw 'Published application did not close cleanly.' }
    if ($app.ExitCode -ne 0) { throw "Published application failed on close: $($app.ExitCode)" }
} finally {
    if (-not $app.HasExited) { Stop-Process -Id $app.Id }
}
Write-Output 'Published course test and 8-second responding check passed.'
