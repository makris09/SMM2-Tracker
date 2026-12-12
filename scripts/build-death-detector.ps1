$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$source = Join-Path $root 'third-party/obs-smm2-deathcount'
$output = Join-Path $root 'runtime-package'
New-Item -ItemType Directory -Force $output | Out-Null
& g++ -std=c++17 -O2 -shared -static -o (Join-Path $output 'smm2-death-detector.dll') (Join-Path $source 'detector.cpp') (Join-Path $source 'tracker_bridge.cpp')
if ($LASTEXITCODE -ne 0) { throw 'Native death detector build failed.' }
Copy-Item -LiteralPath (Join-Path $source 'LICENSE') -Destination (Join-Path $output 'obs-smm2-deathcount-LICENSE.txt') -Force
