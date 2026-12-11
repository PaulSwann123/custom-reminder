# Builds the Inno Setup install wizard for Custom Reminder.
# Finds the newest x64 MSIX in AppPackages, derives the version from its
# filename, generates wizard branding images, compiles the installer and
# signs it with the development certificate.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$here = $PSScriptRoot
$iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) { throw "Inno Setup compiler not found at $iscc" }

# --- locate newest MSIX and parse version ---
$msix = Get-ChildItem (Join-Path $root 'CustomReminder\AppPackages') -Recurse -Filter '*_x64.msix' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $msix) { throw 'No x64 MSIX found. Build the Release package first (Install-CustomReminder.ps1).' }
if ($msix.Name -notmatch '_([\d\.]+)_x64\.msix$') { throw "Cannot parse version from $($msix.Name)" }
$version = $Matches[1].TrimEnd('.')
$shortVersion = ($version -split '\.')[0..2] -join '.'
Write-Host "MSIX: $($msix.Name)  (version $version)"

# --- stage files ---
$staging = Join-Path $here 'staging'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item $staging -ItemType Directory | Out-Null
Copy-Item $msix.FullName (Join-Path $staging $msix.Name)

$cert = Get-ChildItem cert:\CurrentUser\My, cert:\LocalMachine\My -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -eq 'CN=Paul Swann' -and $_.HasPrivateKey } | Select-Object -First 1
if (-not $cert) { throw 'Signing certificate CN=Paul Swann with private key not found.' }
Export-Certificate -Cert $cert -FilePath (Join-Path $staging 'CustomReminder-signing.cer') -Type CERT | Out-Null

# --- wizard branding images from the app logo ---
Add-Type -AssemblyName System.Drawing
$logoPath = Join-Path $root 'CustomReminder\Assets\LogoSource.png'
$logo = [System.Drawing.Image]::FromFile($logoPath)

function Save-WizardImage($path, $w, $h, [bool]$sidebar) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'HighQuality'
    $g.InterpolationMode = 'HighQualityBicubic'
    $accent = [System.Drawing.Color]::FromArgb(0, 90, 158)
    if ($sidebar) {
        $g.Clear([System.Drawing.Color]::White)
        $brush = New-Object System.Drawing.SolidBrush($accent)
        $g.FillRectangle($brush, 0, 0, $w, $h)
        $brush.Dispose()
        $edge = [int]($w * 0.55)
        $x = [int](($w - $edge) / 2); $y = [int]($h * 0.18)
        $g.DrawImage($logo, (New-Object System.Drawing.Rectangle($x, $y, $edge, $edge)))
    } else {
        $g.Clear([System.Drawing.Color]::White)
        $edge = [int]([Math]::Min($w, $h) * 0.9)
        $g.DrawImage($logo, (New-Object System.Drawing.Rectangle([int](($w-$edge)/2), [int](($h-$edge)/2), $edge, $edge)))
    }
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Bmp)
    $bmp.Dispose()
}
Save-WizardImage (Join-Path $here 'wizard-image.bmp') 164 314 $true
Save-WizardImage (Join-Path $here 'wizard-small.bmp') 55 55 $false
$logo.Dispose()
Write-Host 'wizard images generated'

# --- compile ---
$outDir = Join-Path $root 'artifacts\wizard-out'
New-Item $outDir -ItemType Directory -Force | Out-Null
& $iscc "/DAppVersion=$shortVersion" "/DMsixFile=$($msix.Name)" (Join-Path $here 'CustomReminder.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }

$setup = Get-ChildItem $outDir -Filter 'CustomReminder-Setup-*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) { throw 'Compiler produced no setup exe.' }

# --- sign ---
$signtool = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools\10.0.26100.4654\bin\10.0.26100.0\x64\signtool.exe'
if (Test-Path $signtool) {
    & $signtool sign /fd sha256 /sha1 $cert.Thumbprint /tr http://timestamp.digicert.com /td sha256 $setup.FullName | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Host "signed $($setup.Name)" } else { Write-Host 'warning: signing failed (setup still built)' }
}

# --- copy into dist ---
$dist = Join-Path $root 'artifacts\dist'
New-Item $dist -ItemType Directory -Force | Out-Null
Copy-Item $setup.FullName (Join-Path $dist $setup.Name) -Force
Write-Host "wizard ready: artifacts\dist\$($setup.Name)  ($([math]::Round($setup.Length/1MB,1)) MB)"
