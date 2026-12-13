param([switch]$Deploy)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$reportDir = Join-Path $projectRoot 'docs/verification/20260926-overlay-settings'
$exe = Join-Path $projectRoot 'runtime-package/Smm2ChallengeTracker.App.exe'
if (-not $Deploy) {
    $dataDir = Join-Path $projectRoot 'work/update-launch-data'
    $app = Start-Process -FilePath $exe -ArgumentList "--data-dir `"$dataDir`" --verify-window-close" -WindowStyle Hidden -PassThru
    try {
        Start-Sleep -Seconds 8
        $app.Refresh()
        $result = [ordered]@{ verifiedAt = [DateTimeOffset]::Now; pid = $app.Id; responding = (-not $app.HasExited -and $app.Responding) }
        if (-not $result.responding) { throw 'Published app failed responding check.' }
        if (-not $app.WaitForExit(15000)) { throw 'Published app did not close cleanly.' }
        $result.exitCode = $app.ExitCode
        $result | ConvertTo-Json | Set-Content (Join-Path $reportDir 'runtime-launch.json') -Encoding utf8
        if ($app.ExitCode -ne 0) { throw 'Published app close failed.' }
    } finally { if (-not $app.HasExited) { Stop-Process -Id $app.Id } }
    Write-Output '8-second responding and clean close passed.'
    exit
}
foreach ($name in @('runtime-smoke.json','runtime-launch.json')) {
    $result = Get-Content (Join-Path $reportDir $name) -Raw | ConvertFrom-Json
    if ($name -eq 'runtime-smoke.json' -and ($result.errors.Count -gt 0 -or ($result.checks.PSObject.Properties | Where-Object { -not $_.Value }))) { throw 'Published verification failed.' }
    if ($name -eq 'runtime-launch.json' -and (-not $result.responding -or $result.exitCode -ne 0)) { throw 'Published launch failed.' }
}
$runtime = Join-Path $projectRoot 'runtime'
foreach ($folder in 'ocr', 'Assets', 'data') {
    New-Item -ItemType Directory -Path (Join-Path $runtime $folder) -Force | Out-Null
}
$before = @(Get-ChildItem (Join-Path $runtime 'data') -Recurse -File | Get-FileHash | Select-Object Path,Hash)
$backup = Join-Path $projectRoot ('work/runtime-before-update-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $backup | Out-Null
$files = @(
    'Smm2ChallengeTracker.App.exe'
    'Smm2ChallengeTracker.App.pdb'
    'Assets/NotoSansKR-OFL.txt'
    'Assets/Pretendard-OFL.txt'
    'ocr/worker.py'
    'smm2-death-detector.dll'
    'obs-smm2-deathcount-LICENSE.txt'
)
foreach ($name in $files) {
    $installedName = if ($name -eq 'Smm2ChallengeTracker.App.exe') { 'SMM2 Tracker.exe' } else { $name }
    $destination = Join-Path $runtime $installedName
    $staged = Join-Path $runtime ($name + '.new')
    Copy-Item -LiteralPath (Join-Path $projectRoot "runtime-package/$name") -Destination $staged -Force
    if (Test-Path -LiteralPath $destination) {
        [System.IO.File]::Replace($staged, $destination, (Join-Path $backup ([IO.Path]::GetFileName($installedName))))
    } else { Move-Item -LiteralPath $staged -Destination $destination }
    if ((Get-FileHash $destination).Hash -ne (Get-FileHash (Join-Path $projectRoot "runtime-package/$name")).Hash) { throw 'Runtime copy hash mismatch.' }
}
foreach ($name in @('cloudflared.exe','config.yml','Smm2ChallengeTracker.App.exe')) {
    $obsolete = Join-Path $runtime $name
    if (Test-Path -LiteralPath $obsolete) { Move-Item -LiteralPath $obsolete -Destination $backup }
}
$after = @(Get-ChildItem (Join-Path $runtime 'data') -Recurse -File | Get-FileHash | Select-Object Path,Hash)
if (Compare-Object $before $after -Property Path,Hash) { throw 'User data changed during deployment.' }
@{ verifiedAt = [DateTimeOffset]::Now; dataFilesPreserved = $before.Count; backup = $backup; executableHash = (Get-FileHash (Join-Path $runtime 'SMM2 Tracker.exe')).Hash } | ConvertTo-Json | Set-Content (Join-Path $reportDir 'deployment.json') -Encoding utf8
Write-Output 'Verified runtime deployed; user data hashes unchanged.'
