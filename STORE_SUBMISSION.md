# Microsoft Store submission

## Step-by-step publishing walkthrough

The purchase code, restore flow, offline licence caching and MSIX packaging in this
repository are complete. A real in-app upgrade becomes possible only after the
following Partner Center steps, which require the publisher's own account:

### 1. Enrol and reserve

1. Enrol in the Microsoft Store developer programme at
   <https://partner.microsoft.com/dashboard> (one-time individual registration fee,
   identity verification required).
2. In Partner Center: **Apps and games → New product → MSIX or PWA app**.
3. Reserve the name **Custom Reminder**. If taken, choose another name and update
   the display strings in the app to match.

### 2. Copy the Store identity into the manifest

1. Open the app's **Product identity** page in Partner Center
   (under Product management) — it shows the exact package identity name,
   publisher string and publisher display name assigned by Microsoft.
2. Replace the development identity in `CustomReminder/Package.appxmanifest`:

   ```xml
   <Identity
     Name="(exact Store package identity name)"
     Publisher="(exact CN=... publisher string from Partner Center)"
     Version="1.1.0.0" />
   ```

   and update `<PublisherDisplayName>` in the manifest `<Properties>`.
   The current `PaulSwann.CustomReminder` / `CN=Paul Swann` values are a
   development identity and will never resolve Store purchases.
3. Alternatively use Visual Studio's *Associate with the Store* tooling; editing
   the manifest by hand is equivalent.

### 3. Create the Premium subscription add-ons

> **Note: monetisation is currently disabled** — the app is fully free
> (`LicensingService.IsPremium` is hardwired `true`). Skip this step entirely
> unless you decide to re-enable paid Premium later; the free app submission
> needs no add-ons at all, which also removes the purchase-testing steps.

Premium is a subscription with two billing periods — create **two** add-ons,
one for each tier. Either active subscription unlocks all Premium features.

**Monthly tier:**

1. In the app's Partner Center section: **Add-ons → New add-on → Subscription**.
2. Product ID / in-app offer token: **`CustomReminder.Premium.Monthly`** (exact —
   the app looks up this literal string in `Services/LicensingService.cs`).
3. Billing period: **Monthly**. Price: **£1.99/month** base; fill in regional
   pricing in the pricing section.
4. Set the add-on's store listing (title, description) and publish it with the app.

**Yearly tier:**

1. Same steps, Product ID: **`CustomReminder.Premium.Yearly`** (exact).
2. Billing period: **Annual**. Price: **£10.99/year** base.
3. Publish alongside the monthly add-on.

Notes:

- Do **not** create the old durable `CustomReminder.Premium` add-on — the
  one-time purchase model was replaced by subscriptions.
- Microsoft handles renewals, cancellations, refunds and grace periods; the
  app's licence check (`l.IsActive`) reflects whatever the Store reports.
- Test purchases in a private flight are real subscriptions — cancel them in
  your Microsoft account after testing so they don't keep billing.

### 4. Publish (hidden/private first, then public)

1. Complete the submission properties: age rating (IARC questionnaire), privacy
   policy URL (base it on `docs/PRIVACY.md`, hosted publicly), support contact,
   screenshots and store listing text.
2. **Recommended first pass:** publish with visibility set to hidden/private
   audience (a "flight"). Purchases and restore then become testable end-to-end
   without exposing the app publicly. Test: initial Free state, successful and
   cancelled purchase, already-owned, restore on a second device, offline restart.
3. Upload the MSIX: build it with the command in *Release package* below and
   upload `CustomReminder/AppPackages/.../CustomReminder_*.msix` in the
   **Packages** section of the submission. Microsoft signs the package — local
   signing is not needed for the upload.
4. Run the Windows App Certification Kit locally first (`docs/VERIFICATION.md`
   lists the remaining manual acceptance checks).
5. Once verified, change visibility to public and submit for certification.
   Certification typically completes within a few business days.

After certification, the **Buy Premium** button in the app resolves the live
add-on, shows its real Store price and opens the Microsoft purchase UI.
There is no way to test the purchase pipeline before the app and add-on exist in
Partner Center — the Store APIs have no offline simulator mode.

## How licensing works

The Premium page resolves the associated product and displays its Store price.
Purchases use the Store purchase UI. Restore rechecks ownership. Verified offline
ownership is protected with Windows DPAPI and bound to the package family/current
Windows user. Debug previews are not purchase evidence and are compiled out of
Release.

## Release package

```powershell
dotnet run --project CustomReminder.Tests/CustomReminder.Tests.csproj -c Release
dotnet build CustomReminder/CustomReminder.csproj -c Release -p:Platform=x64 -r win-x64 -p:SelfContained=true -p:GenerateAppxPackageOnBuild=true
```

The package is produced beneath:

```text
CustomReminder/AppPackages/
```

For Store submission, use the Partner Center identity and appropriate Store
upload workflow. Microsoft signs Store-distributed packages. The local test MSIX
is signed with a development certificate, not a Store certificate.

Local installation of a self-signed test MSIX requires its certificate to be
trusted in `LocalMachine\TrustedPeople`, which requires an administrator.
`CustomReminder-dev-signing.cer` is a public certificate only. Do not distribute
the private signing key. Run the unpackaged executable for development without
installing the test certificate.

## Manifest integrations

- `runFullTrust` is required for this native desktop app.
- `CustomReminderStartup` declares optional startup, disabled by default.
  The app requests it only when the user enables it in Settings.
- Toast activation and the COM server use the same declared CLSID.
  The executable argument `----AppNotificationActivated:` follows Windows App
  SDK registration requirements.
- The supplied clock logo is used by the executable, taskbar/tray, Store tile,
  Start menu and splash PNG assets.

## Submission checklist

- Complete the remaining OS/Store checks in `docs/VERIFICATION.md`.
- Run Windows App Certification Kit on the final Release MSIX.
- Test a Store-associated/private-flight install for initial Free state,
  successful/cancelled purchase, already-owned purchase, restore, offline restart,
  entitlement revocation and preservation of existing data.
- Confirm the five-active-reminder limit, and that completed reminders release
  their slot. Import creates disabled copies.
- Test both themes and custom colours with high contrast, keyboard navigation,
  Narrator, different DPI scales and window sizes.
- Verify startup permission states (including Windows policy/user-disabled state).
- Supply screenshots, support contact, age rating and a published privacy policy.
  Use `docs/PRIVACY.md` as the factual basis; add the publisher's real contact.
- State accurately that background alerts require the app to remain in the tray,
  or to start when the user signs in. Do not promise alerts while powered off.
- Describe medication features as user-configured reminders and records. The app
  does not provide medical recommendations or adjust medication schedules.

Reference: [Microsoft's app-notification registration guide](https://learn.microsoft.com/windows/apps/develop/notifications/app-notifications/app-notifications-quickstart).

## Sharing with other computers before the Store launch

**Recommended: the Inno Setup install wizard** — `artifacts/dist/CustomReminder-Setup-<version>.exe`.
A single branded setup wizard recipients double-click: it trusts the signing
certificate, installs the MSIX (keeping package identity), and offers to launch
the app at the end. The wizard itself is signed with the same certificate.
One UAC prompt at start; no uninstall entry of its own because the MSIX
registers itself in Settings → Apps.

To rebuild after a version change:

1. Run `Install-CustomReminder.ps1` (builds, signs, installs locally).
2. Run `installer/Build-SetupWizard.ps1` — it finds the newest MSIX, derives
   the version automatically, regenerates the wizard branding images, compiles
   with Inno Setup (`ISCC.exe`, installed via `winget install JRSoftware.InnoSetup`),
   signs the setup exe and copies it to `artifacts/dist/`.
   The wizard definition lives in `installer/CustomReminder.iss`.

Alternative: `artifacts/dist/CustomReminder-Setup-v*.zip` is the older manual
bundle (signed MSIX + certificate + self-elevating `Install.bat` + README).
Equivalent outcome, less polish.

This is a development-identity sideload for testing. The Store submission
remains the correct public distribution channel: no certificate prompts, no
SmartScreen warnings, automatic updates and working Premium purchases.
