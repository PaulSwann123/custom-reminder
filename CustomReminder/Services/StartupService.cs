using Microsoft.Win32;

namespace CustomReminder.Services;

/// <summary>
/// Automatic Windows startup. Unpackaged: HKCU Run key. Packaged (MSIX):
/// the StartupTask declared in Package.appxmanifest; this class queries its
/// state so the settings toggle reflects reality.
/// </summary>
public class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CustomReminder";

    public async Task<bool> IsEnabledAsync()
    {
        if (App.HasPackageIdentity)
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync("CustomReminderStartup");
            return task.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) is string;
    }

    public async Task SetEnabledAsync(bool enabled)
    {
        if (App.HasPackageIdentity)
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync("CustomReminderStartup");
            if (enabled)
            {
                var state = await task.RequestEnableAsync();
                if (state is not (Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy))
                    throw new InvalidOperationException("Windows has disabled startup. Enable Custom Reminder in Windows Settings > Apps > Startup.");
            }
            else task.Disable();
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (enabled) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --background");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
