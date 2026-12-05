namespace PoeLurker.Tools.UiRender;

using System.Collections.ObjectModel;
using Caliburn.Micro;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Controls;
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
            "BuildView" => new BuildSampleViewModel(),
            _ => null,
        };
    }

    // Child content (cal:View.Model) is located by name; map FooSampleViewModel to PoeLurker.UI.Views.FooView.
    public static void RegisterViewLocation()
    {
        // No bootstrapper: let ViewLocator fall back to creating views with their parameterless constructor.
        IoC.GetAllInstances = _ => [];
        var locate = ViewLocator.LocateTypeForModelType;
        ViewLocator.LocateTypeForModelType = (modelType, displayLocation, context) =>
        {
            const string Suffix = "SampleViewModel";
            if (modelType.Name.EndsWith(Suffix, StringComparison.Ordinal))
            {
                var viewName = $"PoeLurker.UI.Views.{modelType.Name[..^Suffix.Length]}View";
                var viewType = typeof(PoeLurker.UI.App).Assembly.GetType(viewName);
                if (viewType != null)
                {
                    return viewType;
                }
            }

            return locate(modelType, displayLocation, context);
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

/// <summary>
/// Stand-in for <c>BuildViewModel</c>: the build overlay flyout open on a selected build.
/// </summary>
public sealed class BuildSampleViewModel : PropertyChangedBase
{
    public bool IsOpen { get; set; } = true;

    public PlayerSampleViewModel ActivePlayer { get; } = new();

    public BuildDetailsSampleViewModel BuildDetails { get; } = new();

    public object ActiveBuildContent => BuildDetails;

    public bool IsBuildSelectorVisible => false;

    public bool HasNoBuilds => false;

    public bool HasNoBuildSelected => false;

    public bool IsPinned { get; set; }

    public bool IsPlannerSettingsOpen { get; set; }

    public bool IsSkillTreeOpen { get; set; }

    public List<SkillTreeInformation> SkillTreeInformation => BuildDetails.SkillTrees;

    public SkillTreeInformation SelectedSkillTreeInformation { get; set; }

    public void TogglePin()
    {
    }

    public void ShowBuildDetails()
    {
    }
}

/// <summary>
/// Stand-in for <c>PlayerViewModel</c> with one detected character.
/// </summary>
public sealed class PlayerSampleViewModel : PropertyChangedBase
{
    public string DisplayName => "LurkerWitch (92)";

    public bool HasNoPlayer => false;

    public ObservableCollection<string> Players { get; set; } = ["LurkerWitch"];

    public string SelectedPlayer { get; set; } = "LurkerWitch";

    public bool SelectionVisible { get; set; }
}

/// <summary>
/// Stand-in for <c>BuildDetailsViewModel</c> without item filter, settings or sound services.
/// </summary>
public sealed class BuildDetailsSampleViewModel : PropertyChangedBase
{
    public BuildDetailsSampleViewModel()
    {
        SkillTrees =
        [
            new SkillTreeInformation { Index = 0, Title = "Act 1-5 Leveling", RequiredLevel = 30 },
            new SkillTreeInformation { Index = 1, Title = "Maps", RequiredLevel = 90 },
        ];
        SelectedSkillTree = SkillTrees[1];
    }

    public string BuildName => "Righteous Fire Inquisitor";

    public bool HasBuildName => true;

    public bool HasNoBuildName => false;

    public string DisplayName => $"{ClassName} ({Ascendancy})";

    public string ClassName => "Templar";

    public string Ascendancy => "Inquisitor";

    public bool HasUnknownAscendancy => false;

    public List<SkillTreeInformation> SkillTrees { get; }

    public bool HasMultipleSkillTrees => true;

    public SkillTreeInformation SelectedSkillTree { get; set; }

    public bool IsDefaultSkillTreeSelected => true;

    public bool IncludeInventorySlots { get; set; } = true;

    public bool IncludePassives { get; set; } = true;

    public bool IncludeSkills { get; set; } = true;

    public bool HasPlannerSyncExclusions => false;

    public string[] BaseFilters { get; } = ["0 - Soft", "1 - Regular", "2 - Semi-Strict", "3 - Strict", "4 - Very Strict", "5 - Uber Strict", "6 - Uber Plus Strict"];

    public string SelectedBaseFilter { get; set; } = "1 - Regular";

    public string FilterVersion => "v8.17.1";

    public bool IsCheckingFilterUpdate => false;

    public bool CanCheckFilterUpdate => true;

    public string[] FilterStyles { get; } = ["Default", "Dark Mode", "Vaal"];

    public bool HasMultipleFilterStyles => true;

    public string SelectedFilterStyle { get; set; } = "Default";

    public bool IsDefaultFilterStyleSelected => true;

    public bool ItemFilterEnabled { get; set; } = true;

    public bool ItemAlertEnabled { get; set; } = true;

    public int ItemAlertVolume { get; set; } = 60;

    public string AdditionalFilter => "Show\r\n    BaseType == \"Divine Orb\" \"Mirror of Kalandra\"\r\n    SetFontSize 45";

    public bool HasAdditionalFilter => true;

    public bool AdditionalFilterEditorOpen { get; set; }

    public bool MainFilterViewVisible => true;

    public string AdditionalFilterDraft { get; set; } = string.Empty;

    public ICompletionProvider CompletionProvider { get; } = new ItemFilterCompletionProvider();

    public bool CanSaveFilter => false;

    public bool ShowApplyButton => false;

    public void CheckFilterUpdate()
    {
    }

    public void ApplyToClient()
    {
    }

    public void OpenAdditionalFilterEditor()
    {
    }

    public void AddAdditionalFilter()
    {
    }

    public void BackToBuildSelector()
    {
    }
}
