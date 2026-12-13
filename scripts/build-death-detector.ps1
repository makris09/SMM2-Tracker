$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$source = Join-Path $root 'third-party/obs-smm2-deathcount'
$output = Join-Path $root 'runtime-package'
New-Item -ItemType Directory -Force $output | Out-Null
$dll = Join-Path $output 'smm2-death-detector.dll'
$files = 'detector.cpp','tracker_bridge.cpp','code_ocr.cpp' | ForEach-Object { Join-Path $source $_ }
if (Get-Command g++ -ErrorAction SilentlyContinue) {
    & g++ -std=c++17 -O2 -shared -static -o $dll @files
}
elseif (Get-Command cl.exe -ErrorAction SilentlyContinue) {
    $build = Join-Path $root 'work/native'
    New-Item -ItemType Directory -Force -Path $build | Out-Null
    Push-Location -LiteralPath $build
    try {
        & cl.exe /nologo /std:c++17 /O2 /EHsc /utf-8 /MT /LD "/Fe:$dll" @files /link /MACHINE:X64 "/IMPLIB:$build/smm2-death-detector.lib"
    }
    finally {
        Pop-Location
    }
}
else {
    throw 'Use 64-bit MinGW g++ or the x64 Developer PowerShell for Visual Studio.'
}
if ($LASTEXITCODE -ne 0) { throw 'Native death detector build failed.' }
Copy-Item -LiteralPath (Join-Path $source 'LICENSE') -Destination (Join-Path $output 'obs-smm2-deathcount-LICENSE.txt') -Force
