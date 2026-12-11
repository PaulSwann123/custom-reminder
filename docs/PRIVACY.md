# Storage and privacy

Custom Reminder stores reminders, medication entries, tasks, notes and settings
locally. No application account is mandatory. The app does not implement advertising
or analytics. Store purchase/licence operations communicate with Microsoft using
the Windows Store APIs.

Unpackaged data is in `%LOCALAPPDATA%\CustomReminder`. Packaged data is in the
package's LocalState/Data directory. SQLite, imported sounds, local backups and
bounded diagnostic logs live there. Diagnostics record operation/error codes,
not reminder titles, notes or medication contents. Isolated Debug tests additionally
record stack traces in their test directory.

The optional app lock stores a salted PBKDF2-SHA256 verifier (210,000 iterations)
and hides the app's views. It is a privacy screen, **not database encryption**.
Windows device encryption and a protected Windows account are recommended for
protecting files. Backups/JSON exports contain personal information and should be
stored privately.

Backups include the database and imported sound files. Restore validates the
database and preserves this installation's lock password and Store entitlement.
Automatic backups retain the latest 14 local backup files. JSON import/export
handles reminders, categories and productivity items; use full backups to retain
history and sounds.

“Delete all personal data” removes app records, imported sounds and local backups.
It does not remove exports saved elsewhere, the Store entitlement or the privacy
password. The user can remove the password separately after verifying it.
