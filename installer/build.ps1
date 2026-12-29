# Publishes Katvera with its own .NET runtime and builds artifacts\Katvera-Setup-<version>.exe.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (!$iscc) { throw 'Inno Setup 6 bulunamadı. / Inno Setup 6 not found.' }
# Old files here would end up in the setup.
$files = "$root\artifacts\setup-files"
if (Test-Path $files) { Remove-Item $files -Recurse -Force }
dotnet publish "$root\app" -c Release -r win-x64 --self-contained -o $files -v q
if ($LASTEXITCODE) { throw 'dotnet publish' }
& $iscc /Q "/DAppVersion=$version" "$PSScriptRoot\Katvera.iss"
if ($LASTEXITCODE) { throw 'ISCC' }
Get-FileHash "$root\artifacts\Katvera-Setup-$version.exe" -Algorithm SHA256 | Format-List Path, Hash
