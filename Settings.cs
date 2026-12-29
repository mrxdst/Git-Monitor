using Microsoft.Win32;
using System;
using System.Text.Json;

namespace Git_Monitor;

/// <summary>
/// User settings, stored in HKEY_CURRENT_USER\Software\Git-Monitor.
/// Missing or invalid values read as their defaults.
/// </summary>
internal sealed class Settings
{
    private const int DefaultUpdateInterval = 60;
    private const int DefaultTimeout = 5 * 60;

    // Task.Delay and CancellationTokenSource take at most int.MaxValue milliseconds
    private const int MaxSeconds = int.MaxValue / 1000;

    public static Settings Default { get; } = new(@"Software\Git-Monitor");

    private readonly RegistryKey Key;

    internal Settings(string registryPath)
    {
        Key = Registry.CurrentUser.CreateSubKey(registryPath);

        // There is no settings UI, so write these out where they can be found and edited
        UpdateInterval = UpdateInterval;
        Timeout = Timeout;
    }

    public string[] RepositoryPaths
    {
        get => Key.GetValue(nameof(RepositoryPaths)) as string[] ?? [];
        set => Key.SetValue(nameof(RepositoryPaths), value, RegistryValueKind.MultiString);
    }

    public TimeSpan UpdateInterval
    {
        get => GetSeconds(nameof(UpdateInterval), DefaultUpdateInterval);
        set => SetSeconds(nameof(UpdateInterval), value);
    }

    public TimeSpan Timeout
    {
        get => GetSeconds(nameof(Timeout), DefaultTimeout);
        set => SetSeconds(nameof(Timeout), value);
    }

    /// <summary>Null if no valid placement has been saved.</summary>
    public WindowPlacementHelper.WindowPlacement? MainWindowPlacement
    {
        get
        {
            if (Key.GetValue(nameof(MainWindowPlacement)) is not string json) return null;
            try
            {
                var placement = JsonSerializer.Deserialize<WindowPlacementHelper.WindowPlacement>(json);
                return placement.length != 0 ? placement : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
        set => Key.SetValue(nameof(MainWindowPlacement), JsonSerializer.Serialize(value), RegistryValueKind.String);
    }

    private TimeSpan GetSeconds(string name, int defaultValue) =>
        TimeSpan.FromSeconds(Key.GetValue(name) is int seconds and > 0 and <= MaxSeconds ? seconds : defaultValue);

    private void SetSeconds(string name, TimeSpan value) =>
        Key.SetValue(name, (int)value.TotalSeconds, RegistryValueKind.DWord);
}
