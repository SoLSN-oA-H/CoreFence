# CoreFence.exe をビルドする（1 ファイルの exe を dist\ に出す）
# 必要なもの：.NET SDK（6 以降）。出来上がる exe は .NET Framework 4.8（Windows 10/11 に標準）で動く
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

dotnet build (Join-Path $root 'src') -c Release -nologo
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
Copy-Item (Join-Path $root 'src\bin\Release\net48\CoreFence.exe') $dist -Force
Write-Host "OK: $dist\CoreFence.exe"
