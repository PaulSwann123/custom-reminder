# Runs inside the setup wizard (already elevated). Trusts the signing
# certificate and installs the MSIX package for the current user.
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$log = Join-Path $env:TEMP 'CustomReminder-setup.log'
"setup started $(Get-Date)" | Out-File $log

$cert = Join-Path $here 'CustomReminder-signing.cer'
$msix = Get-ChildItem $here -Filter '*.msix' | Select-Object -First 1
if (-not $msix) { "no msix found" | Out-File $log -Append; exit 1 }

certutil.exe -addstore -f Root $cert | Out-File $log -Append
try {
    Add-AppxPackage -Path $msix.FullName -ErrorAction Stop
    "installed $($msix.Name)" | Out-File $log -Append
}
catch {
    # Same-or-newer version already installed is fine; anything else is logged.
    $existing = Get-AppxPackage -Name 'PaulSwann.CustomReminder' -ErrorAction SilentlyContinue
    if ($existing) {
        "already present: $($existing.Version) - install skipped ($($_.Exception.Message))" | Out-File $log -Append
    } else {
        "INSTALL FAILED: $($_.Exception.Message)" | Out-File $log -Append
        exit 1
    }
}
exit 0
