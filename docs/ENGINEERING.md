# Engineering upgrade

## Audit (9 December 2026)

Reviewed every C# source, XAML page, project and manifest in the original application.
There was no automated test project or CI configuration.

Confirmed defects:

- Scheduler increments occurrence count on both fire and acknowledgement.
- Persistent recovery is blocked by LastFiredKey; snooze substitutes its wake time for the original occurrence.
- Editing mutates scheduler-owned objects before save, resets schedules and enables disabled reminders.
- Missed medication occurrences are not recorded; dose logging permits duplicates/future doses.
- Restore copies over an open WAL database and launches a second process before releasing its mutex.
- StartupTask is neither queried nor changed in packaged builds.
- Development Premium unlock contaminates the Store purchase cache; restoration can report stale ownership.
- One global audio player causes alarms and previews to stop each other; TTS stops looping audio.
- Category creation opens a nested ContentDialog, which WinUI does not support.
- Custom accent gating only blocks the pointer, leaving keyboard interaction enabled.
- Fixed-width pages, missing search/selection and incomplete default sound previews impede use.

## Architecture

`CustomReminder.Core` contains UI-independent models, SQLite persistence, recurrence,
occurrence processing, productivity and data services. The Windows project owns
WinUI views, dispatching, audio, Store licensing and OS integration. The core can
be exercised with temporary databases and a supplied clock without Windows UI.

Schema upgrades are additive and transactional. Scheduling uses an occurrence ledger:
record a delivery and advance the schedule atomically; acknowledge/snooze the original
occurrence independently. An unacknowledged persistent occurrence is recoverable after
restart. All public scheduler mutations are serialised. Reminder wall times follow the
chosen zone (or the current Windows zone); DST gaps move to the first valid minute and
ambiguous times use the earlier UTC instant, once per wall occurrence.

See `VERIFICATION.md` for executed checks and OS/Store acceptance requirements.
