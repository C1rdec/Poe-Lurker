namespace PoeLurker.Tools.UiRender;

using Caliburn.Micro;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Models;

/// <summary>
/// Lightweight stand-in view models so views can render without game, network or settings services.
/// </summary>
public static class SampleViewModels
{
    public static object Create(string viewName, string tab)
    {
        return viewName switch
        {
            "SettingsView" => new SettingsSampleViewModel(ParseSettingsTab(tab)),
            _ => null,
        };
    }

    public static string DefaultTab(string viewName)
    {
        return viewName == "SettingsView" ? nameof(SettingsTab.ItemAlerts) : null;
    }

    private static SettingsTab ParseSettingsTab(string tab)
    {
        if (string.IsNullOrEmpty(tab))
        {
            return SettingsTab.ItemAlerts;
        }

        return Enum.TryParse<SettingsTab>(tab.Replace(" ", string.Empty), true, out var value) ? value : SettingsTab.ItemAlerts;
    }
}

/// <summary>
/// Stand-in for <c>SettingsViewModel</c> exposing the members the Settings view binds to.
/// </summary>
public sealed class SettingsSampleViewModel : PropertyChangedBase
{
    public SettingsSampleViewModel(SettingsTab selectedTab)
    {
        SelectedTab = selectedTab;
        ItemAlertResistanceThreshold = ToPercent(ItemScoreOptions.DefaultResistanceThreshold);
        ItemAlertLifeThreshold = ToPercent(ItemScoreOptions.DefaultLifeThreshold);
    }

    public string DisplayName => "Settings";

    public string Version => "UiRender";

    public SettingsTab SelectedTab { get; set; }

    public bool UpToDate { get; set; } = true;

    public bool NeedsUpdate { get; set; }

    public bool Modified { get; set; }

    public bool NotPledging { get; set; } = true;

    public bool ItemAlertEnabled { get; set; } = true;

    public bool IsItemAlertDisabled => !ItemAlertEnabled;

    public int ItemAlertResistanceThreshold { get; set; }

    public int ItemAlertLifeThreshold { get; set; }

    public bool CanResetItemAlertThresholds => false;

    public void ResetItemAlertThresholds()
    {
    }

    private static int ToPercent(double value)
    {
        return (int)Math.Round(value * 100);
    }
}
