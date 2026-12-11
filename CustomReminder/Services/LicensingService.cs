using Windows.Services.Store;
using System.Security.Cryptography;
using System.Text;

namespace CustomReminder.Services;

/// <summary>
/// Freemium licensing backed by Microsoft Store subscription add-ons
/// (£1.99/month or £10.99/year). Works when the app has package identity
/// (MSIX). The verified licence state is cached locally so Premium keeps
/// working offline for a limited time; the cache expires after 31 days
/// without a successful Store re-verification.
/// </summary>
public class LicensingService
{
    /// <summary>
    /// The add-ons' "In-app offer token" / Product IDs as configured in
    /// Partner Center. Create two subscription add-ons with these Product
    /// IDs — monthly at £1.99/month, yearly at £10.99/year (see
    /// STORE_SUBMISSION.md). Either active subscription unlocks Premium.
    /// </summary>
    public const string MonthlyOfferToken = "CustomReminder.Premium.Monthly";
    public const string YearlyOfferToken = "CustomReminder.Premium.Yearly";

    /// <summary>Fixed entropy for the offline licence cache; never changes.</summary>
    private const string CacheEntropy = "CustomReminder.Premium";

    /// <summary>How long the offline cache stays valid without Store re-verification.</summary>
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(31);

    /// <summary>Master switch for Store licence verification. False = fully free app, zero Store contact.</summary>
    public const bool StoreVerificationEnabled = false;

    public static bool IsPremiumToken(string? token) =>
        token == MonthlyOfferToken || token == YearlyOfferToken;

    /// <summary>Maximum number of ENABLED reminders for free users.</summary>
    public const int FreeReminderLimit = 5;

    private readonly SettingsService _settings;
    private StoreContext? _store;

    /// <summary>Cached verified state — never goes away when offline.</summary>
    private bool _verified;
    public bool IsDevelopmentPreview { get; private set; }

    /// <summary>
    /// The app is fully free: every feature is unlocked for everyone.
    /// The Store subscription infrastructure below is retained but dormant —
    /// re-enable monetisation by restoring IsDevelopmentPreview || _verified.
    /// </summary>
    public bool IsPremium => true;
    public event Action? Changed;
    private string CachePath => Path.Combine(App.Database.DataFolder, "store-entitlement.dat");

    public LicensingService(SettingsService settings)
    {
        _settings = settings;
        // Old PremiumCached values include development unlocks and are not trusted.
        _settings.PremiumCached = false;
#if DEBUG
        IsDevelopmentPreview = Environment.GetCommandLineArgs().Contains("--premium-preview") ||
            Environment.GetCommandLineArgs().Contains("--unlock-premium");
#endif
        try
        {
            if (App.HasPackageIdentity && File.Exists(CachePath))
            {
                var content = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(CachePath),
                    Encoding.UTF8.GetBytes(CacheEntropy), DataProtectionScope.CurrentUser));
                // Cache format: familyName|utcTicks — valid only while fresh.
                var parts = content.Split('|');
                var fresh = parts.Length == 2 && long.TryParse(parts[1], out var ticks) &&
                    DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) < CacheLifetime;
                _verified = fresh && parts[0] == Windows.ApplicationModel.Package.Current.Id.FamilyName;
            }
        }
        catch { _verified = false; }
    }

    private StoreContext Context()
    {
        _store ??= StoreContext.GetDefault();
        if (App.MainWindowInstance is { } window)
            WinRT.Interop.InitializeWithWindow.Initialize(_store, WinRT.Interop.WindowNative.GetWindowHandle(window));
        return _store;
    }

    private void SetVerified(bool premium)
    {
        _verified = premium;
        if (premium)
        {
            var data = Encoding.UTF8.GetBytes(
                Windows.ApplicationModel.Package.Current.Id.FamilyName + "|" + DateTime.UtcNow.Ticks);
            File.WriteAllBytes(CachePath, ProtectedData.Protect(data,
                Encoding.UTF8.GetBytes(CacheEntropy), DataProtectionScope.CurrentUser));
        }
        else if (File.Exists(CachePath)) File.Delete(CachePath);
        Changed?.Invoke();
    }

    /// <summary>
    /// The app is fully free — no Store contact, ever. Licensing verification
    /// is disabled so the app never prompts for or depends on any account or
    /// login. The dormant implementation below is retained for re-enabling
    /// monetisation later.
    /// </summary>
    public async Task<bool> RefreshAsync()
    {
        if (!StoreVerificationEnabled) return IsPremium;
        if (!App.HasPackageIdentity) return IsPremium;
        try
        {
            var store = Context();
            var license = await store.GetAppLicenseAsync();
            var premium = license.AddOnLicenses.Values
                .Any(l => IsPremiumToken(l.InAppOfferToken) && l.IsActive);

            if (!premium)
            {
                // Defensive second check via the user collection.
                var owned = await store.GetUserCollectionAsync(new[] { "Durable" });
                if (owned.ExtendedError is not null && owned.ExtendedError.HResult < 0)
                    return IsPremium;
                if (owned.ExtendedError is null || owned.ExtendedError.HResult >= 0)
                {
                    premium = owned.Products.Values
                        .Any(p => IsPremiumToken(p.InAppOfferToken) && p.IsInUserCollection);
                }
            }

            SetVerified(premium);
            return IsPremium;
        }
        catch
        {
            return IsPremium; // offline / store unavailable — keep cached state
        }
    }

    /// <summary>Resolve one of the premium subscription add-ons (to get its StoreId and real price).</summary>
    public async Task<StoreProduct?> GetPremiumProductAsync(string offerToken)
    {
        if (!App.HasPackageIdentity) return null;
        try
        {
            var result = await Context().GetAssociatedStoreProductsAsync(new[] { "Durable" });
            if (result.ExtendedError is not null && result.ExtendedError.HResult < 0) return null;
            return result.Products.Values
                .FirstOrDefault(p => p.InAppOfferToken == offerToken);
        }
        catch { return null; }
    }

    public async Task<string> GetPriceTextAsync(string offerToken, string fallback)
    {
        var product = await GetPremiumProductAsync(offerToken);
        return product?.Price?.FormattedPrice ?? fallback;
    }

    /// <summary>Launch the Store purchase UI for one of the Premium subscription add-ons.</summary>
    public async Task<PurchaseOutcome> PurchaseAsync(string offerToken)
    {
        if (!App.HasPackageIdentity)
            return PurchaseOutcome.Unavailable;
        try
        {
            var product = await GetPremiumProductAsync(offerToken);
            if (product is null) return PurchaseOutcome.Unavailable;

            var result = await product.RequestPurchaseAsync();
            var outcome = result.Status switch
            {
                StorePurchaseStatus.Succeeded => PurchaseOutcome.Purchased,
                StorePurchaseStatus.AlreadyPurchased => PurchaseOutcome.AlreadyOwned,
                _ => PurchaseOutcome.Cancelled
            };
            if (outcome is PurchaseOutcome.Purchased or PurchaseOutcome.AlreadyOwned)
            {
                SetVerified(true);
            }
            return outcome;
        }
        catch { return PurchaseOutcome.Unavailable; }
    }

    /// <summary>Re-verify ownership with the Store (used by "Restore purchase").</summary>
    public async Task<PurchaseOutcome> RestoreAsync()
    {
        if (!App.HasPackageIdentity)
            return IsPremium ? PurchaseOutcome.AlreadyOwned : PurchaseOutcome.Unavailable;
        var now = await RefreshAsync();
        if (now) return PurchaseOutcome.AlreadyOwned;
        return PurchaseOutcome.NotFound;
    }

    // ---------- Feature gates ----------

    public bool CanEnableReminder(IEnumerable<Models.Reminder> all, Models.Reminder target)
    {
        if (IsPremium) return true;
        var enabled = all.Count(r => r.IsEnabled && r.Id != target.Id);
        return enabled < FreeReminderLimit;
    }

    /// <summary>Whether an editor section is premium-gated.</summary>
    public bool IsPremiumFeature(PremiumFeature feature) => IsPremium;

    /// <summary>Advance notifications allowed for free users (0 = none).</summary>
    public int MaxAdvanceNotifications => IsPremium ? int.MaxValue : 1;

    /// <summary>Free users can schedule at most this far ahead.</summary>
    public static readonly TimeSpan FreeSchedulingHorizon = TimeSpan.FromHours(48);

    /// <summary>Whether a reminder may be scheduled at the given time.</summary>
    public bool CanScheduleAt(DateTimeOffset when) =>
        IsPremium || when <= DateTimeOffset.Now + FreeSchedulingHorizon;

    /// <summary>Recurring/repeating alarms are Premium-only.</summary>
    public bool CanUseRecurrence => IsPremium;

    public enum PurchaseOutcome { Purchased, AlreadyOwned, Cancelled, NotFound, Unavailable }
}

public enum PremiumFeature
{
    UnlimitedReminders,
    CustomSound,
    TextToSpeech,
    FullScreenNotification,
    PersistentAlarm,
    MultipleAdvanceNotifications,
    MedicationTracking,
    CustomSnoozePerReminder,
    RecurringAlarms,
    ScheduleBeyond48Hours
}
