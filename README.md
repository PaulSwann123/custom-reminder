# Custom Reminder

Native Windows productivity application by **Paul Swann**. C#, .NET 10 LTS,
WinUI 3 / Windows App SDK 2.7, and SQLite. Version 1.1.0.

## Build and run

Install the .NET SDK pinned in `global.json` (10.0.405) and build on Windows.
The SDK installed for this workspace is
`%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`.

```powershell
dotnet build CustomReminder/CustomReminder.csproj -p:Platform=x64 -r win-x64 -p:SelfContained=true
dotnet run --project CustomReminder.Tests/CustomReminder.Tests.csproj
```

The executable is under
`CustomReminder/bin/x64/Debug/net10.0-windows10.0.19041.0/win-x64/CustomReminder.exe`.
It includes its .NET and Windows App SDK runtimes.

For Premium development testing, launch the Debug executable with
`--premium-preview`. This is an in-memory, Debug-only preview: it does not
create a purchase or write into the verified Store entitlement cache.
Release builds have no preview override.

Open `CustomReminder.sln` in a Visual Studio version supporting .NET 10 and
Windows desktop development. Build the x64 configuration.

## Features

- One-time and recurring reminders, daily time lists, weekday schedules,
  end dates and occurrence limits, priorities, categories/subcategories and tags.
- Search/filter/sort, duplication, bulk enable/disable/edit/delete, deletion undo,
  reusable reminder templates and an interactive calendar.
- Standard Windows notifications or custom desktop notifications; persistent and
  full-screen alarms, MP3/WAV import, individual volume, gradual volume, speech,
  silent alerts, quiet hours with priority exceptions, advance notices and snooze.
- Medication names and user-entered dosage, multiple daily schedules,
  recorded/correctable Taken/Skipped/Missed states and refill dates.
- Tasks and subtasks, routine checklists, habit completion/streaks, notes and
  desktop sticky notes. Reorder workspace items by dragging.
- Countdown, stopwatch/laps and Pomodoro sessions. Timer deadlines persist
  across navigation and process restarts.
- Home dashboard with configurable cards/order, global search, context menus,
  an optional tour, daily/weekly statistics.
- Free light/dark/system themes. Premium colour studio with independent light
  and dark palettes, arbitrary RGB picker/hex entry, contrast previews, custom
  fonts and spacing. Per-reminder notification colours override global defaults.
- Local SQLite data, JSON import/export, portable database-and-sounds backups,
  daily automatic backups and restore, optional privacy password and data deletion.

Windows controls the appearance of system notification toasts. Choose **Custom
desktop notification** in the colour studio to apply custom background/text/border
colours. Per-reminder custom colours automatically use this renderer. Full-screen
alarms also use the selected notification colours.

## Editions

**Custom Reminder is completely free.** Every feature is included for everyone:
unlimited active reminders, recurring/repeat alarms, scheduling as far ahead as
you like, custom sounds, text-to-speech, full-screen and persistent alarms,
medication tracking, routines, habits, sticky notes, Pomodoro, templates,
extensive personalisation, weekly statistics and backup/restore. No ads, no
subscriptions, no feature gates.

If the app is useful to you, you can support its development with an optional
donation at [ko-fi.com/paul_swann](https://ko-fi.com/paul_swann) — the app is
free either way and donations unlock nothing extra.

(The Microsoft Store subscription infrastructure remains in the codebase but is
dormant — `LicensingService.IsPremium` is hardwired to `true`.)

Purchase integration requires Partner Center configuration; see
[STORE_SUBMISSION.md](STORE_SUBMISSION.md). Saved reminder configuration is
preserved when entitlement changes. The verified entitlement is protected for
the current Windows user and package identity, outside exported data.

## Reliability and operating constraints

Closing the main window keeps scheduling active when **Keep running in the tray**
is enabled. Fully exiting stops alerts until the app is launched again.
Enable automatic Windows startup to recover reminders after signing in.
The app cannot display alarms while Windows is asleep or powered off.

On recovery, late occurrences are classified using the configured grace period.
Persistent non-medication alarms remain pending until acknowledged. Old medication
occurrences are recorded as missed, without inventing or changing a treatment
schedule. Snooze retains the original occurrence; acknowledgement does not count
an occurrence twice.

Schedules follow Windows' time zone unless a specific zone is selected. During
a DST gap, an occurrence moves to the first valid minute; during an overlap it
runs once at the earlier instant. Pending alerts intentionally return after a
crash; no desktop app can atomically commit a database transaction and display
an OS notification, so a crash in that delivery boundary may re-show a pending
alert. Durable acknowledgement and advance-notice receipts prevent normal replay.

See [docs/VERIFICATION.md](docs/VERIFICATION.md) for tests actually executed and
remaining release checks. Hardware sleep/hibernation, physical reboot, Windows 11,
Store commerce and certification require the documented acceptance testing.

## Source layout

- `CustomReminder.Core`: UI-independent recurrence, occurrence processing,
  productivity, timer state, colour validation and data transfer.
- `CustomReminder/Models`: shared plain data models, compiled into Core.
- `CustomReminder/Services/DatabaseService*`: SQLite repositories and additive
  transactional schema upgrades, compiled into Core.
- `CustomReminder`: Windows UI, OS scheduling host, audio, notification, startup,
  appearance and Store adapters.
- `CustomReminder.Tests`: executable regression suite using isolated temporary
  databases; nonzero exit on failure.
- `CustomReminder/Assets/LogoSource.png`: the original supplied logo.
  `Generate-Assets.ps1` regenerates transparent PNG assets and a multi-size
  executable ICO from it. Branding is embedded in the executable, so it appears
  in Explorer before the app is launched.

See [docs/ENGINEERING.md](docs/ENGINEERING.md) for the original defect audit and
[docs/PRIVACY.md](docs/PRIVACY.md) for storage and privacy details.
