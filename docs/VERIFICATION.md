# Verification record

Host: Windows 10 build 19045, x64. SDK: .NET 10.0.405.

Final regression run: **46 checks passed**. Debug build: zero warnings/errors.
Release MSIX generation succeeded. The packaging tool reported one warning:
`mspdbcmf.exe` is unavailable, so it did not produce a separate symbols package.
Install the Visual Studio C++ debugging/build tools before generating Store symbols.
The executable and MSIX were generated successfully.

## Executed

- Debug builds with the supported .NET 10 / Windows App SDK 2.7 toolchain.
- Core regression suite using real SQLite temporary databases and supplied clocks:
  persistent delivery/restart recovery, snooze identity and boundaries, duplicate
  acknowledgement, occurrence limits, missed medication, dose correction,
  monthly/multiple-daily recurrence, DST gap/overlap rules, midnight quiet hours,
  task/checklist persistence, transactional rollback, online backup/restore,
  one-time completion, advance deduplication, timer pause/restart/completion,
  stopwatch pause, habit statistics/streak/undo, password verification/salts,
  JSON import, portable sound backups, lock preservation, invalid-backup rejection,
  arbitrary RGB validation, contrast calculations and notification-colour persistence.
- Actual Windows UI automation: create a reminder from Home, save it, edit/save
  it again, then open/cancel a new reminder from the Reminders page. The process
  remains alive. This covers the reported XamlRoot navigation race and the
  advance-notice panel layout crash.
- Navigation smoke checks for calendar, workspace, focus/timers, statistics,
  medication, history, settings and personalisation.
- Actual UI automation switched Light → Dark → Light; screenshots confirm opaque,
  readable app/sidebar backgrounds. Custom app background and arbitrary notification
  background/text/highlight/border colours were saved and previewed in real windows.
- Supplied logo copied byte-for-byte, resized for manifest assets, and converted
  into a seven-resolution DIB ICO; decoding its 32px frame reproduces the logo.

Screenshots and local build artifacts are under `artifacts/` (not source-controlled).
The final build/test/package results are reported in the delivery message.

## Required before public release

These checks are not replaced by a compilation or simulated-clock test:

1. Hardware sleep and hibernation: create due, persistent, snoozed and medication
   reminders; sleep across due times; resume and verify the ledger, single visible
   alarm per reminder, grace policy and preserved snooze occurrence.
2. Physical Windows restart: opt into startup, reboot, sign in and verify recovery.
   Also verify startup disabled by the user or system policy.
3. Fully exit the app across a due time, relaunch and inspect missed/pending
   recovery. While closed to tray, verify normal delivery without opening the shell.
4. Real DST/zone changes and Windows clock corrections on an isolated machine.
5. Windows 11 and other supported Windows configurations, clean MSIX installation,
   upgrade over an existing install and uninstall/reinstall.
6. Real MP3/WAV output, speech/voice availability, simultaneous alarms, volume ramp,
   high contrast/Narrator, multiple DPI/monitors and all window sizes.
7. Store private-flight purchase/restore/offline/refund flows and WACK certification.

Pending persistent alarms deliberately return after an unclean exit. The delivery
boundary between SQLite and an OS notification cannot provide a universal
exactly-once guarantee; durable receipts prevent normal repeat delivery.
