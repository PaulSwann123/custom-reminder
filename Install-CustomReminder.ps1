# Builds, signs and installs the Custom Reminder MSIX package.
#
# Prerequisites (one-time):
#   - A code-signing certificate with subject matching the package publisher
#     (CN=Paul Swann) in Cert:\CurrentUser\My, trusted in LocalMachine\TrustedPeople.
#     Trusting in LocalMachine requires one elevated approval; see STORE_SUBMISSION.md.
#
# Usage:  powershell -File Install-CustomReminder.ps1 [-SkipBuild]
param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
$env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"

if (-not $SkipBuild) {
    Write-Host "Running regression tests..."
    & $dotnet run --project "$root\CustomReminder.Tests\CustomReminder.Tests.csproj" -c Release
    if ($LASTEXITCODE -ne 0) { throw "Regression tests failed - not installing" }
    Write-Host "Building Release MSIX..."
    & $dotnet build "$root\CustomReminder\CustomReminder.csproj" -c Release -p:Platform=x64 -r win-x64 `
        -p:SelfContained=true -p:GenerateAppxPackageOnBuild=true
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
}

$msix = Get-ChildItem "$root\CustomReminder\AppPackages" -Recurse -Filter *.msix |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $msix) { throw "No MSIX found under CustomReminder\AppPackages" }
Write-Host "Package: $($msix.FullName)"

# Publisher in Package.appxmanifest must match the certificate subject.
$manifest = [xml](Get-Content "$root\CustomReminder\Package.appxmanifest")
$publisher = $manifest.Package.Identity.Publisher -replace '^CN=', ''
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object {
    $_.Subject -eq "CN=$publisher" -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date)
} | Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) { throw "No usable code-signing certificate for CN=$publisher in Cert:\CurrentUser\My" }

$signtool = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter signtool.exe |
    Where-Object FullName -match 'x64' | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $signtool) { throw "signtool.exe not found in the NuGet build-tools cache" }

Write-Host "Signing with certificate $($cert.Thumbprint)..."
& $signtool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint $msix.FullName | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Signing failed" }

Write-Host "Stopping any running instance..."
Get-Process CustomReminder -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Installing..."
Add-AppxPackage -Path $msix.FullName -ForceUpdateFromAnyVersion
$pkg = Get-AppxPackage -Name $manifest.Package.Identity.Name
if (-not $pkg) { throw "Install failed" }
Write-Host "Installed $($pkg.Name) $($pkg.Version) - family: $($pkg.PackageFamilyName)"
Write-Host ('Launch from Start menu, or: explorer shell:AppsFolder\{0}!App' -f $pkg.PackageFamilyName)
