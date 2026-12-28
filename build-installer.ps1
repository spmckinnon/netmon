# Build the NetMon installer: self-contained win-x64 publish, then Inno Setup.
# Usage:  .\build-installer.ps1        (from the repo root or anywhere)
# Output: publish\  (app)  and, when ISCC is installed, output\NetMon-Setup-<version>.exe
# Self-contained: no .NET runtime needed on the target machine.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

# Version from the app csproj (keeps the installer and AssemblyInformationalVersion in sync).
$csproj = Join-Path $root 'app\NetMon.App\NetMon.App.csproj'
$version = '1.0.0'
if (Test-Path $csproj) {
    $m = [regex]::Match((Get-Content $csproj -Raw), '<Version>\s*([^<]+?)\s*</Version>')
    if ($m.Success) { $version = $m.Groups[1].Value.Trim() }
}
Write-Host "Building NetMon $version (self-contained win-x64)..."

dotnet publish (Join-Path $root 'app\NetMon.App\NetMon.App.csproj') `
    -c Release -r win-x64 --self-contained true -o (Join-Path $root 'publish')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$exe = Join-Path $root "publish\NetMon.App.exe"
if (-not (Test-Path $exe)) { throw "Publish output missing: $exe" }
Write-Host "Publish OK: $exe"

$iscc = (Get-Command ISCC -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    foreach ($candidate in @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'))) {
        if (Test-Path $candidate) { $iscc = $candidate; break }
    }
}
if (-not $iscc) {
    Write-Host ''
    Write-Host 'Publish done, but Inno Setup was not found (no ISCC on PATH or in' -ForegroundColor Yellow
    Write-Host "'Program Files (x86)\Inno Setup 6'). Install Inno Setup 6, then re-run" -ForegroundColor Yellow
    Write-Host '.\build-installer.ps1 (or compile NetMon.iss with ISCC directly).' -ForegroundColor Yellow
    exit 0
}

Write-Host "Compiling installer with $iscc ..."
& $iscc "/DMyAppVersion=$version" (Join-Path $root 'NetMon.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }

$setup = Join-Path $root "output\NetMon-Setup-$version.exe"
if (-not (Test-Path $setup)) { throw "Installer not produced: $setup" }
Write-Host "Installer OK: $setup"
