; Custom Reminder — Inno Setup install wizard
; Compiled by installer\Build-SetupWizard.ps1 which passes /DAppVersion and /DMsixFile.

#ifndef AppVersion
  #define AppVersion "1.2.7"
#endif
#ifndef MsixFile
  #define MsixFile "CustomReminder_1.2.7.0_x64.msix"
#endif

[Setup]
AppName=Custom Reminder
AppVersion={#AppVersion}
AppPublisher=Paul Swann
AppPublisherURL=https://devin.ai
DefaultDirName={commonpf}\CustomReminderSetup
WizardStyle=modern
PrivilegesRequired=admin
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir=..\artifacts\wizard-out
OutputBaseFilename=CustomReminder-Setup-{#AppVersion}
DisableProgramGroupPage=yes
DisableDirPage=yes
InfoBeforeFile=info.txt
WizardImageFile=wizard-image.bmp
WizardSmallImageFile=wizard-small.bmp
SetupIconFile=..\CustomReminder\Assets\app.ico
; The MSIX registers its own entry in Settings > Apps, so the wizard itself
; does not need a separate uninstall entry.
Uninstallable=no
CreateUninstallRegKey=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

[Messages]
WelcomeLabel1=Welcome to the Custom Reminder Setup Wizard
WelcomeLabel2=This wizard will install Custom Reminder {#AppVersion} on your computer.%n%nYour reminders and settings are kept when upgrading an existing installation.
FinishedLabel=Custom Reminder has been installed on your computer. You'll find it in the Start menu.

[Files]
Source: "staging\{#MsixFile}"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "staging\CustomReminder-signing.cer"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "install-app.ps1"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{tmp}\install-app.ps1"""; Flags: runhidden waituntilterminated; StatusMsg: "Installing Custom Reminder..."
Filename: "explorer.exe"; Parameters: "shell:AppsFolder\PaulSwann.CustomReminder_qsr14w0a1v6sp!App"; Description: "Launch Custom Reminder now"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser
