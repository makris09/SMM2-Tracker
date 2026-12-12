param([switch]$Published)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$reportDir = Join-Path $projectRoot 'docs/verification/20260922-course-windows'
New-Item -ItemType Directory -Force $reportDir | Out-Null
$env:DOTNET_ROOT = Join-Path $projectRoot 'work/dotnet'
$exe = if ($Published) { Join-Path $projectRoot 'runtime-package/Smm2ChallengeTracker.App.exe' } else { Join-Path $projectRoot 'src/Smm2ChallengeTracker.App/bin/Debug/net9.0-windows/Smm2ChallengeTracker.App.exe' }
$prefix = if ($Published) { 'runtime' } else { 'source' }
foreach ($kind in @('course', 'course-ui')) {
    $report = Join-Path $reportDir "$prefix-$kind.json"
    $dataDir = Join-Path $projectRoot "work/$prefix-course-windows-data"
    $process = Start-Process -FilePath $exe -ArgumentList "--$kind-test --report `"$report`" --data-dir `"$dataDir`"" -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) { Stop-Process -Id $process.Id; throw "$kind timed out" }
    if ($process.ExitCode -ne 0) { throw "$kind failed: $($process.ExitCode)" }
    Write-Output "$prefix $kind passed"
}
if (-not $Published) {
    if (!$env:NODE_PATH) { $env:NODE_PATH = Join-Path $projectRoot 'node_modules' }
    & node (Join-Path $PSScriptRoot 'verify-course-animation-browser.cjs') $reportDir
    if ($LASTEXITCODE -ne 0) { throw 'Browser animation verification failed' }
} else {
    $dataDir = Join-Path $projectRoot 'work/course-windows-launch-data'
    $app = Start-Process -FilePath $exe -ArgumentList "--data-dir `"$dataDir`" --verify-window-close" -WindowStyle Hidden -PassThru
    try {
        Start-Sleep -Seconds 8
        $app.Refresh()
        $result = [ordered]@{ verifiedAt=[DateTimeOffset]::Now; pid=$app.Id; responding=(-not $app.HasExited -and $app.Responding) }
        $result | ConvertTo-Json | Set-Content (Join-Path $reportDir 'runtime-launch.json') -Encoding utf8
        if (-not $result.responding) { throw 'Application was not responding after 8 seconds' }
        if (-not $app.WaitForExit(10000)) { throw 'Application did not close normally' }
        if ($app.ExitCode -ne 0) { throw 'Application closed with an error' }
    } finally { if (-not $app.HasExited) { Stop-Process -Id $app.Id } }
}
