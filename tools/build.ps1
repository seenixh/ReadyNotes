<#
  Builds Ready Notes for release:
    dist\app\                                      the program, with .NET in it
    dist\ReadyNotes-<version>-Setup.exe            the installer (needs Inno Setup 6)
    dist\ReadyNotes-<version>-Setup.exe.sha256     its checksum
  Both files belong to the release on GitHub, with these names and the tag v<version>: installed copies update with them.
  The version comes from src\ReadyNotes\ReadyNotes.csproj.
    powershell -ExecutionPolicy Bypass -File tools\build.ps1 [-SkipTests] [-SkipInstaller] [-ToDesktop]
  -ToDesktop also copies the installer to the desktop.
#>
param([switch]$SkipTests, [switch]$SkipInstaller, [switch]$ToDesktop)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src\ReadyNotes\ReadyNotes.csproj'
$dist = Join-Path $root 'dist'
$app = Join-Path $dist 'app'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
function Step($text) { Write-Host "== $text" -ForegroundColor Cyan }
function Check($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" } }

if (-not $SkipTests) {
    Step 'Tests'
    dotnet test (Join-Path $root 'tests\ReadyNotes.Tests') -v q --nologo; Check 'The tests'
}

Step "Program $version"
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish $project -c Release -r win-x64 --self-contained true -o $app -v q --nologo; Check 'Publishing'

if (-not $SkipInstaller) {
    Step 'Installer'
    $iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 is not installed: winget install JRSoftware.InnoSetup' }
    & $iscc /Qp "/DAppVersion=$version" "/DSource=$app" "/O$dist" "/FReadyNotes-$version-Setup" (Join-Path $root 'installer\ReadyNotes.iss'); Check 'The installer'
    $setup = Join-Path $dist "ReadyNotes-$version-Setup.exe"
    Set-Content "$setup.sha256" "$((Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant())  $(Split-Path $setup -Leaf)" -Encoding ascii -NoNewline
    if ($ToDesktop) { Copy-Item (Join-Path $dist "ReadyNotes-$version-Setup.exe") ([Environment]::GetFolderPath('Desktop')) }
}
Get-ChildItem $dist -Filter *.exe | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }, LastWriteTime
