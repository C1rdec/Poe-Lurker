namespace PoeLurker.Tools.UiRender;

using System.Collections.ObjectModel;
using System.Windows.Media;
using Caliburn.Micro;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Controls;
using PoeLurker.UI.Models;
using Winook;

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

    public bool ToolTipEnabled { get; set; } = true;

    public int ToolTipDelay { get; set; } = 500;

    public bool JoinHideoutEnabled { get; set; } = true;

    public int JoinHideoutVolume { get; set; } = 40;

    public bool AlertEnabled { get; set; } = true;

    public int AlertVolume { get; set; } = 70;

    public bool HasCustomTradeSound { get; set; } = true;

    public bool HasCustomItemSound { get; set; }

    public int ItemAlertVolume { get; set; } = 60;

    public string BusyMessage { get; set; } = "I'm busy right now I'll send you a party invite.";

    public string StillInterestedMessage { get; set; } = "Are you still interested in my {ItemName} listed for {Price}?";

    public string SoldMessage { get; set; } = "I'm sorry, my {ItemName} has already been sold.";

    public string ThankYouMessage { get; set; } = string.Empty;

    public HotkeySampleViewModel BuildViewHotkey { get; set; } = new("Build View", Modifiers.Control, KeyCode.F8);

    public HotkeySampleViewModel MainHotkey { get; set; } = new("Invite & Trade", Modifiers.None, KeyCode.None);

    public ObservableCollection<HotkeySampleViewModel> Hotkeys { get; set; } =
    [
        new("Whisper", Modifiers.None, KeyCode.None),
        new("Busy", Modifiers.None, KeyCode.None),
        new("Dismiss", Modifiers.None, KeyCode.None),
    ];

    public bool HasHotkeys => BuildViewHotkey.HasKeyCode || MainHotkey.HasKeyCode || Hotkeys.Any(h => h.HasKeyCode);

    public bool IncomingTradeEnabled { get; set; } = true;

    public bool OutgoingTradeEnabled { get; set; } = true;

    public double DelayToClose { get; set; } = 120;

    public bool HideoutEnabled { get; set; } = true;

    public bool KingsmarchEnabled { get; set; }

    public bool MapEnabled { get; set; } = true;

    public bool AutoWhisperEnabled { get; set; }

    public HotkeySampleViewModel OpenWikiHotkey { get; set; } = new("Poe Ninja", Modifiers.None, KeyCode.None);

    public HotkeySampleViewModel SearchItemHotkey { get; set; } = new("Item Highlight", Modifiers.Control, KeyCode.D);

    public HotkeySampleViewModel MonsterRemainingHotkey { get; set; } = new("Remaining Monster", Modifiers.Control, KeyCode.R);

    public HotkeySampleViewModel HideoutHotkey { get; set; } = new("Hideout", Modifiers.None, KeyCode.F5);

    public HotkeySampleViewModel KingsmarchHotkey { get; set; } = new("Kingsmarch", Modifiers.None, KeyCode.None);

    public HotkeySampleViewModel PoeTradeHotkey { get; set; } = new("Poe Trade", Modifiers.None, KeyCode.None);

    public Color LifebarColor { get; set; } = Color.FromRgb(0xC1, 0x1B, 0x17);

    public double TradebarScaling { get; set; } = 1.2;

    public bool ClipboardEnabled { get; set; } = true;

    public bool AutoKickEnabled { get; set; }

    public bool ShowReleaseNote { get; set; } = true;

    public bool IgnoreAlreadySold { get; set; }

    public bool SoldDetection { get; set; } = true;

    public bool AlwaysVisible { get; set; }

    public bool DebugEnabled { get; set; }

    public bool CenteredUI { get; set; }

    public bool Pledging { get; set; }

    public bool NotConnected { get; set; } = true;

    public bool ConnectedWithoutPledging { get; set; }

    public bool IsThankYouDifferent { get; set; }

    public string BlessingText { get; set; } = "Blessing";

    public void ResetItemAlertThresholds()
    {
    }

    private static int ToPercent(double value)
    {
        return (int)Math.Round(value * 100);
    }
}

/// <summary>
/// Stand-in for <c>HotkeyViewModel</c> without the keyboard hook.
/// </summary>
public sealed class HotkeySampleViewModel(string name, Modifiers modifier, KeyCode keyCode) : PropertyChangedBase
{
    public string NameValue => name;

    public Modifiers Modifier { get; set; } = modifier;

    public KeyCode KeyCode { get; set; } = keyCode;

    public bool HasModifier => Modifier != Modifiers.None;

    public bool HasKeyCode => KeyCode != KeyCode.None;

    public bool NotDefined => !HasKeyCode;

    public void SetKeyCode()
    {
    }

    public void Remove()
    {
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

    public bool PlayerHideoutAlertEnabled { get; set; }

    public bool IsPlannerSettingsOpen { get; set; }

    public bool IsSkillTreeOpen { get; set; }

    public List<SkillTreeInformation> SkillTreeInformation => BuildDetails.SkillTrees;

    public SkillTreeInformation SelectedSkillTreeInformation { get; set; }

    public void TogglePin()
    {
    }

    public void TogglePlayerHideoutAlert()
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

    public string AdditionalFilter => string.Empty;

    public bool HasAdditionalFilter => false;

    public bool AdditionalFilterEditorOpen { get; set; }

    public bool MainFilterViewVisible => true;

    public string AdditionalFilterDraft { get; set; } = string.Empty;

    public ICompletionProvider CompletionProvider { get; } = new ItemFilterCompletionProvider();

    public bool CanSaveFilter => false;

    public bool ShowApplyButton => false;

    public bool ShowSupportCard { get; set; } = true;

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
