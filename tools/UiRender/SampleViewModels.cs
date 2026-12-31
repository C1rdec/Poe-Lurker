namespace PoeLurker.Tools.UiRender;

using System.Collections.ObjectModel;
using System.Windows.Media;
using Caliburn.Micro;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Controls;
using PoeLurker.UI.Models;
using PoeLurker.UI.ViewModels;
using Winook;

/// <summary>
/// Lightweight stand-in view models so views can render without game, network or settings services.
/// </summary>
public static class SampleViewModels
{
    public static object Create(string viewName, string tab, string sample = null)
    {
        return viewName switch
        {
            "ShellView" => new { NeedUpdate = false },
            "SettingsView" => new SettingsSampleViewModel(ParseSettingsTab(tab))
            {
                IncomingTradeEnabled = sample == "incoming-trade-enabled",
                ItemAlertEnabled = sample != "item-alert-disabled",
                AffixLensEnabled = sample is "affix-lens-enabled" or "streamer-mode",
                AffixLensStreamerMode = sample == "streamer-mode",
                CanResetItemInspectorPosition = sample == "streamer-mode",
                HideoutEnabled = sample != "overlays-disabled",
                BuildViewEnabled = sample != "overlays-disabled",
            },
            "BuildView" => new BuildSampleViewModel(sample),
            "BuildSelectorView" => new BuildSelectorSampleViewModel { IsImportPanelVisible = true },
            "PlayerView" => new PlayerSampleViewModel(),
            "LifeBulbView" => new LifeBulbSampleViewModel(),
            "ItemInspectionView" or "ItemInspectionStreamView" => new ItemInspectionSampleViewModel(sample),
            "FactionWarView" => new FactionWarSampleViewModel(sample),
            "FactionWarMapView" => CreateFactionWarMapSample(sample),
            "CurrencyPricesView" => new CurrencyPricesSampleViewModel(sample),
            "ManaBulbView" => new ManaBulbSampleViewModel(),
            "BuildDetailsView" => new BuildDetailsSampleViewModel
            {
                IsImportedGuide = sample == "maxroll",
                GuideSource = sample == "maxroll" ? "Maxroll" : "Mobalytics",
                AdditionalFilterEditorOpen = sample is not ("neversink-card" or "custom-affixes" or "hide-exalted-orbs"),
                CustomFilterEditorOpen = sample is "custom-filter" or "advanced-empty",
                WaystoneIconEditorOpen = sample == "custom-affixes",
                SelectedBaseFilter = sample == "hide-exalted-orbs" ? "4 - Very Strict" : "1 - Regular",
                AdditionalFilterDraft = sample is "advanced-empty" or "advanced-no-custom" ? "" : "Show\n    BaseType == \"Arcane Raiment\"\n    SetFontSize 45\n    SetBorderColor 255 105 247",
                HighlightValuableItems = sample is "valuable-items-on" or "valuable-items-custom-sound" or "advanced-empty",
                HasCustomNinjaSound = sample == "valuable-items-custom-sound",
                HideLowValueUniques = sample == "unique-filter-on",
                FilterTablets = sample == "tablet-filter-on",
                HighlightWeapon = sample is "weapon-element" or "weapon-element-menu" or "weapon-element-hidden",
                SelectedWeaponClass = sample is "weapon-element" or "weapon-element-menu" ? "Wands & Staves" : "Daggers",
                SelectedWeaponElement = sample == "weapon-element" ? "Chaos" : "Any element",
            },
            "WaystoneView" => new WaystoneSampleViewModel(),
            _ => null,
        };
    }

    private sealed class ItemInspectionSampleViewModel(string sample)
    {
        public ItemInspectionSampleViewModel Inspection => this;
        public bool HasItem => sample is not ("empty" or "streamer-empty" or "streamer-empty-session" or "connecting-session");
        public bool HasSession => sample is "shared-session" or "streamer-connected" or "streamer-empty-session"
            or "connecting-session" or "reconnecting-session" or "join-code-copied";
        public bool ShowSessionMenu => true;
        public bool CanJoinSession => sample != "creating-session";
        public bool ShowShareSession => sample is "overlay-patron" or "streamer-empty" or "streamer-patron" or "creating-session";
        public bool CanShareSession => ShowShareSession && sample != "creating-session";
        public bool IsSessionConnecting => sample is "connecting-session" or "reconnecting-session";
        public bool ShowSessionProgress => IsSessionConnecting || sample == "creating-session";
        public string SessionStatus => sample switch
        {
            "shared-session" or "streamer-connected" or "streamer-empty-session" or "join-code-copied" => "Session connected",
            "connecting-session" => "Connecting…",
            "reconnecting-session" => "Reconnecting…",
            "creating-session" => "Creating session…",
            _ => null,
        };
        public string SessionFeedback => sample is "connecting-session" or "join-code-copied" ? "Join code copied" : null;
        public string ItemName { get; set; } = sample switch
        {
            "hybrid" => $"Blood Crown{Environment.NewLine}Feathered Tiara",
            "stream-resize" => $"Hypnotic Cowl{Environment.NewLine}Velvet Cap",
            _ => "Heavy Giant Maul of Raging",
        };
        public Rarity Rarity => sample is "hybrid" or "stream-resize" ? Rarity.Rare : Rarity.Magique;
        public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(Affixes);

        private IReadOnlyList<ItemInspectionAffix> Affixes => sample switch
        {
            "empty" or "streamer-empty" or "streamer-empty-session" or "connecting-session" => [],
            "overflow" => Enumerable.Range(0, 20).Select(index => new ItemInspectionAffix(
                "Gain 17% of Damage as Extra Lightning Damage against Shocked Enemies", index == 0 ? "Prefix" : "", "T3")).ToArray(),
            "stream-resize" =>
            [
                new("28(27–32)% increased Evasion Rating", "Prefix", "T3", ModifierIndex: 1),
                new("+26(26–32) to maximum Life", ModifierIndex: 1),
                new("+25(20–29) to maximum Life", Tier: "T9"),
                new("+128(117–146) to Evasion Rating", Tier: "T3"),
                new("15% reduced Attribute Requirements", "Suffix", "T5"),
                new("+23(21–24) to Dexterity", Tier: "T4"),
                new("+27(26–30)% to Cold Resistance", Tier: "T4"),
            ],
            "hybrid" =>
            [
                new("54(43–55)% increased Energy Shield", "Prefix", "T5"),
                new("40(39–42)% increased Energy Shield", Tier: "T1", ModifierIndex: 1),
                new("+47(42–49) to maximum Life", ModifierIndex: 1),
                new("+22(20–29) to maximum Life", Tier: "T9"),
                new("+42(41–45)% to Cold Resistance", "Suffix", "T1"),
                new("20.4(18.1–23) Life Regeneration per second", Tier: "T1"),
                new("+24(24–27)% to Chaos Resistance", Tier: "T1"),
            ],
            _ =>
            [
                new("42(40–49)% increased Physical Damage", "Prefix", "T8"),
                new("Adds 12 to 26 Fire Damage", Tier: "T5"),
                new("+11(8–12) to Maximum Rage", "Suffix", "T2"),
                new("10% increased Attack Speed", Tier: "T4", IsNew: sample == "new-affix"),
            ],
        };
    }

    private sealed class CurrencyPricesSampleViewModel(string sample) : PropertyChangedBase
    {
        public string LeagueName => "Conquerors of Wraeclast";
        public bool HasMarketPage => true;
        public bool Failed => sample == "failed";
        public string Status => sample switch
        {
            "loading" => "Loading currency prices…",
            "failed" => "Could not load currency prices.",
            _ => null,
        };

        public IReadOnlyList<CurrencyPriceRow> Rows => Status != null ? [] :
        [
            new(new("Fracturing Orb", "Fracturing", "152.8", "Chaos", new("Divine Orb", [2.14, 8.87, 6.38, 6.71, 18.76, 69.02, 59.82], 59.82))),
            new(new("Divine Orb", "Divine", "38.1", "Chaos", new("Chaos Orb", [0, 1, 4, 3, 6, 6, 7.9], 7.9))),
            new(new("Perfect Jeweller's Orb", "PerfectJeweller", "5.3", "Chaos", new("Chaos Orb", [-9, -8, -23, -21, -30, -53, -59], -59))),
            new(new("Chaos Orb", "Chaos", "10", "Exalted", new("Divine Orb", [0, -1, -4, -3, -5, -6, -7.3], -7.3))),
            new(new("Orb of Annulment", "Annulment", "6.2", "Exalted", new("Divine Orb", [7.74, 14.29, 1.02, 1.39, 2.9, 12.37, 26.05], 26.05))),
            new(new("Orb of Chance", "Chance", "4.8", "Exalted", new("Exalted Orb", [0, 2, 1.4, 3.5, 2.9, 3, 5.6], 5.6))),
            new(new("Orb of Alchemy", "Alchemy", "<0.1", "Exalted", null)),
        ];

        public void RetryPrices() { }
        public void OpenMarketPage() { }
    }

    // Child content (cal:View.Model) is located by name; map FooSampleViewModel to PoeLurker.UI.Views.FooView.
    public static void RegisterViewLocation()
    {
        // No bootstrapper: let ViewLocator fall back to creating views with their parameterless constructor.
        AssemblySource.Instance.Add(typeof(PoeLurker.UI.App).Assembly);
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
        return viewName == "SettingsView" ? nameof(SettingsTab.AffixLens) : null;
    }

    private static FactionWarMapViewModel CreateFactionWarMapSample(string sample)
    {
        var captured = new DateTimeOffset(2026, 12, 25, 21, 52, 49, TimeSpan.Zero);
        FactionWarCastle[] castles =
        [
            new(4, -22, 2, "Ezomyte", null, [5, 18], false),
            new(5, -20, 5, "Ezomyte", null, [23, 28], false),
            new(18, -16, 10, "Ezomyte", null, [28, 31], false),
            new(23, -11, 3, "Karui", null, [59, 95], false),
            new(28, -15, 15, "Ezomyte", null, [31, 46], false),
            new(31, -7, 19, "Ezomyte", null, [46, 56], false),
            new(46, -2, 21, "Ezomyte", null, [56], false),
            new(56, 0, 17, "Ezomyte", null, [71], false),
            new(59, -8, 5, "Karui", null, [63, 64, 95], false),
            new(62, -6, 3, "Karui", null, [95, 98], false),
            new(63, -9, 4, "Karui", null, [62, 95], false),
            new(64, -9, 6, "Karui", null, [59, 95], false),
            new(71, 7, 15, "Maraketh", null, [75, 82], false),
            new(75, 11, 19, "Maraketh", null, [82], false),
            new(82, 16, 13, "Maraketh", null, [83, 87], false),
            new(83, 21, 4, "Maraketh", null, [87], false),
            new(87, 13, 7, "Maraketh", null, [90], false),
            new(90, 6, 1, "Maraketh", null, [], false),
            new(92, -5, 0, "Karui", null, [98], false),
            new(95, -9, 3, "Karui", "Becoul#8922", [23, 59, 62, 63, 64, 98], true),
            new(98, -8, 1, "Karui", null, [92, 95], false),
        ];
        if (sample == "destroyed-castle")
        {
            castles = [new(43, -1, 10, "Maraketh", null, [56, 71], false), .. castles];
        }
        return new FactionWarMapViewModel(new FactionWarStandings(7, 6, 8)
        {
            Castles = sample == "no-positions" ? [] : castles.Select((castle, position) => castle with
            {
                IsDestroyed = castle.Index == 43,
                Account = castle.Index == 43 ? null : castle.Account ?? $"SamplePlayer{castle.Index}#0123",
                CapturedAt = captured.AddMinutes(-7 * position),
                PreviousFaction = castle.Index != 43 && position % 3 != 1
                    ? (castle.Faction == "Karui" ? "Maraketh" : "Karui") : null,
            }).ToArray(),
            UpdatedAt = captured,
            WeaponReadyAt = new DateTimeOffset(2026, 12, 26, 19, 0, 0, TimeSpan.Zero),
        }, new FactionWarSampleClock(captured));
    }

    private sealed class FactionWarSampleClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static SettingsTab ParseSettingsTab(string tab)
    {
        if (string.IsNullOrEmpty(tab))
        {
            return SettingsTab.AffixLens;
        }

        return Enum.TryParse<SettingsTab>(tab.Replace(" ", string.Empty), true, out var value) ? value : SettingsTab.AffixLens;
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

    public bool NeedsUpdate { get; set; }

    public bool Modified { get; set; }

    public bool NotPledging { get; set; } = true;

    public bool ItemAlertEnabled { get; set; } = true;

    public bool AffixLensEnabled { get; set; }
    public bool AffixLensStreamerMode { get; set; }
    public HotkeySampleViewModel ItemInspectorHotkey { get; set; } = new("Toggle Item Inspector", Modifiers.None, KeyCode.None);

    public bool CanResetItemInspectorPosition { get; set; }

    public void ResetItemInspectorPosition()
    {
    }

    public int ItemAlertResistanceThreshold { get; set; }

    public int ItemAlertLifeThreshold { get; set; }

    public bool CanResetItemAlertThresholds => false;

    public bool JoinHideoutEnabled { get; set; } = true;

    public int JoinHideoutVolume { get; set; } = 40;

    public bool HasCustomItemSound { get; set; }

    public int ItemAlertVolume { get; set; } = 60;

    public HotkeySampleViewModel BuildViewHotkey { get; set; } = new("Build View", Modifiers.Control, KeyCode.F8);

    public bool HasHotkeys => BuildViewHotkey.HasKeyCode || HideoutHotkey.HasKeyCode || KingsmarchHotkey.HasKeyCode;

    public bool HideoutEnabled { get; set; } = true;

    public bool BuildViewEnabled { get; set; } = true;

    public bool KingsmarchEnabled { get; set; }

    public HotkeySampleViewModel HideoutHotkey { get; set; } = new("Hideout", Modifiers.None, KeyCode.F5);

    public HotkeySampleViewModel KingsmarchHotkey { get; set; } = new("Kingsmarch", Modifiers.None, KeyCode.None);

    public bool DivineRatioEnabled { get; set; } = true;
    public bool IncomingTradeEnabled { get; set; }
    public bool OutgoingTradeEnabled { get; set; }
    public bool AutoWhisperEnabled { get; set; } = new Settings().AutoWhisperEnabled;
    public string TradeTestStatus => "Check the incoming trade bar for the test whisper to ExampleCharacter.";

    public string BusyMessage { get; set; } = new Settings().BusyMessage;
    public string StillInterestedMessage { get; set; } = new Settings().StillInterestedMessage;
    public string SoldMessage { get; set; } = new Settings().SoldMessage;
    public string ThankYouMessage { get; set; } = new Settings().ThankYouMessage;

    public void TestTradeBar()
    {
    }

    public bool FactionWarEnabled { get; set; } = true;
    public bool ShowBulbOverlaysInAllAreas { get; set; }

    public Color LifebarColor { get; set; } = Color.FromRgb(0xC1, 0x1B, 0x17);

    public double TradebarScaling { get; set; } = 1;

    public bool ShowReleaseNote { get; set; } = true;

    public bool AlwaysVisible { get; set; }

    public bool DebugEnabled { get; set; }

    public bool CenteredUI { get; set; }

    public string ItemCatalogStatus => "Catalog version 1.0.1";

    public void RefreshItemCatalog()
    {
    }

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
    public BuildSampleViewModel(string sample = null)
    {
        BuildDetails.HasBuild = sample is not ("no-build" or "no-build-hidden-tip" or "no-build-advanced" or "no-build-attribute-picker" or "no-build-attributes-selected");
        if (sample is "no-build-advanced" or "no-build-attribute-picker" or "no-build-attributes-selected")
        {
            BuildDetails.AdditionalFilterEditorOpen = true;
            BuildDetails.HighlightWeapon = true;
            BuildDetails.HasCustomAttributes = sample == "no-build-attributes-selected";
            BuildDetails.IsAttributePickerOpen = sample == "no-build-attribute-picker";
            BuildDetails.HighlightBuildAttributeDraft = BuildDetails.HasCustomAttributes;
            BuildDetails.BuildAttributeClass = BuildDetails.HasCustomAttributes ? "STR + DEX" : string.Empty;
            BuildDetails.HasHybridAttributeClass = BuildDetails.HasCustomAttributes;
            BuildDetails.PrimaryAttributeColor = Color.FromRgb(228, 102, 98);
        }

        if (sample == "build-attribute-picker")
        {
            BuildDetails.AdditionalFilterEditorOpen = true;
            BuildDetails.HasCustomAttributes = true;
            BuildDetails.IsAttributePickerOpen = true;
            BuildDetails.BuildAttributeClass = "STR + DEX";
            BuildDetails.PrimaryAttributeColor = Color.FromRgb(228, 102, 98);
        }

        if (sample == "no-build-hidden-tip")
        {
            BuildDetails.ShowBuildPlannerGuide = false;
            BuildDetails.ShowSupportCard = false;
        }
        if (sample is "mobalytics" or "mobalytics-advanced" or "mobalytics-armour-off" or "mobalytics-armour-off-summary"
            or "mobalytics-updating" or "mobalytics-update-failed" or "mobalytics-current-patch" or "mobalytics-version-warning")
        {
            BuildDetails.IsImportedGuide = true;
            var guideVersion = sample == "mobalytics-current-patch" ? "1.0" : "0.5.5";
            BuildDetails.ShowGuideUpdate = PoeGameVersion.IsNewerRelease("1.0.1.1", guideVersion);
            BuildDetails.HasGuideVersionWarning = sample is "mobalytics" or "mobalytics-version-warning";
            BuildDetails.CanCancelGuideRefresh = sample == "mobalytics-updating";
            BuildDetails.GuideStatus = sample switch
            {
                "mobalytics-updating" => "Checking for updates…",
                "mobalytics-update-failed" => "Could not update build. The source is unavailable.",
                "mobalytics" or "mobalytics-version-warning" => "Latest guide targets an older game version.",
                _ => "No update check yet.",
            };
            BuildDetails.GuideNotice = sample switch
            {
                "mobalytics-update-failed" => "Could not update build.",
                "mobalytics-version-warning" => $"Latest guide is for PoE {guideVersion}. Current patch is 1.0.1.",
                _ => null,
            };

            BuildDetails.AdditionalFilterEditorOpen = sample is "mobalytics-advanced" or "mobalytics-armour-off";
            BuildDetails.HighlightWeapon = BuildDetails.AdditionalFilterEditorOpen;
            BuildDetails.HighlightBuildAttributeDraft = sample is not ("mobalytics-armour-off" or "mobalytics-armour-off-summary");
            BuildDetails.BuildAttributeClass = "STR";
            BuildDetails.HasHybridAttributeClass = false;
            BuildDetails.SelectedWeaponClass = "Two Hand Swords";
            BuildDetails.SkillTrees.Clear();
            BuildDetails.SkillTrees.Add(new SkillTreeInformation { Title = "Lvl 1-23", VariantId = "default-variant" });
            BuildDetails.SkillTrees.Add(new SkillTreeInformation { Title = "Late Endgame", VariantId = "endgame" });
            BuildDetails.SelectedSkillTree = BuildDetails.SkillTrees[1];
        }
        IsBuildSelectorVisible = sample is "selector" or "selector-empty" or "selector-import" or "selector-delete" or "selector-tooltip";
        if (sample == "planner-settings")
        {
            IsPlannerSettingsOpen = true;
            BuildDetails.IncludeInventorySlots = false;
        }
        BuildSelector.IsImportPanelVisible = sample == "selector-import";
        if (sample == "selector-empty")
        {
            BuildSelector.Builds.Clear();
        }
    }

    public double ContentScale { get; set; } = 1;

    public bool IsOpen { get; set; } = true;

    public PlayerSampleViewModel ActivePlayer { get; } = new();

    public BuildDetailsSampleViewModel BuildDetails { get; } = new();
    public BuildSelectorSampleViewModel BuildSelector { get; } = new();

    public object ActiveBuildContent => IsBuildSelectorVisible ? BuildSelector : BuildDetails;

    public bool IsBuildSelectorVisible { get; }

    public bool HasNoBuilds => BuildSelector.Builds.Count == 0;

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

    public void OpenApplicationSettings()
    {
        IsPlannerSettingsOpen = false;
        NotifyOfPropertyChange(nameof(IsPlannerSettingsOpen));
    }

    public void TogglePlayerHideoutAlert()
    {
    }

    public void ShowBuildDetails()
    {
    }
}

public sealed class BuildSelectorSampleViewModel : PropertyChangedBase
{
    public ObservableCollection<BuildConfigurationViewModel> Builds { get; } =
    [
        new(new PathOfBuildingService().CreateImportedBuild(new ImportedGuide
        {
            Name = "[1.0] Raxx's Spark Comet Stormweaver", ClassName = "Sorceress", Ascendancy = "Stormweaver",
        }, "sample.json")),
        new(new PathOfBuildingService().CreateImportedBuild(new ImportedGuide
        {
            Source = "Maxroll", Name = "[1.0] ZIGGYD's Behemoth - Armour Stacker", ClassName = "Warrior", Ascendancy = "Titan",
        }, "sample2.json")),
        new(new Build { Name = "Master", Class = "Mercenary", Ascendancy = "Witchhunter", IsPoe2 = true }),
        new(new Build { Name = "Perma Eclipse", Class = "Monk", Ascendancy = "Acolyte of Chayula", IsPoe2 = true }) { Selected = true },
        new(new Build { Name = "Living-Balls", Class = "Sorceress", Ascendancy = "Stormweaver", IsPoe2 = true }),
    ];

    public string SearchText { get; set; } = string.Empty;
    public bool IsSearching => false;
    public bool IsNoBuildSelected => false;
    public bool ShowSkeleton => false;
    public bool ShowNoSearchResults => false;
    public bool CanShowGuideImport => true;
    public bool IsImportPanelVisible { get; set; }
    public void ToggleImportPanel() { }
    public string ImportUrl { get; set; } = string.Empty;
    public string ImportStatus => string.Empty;
    public bool HasImportStatus => false;
    public bool IsImporting => false;
    public bool CanImportGuide => true;
    public void ImportGuide() { }
    public void CancelImport() { }

    public void SelectNoBuild() { }
    public void Select(BuildConfigurationViewModel build) { }
    public void Remove(BuildConfigurationViewModel build) { }
}

/// <summary>
/// Stand-in for <c>PlayerViewModel</c> with one detected character.
/// </summary>
public sealed class PlayerSampleViewModel : PropertyChangedBase
{
    private static readonly Player Witch = new() { Name = "LurkerWitch", Levels = [92] };

    public string DisplayName => "LurkerWitch (92)";

    public bool HasNoPlayer => false;

    public ObservableCollection<PlayerViewModel.PlayerChoice> Players { get; } =
    [
        new(Witch, new Build { Ascendancy = "Infernalist", IsPoe2 = true }),
        new(new Player { Name = "LurkerRanger", Levels = [78] }, new Build { Ascendancy = "Deadeye", IsPoe2 = true }),
        new(new Player { Name = "UndetectedCharacter" }),
        new(new Player { Name = "LurkerWarrior", Levels = [45] }),
        new(new Player { Name = "LurkerMonk", Levels = [16] }),
    ];

    public Player SelectedPlayer { get; set; } = Witch;

    public bool SelectionVisible { get; set; }

    public bool HasMorePlayers => true;
    public void LoadMore() { }
}

public sealed class LifeBulbSampleViewModel : PropertyChangedBase
{
    public string DivineRatio { get; set; } = "125";

    public string LifeForeground => "White";

    public IEnumerable<float?> DivineTrendSamples { get; } = [0, -1, 1, 2, 1, 3];

    public bool DebugEnabled => false;

    public void OpenCurrencyPrices() { }

    public void OpenDivineRatioSettings()
    {
    }
}

public sealed class ManaBulbSampleViewModel : PropertyChangedBase
{
    public bool HasAction => false;
    public bool DebugEnabled => false;
    public object ActionView { get; set; }
}

public sealed class FactionWarSampleViewModel : PropertyChangedBase
{
    public FactionWarSampleViewModel(string sample)
    {
        if (sample == "no-weapon")
        {
            return;
        }

        Standings = Standings with
        {
            WeaponCastleFaction = sample switch
            {
                "ezomyte" => "Ezomyte",
                "maraketh" => "Maraketh",
                _ => "Karui",
            },
        };
        WeaponCountdown = sample == "weapon-live" ? "37:52" : "23h 37m";
        WeaponHolderName = "Becoul";
    }

    public FactionWarStandings Standings { get; } = new(34, 35, 31);

    public string WeaponCountdown { get; set; }

    public string WeaponHolderName { get; set; }

    public bool HasWeaponCountdown => WeaponCountdown != null;

    public bool MapOpened { get; private set; }

    public void OpenFactionWarMap() => MapOpened = true;

    public System.Windows.GridLength EzomyteWidth => new(Standings.Ezomyte, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength MarakethWidth => new(Standings.Maraketh, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength KaruiWidth => new(Standings.Karui, System.Windows.GridUnitType.Star);
}

/// <summary>
/// Stand-in for <c>BuildDetailsViewModel</c> without item filter, settings or sound services.
/// </summary>
public sealed class BuildDetailsSampleViewModel : PropertyChangedBase
{
    public BuildDetailsSampleViewModel()
    {
        WaystoneIcons = new WaystoneIconsViewModel(
            new Player
            {
                WaystoneIcons = new() { ["ailment-stun-threshold"] = "shield", ["additional-projectiles"] = "target" },
            },
            () => { });
        SkillTrees =
        [
            new SkillTreeInformation { Index = 0, Title = "Act 1-5 Leveling", RequiredLevel = 30 },
            new SkillTreeInformation { Index = 1, Title = "Maps", RequiredLevel = 90 },
        ];
        SelectedSkillTree = SkillTrees[1];
    }

    public string BuildName => IsImportedGuide ? "Cyclone / Charged Slash" : "Righteous Fire Inquisitor";

    public bool HasBuildName => true;

    public bool HasNoBuildName => false;

    public string DisplayName => $"{ClassName} ({Ascendancy})";

    public Build Build { get; } = new() { Class = "Templar", Ascendancy = "Inquisitor" };

    public string ClassName => Build.Class;

    public string Ascendancy => Build.Ascendancy;

    public bool HasUnknownAscendancy => false;

    public List<SkillTreeInformation> SkillTrees { get; }

    public bool HasMultipleSkillTrees => true;

    public SkillTreeInformation SelectedSkillTree { get; set; }

    public bool IsDefaultSkillTreeSelected => true;

    public bool HasBuild { get; set; } = true;
    public bool IsImportedGuide { get; set; }
    public string GuideSource { get; set; } = "Mobalytics";
    public bool CanSelectConfiguration => IsImportedGuide || IncludePassives;
    public bool ShowGuideUpdate { get; set; }
    public bool CanRefreshGuide => ShowGuideUpdate && !CanCancelGuideRefresh;
    public bool CanCancelGuideRefresh { get; set; }
    public bool HasGuideVersionWarning { get; set; }
    public string GuideStatus { get; set; }
    public string GuideNotice { get; set; }
    public bool HasGuideNotice => !string.IsNullOrEmpty(GuideNotice);
    public void OpenGuide() { }
    public void RefreshGuide() { }
    public void CancelGuideRefresh() { }

    public string[] WeaponClasses { get; } = ["None", "Bows", "Claws", "Crossbows", "Daggers", "Fishing Rods", "Flails", "One Hand Axes", "One Hand Maces", "One Hand Swords", "Quarterstaves", "Sceptres", "Spears", "Talismans", "Traps", "Two Hand Axes", "Two Hand Maces", "Two Hand Swords", "Wands & Staves"];

    public IEnumerable<string> MatchingWeaponClasses =>
        WeaponClasses.Where(itemClass => itemClass.Contains(WeaponSearchText.Trim(), StringComparison.OrdinalIgnoreCase));

    private string _weaponSearchText = string.Empty;

    public string WeaponSearchText
    {
        get => _weaponSearchText;
        set
        {
            if (Set(ref _weaponSearchText, value ?? string.Empty))
            {
                NotifyOfPropertyChange(nameof(MatchingWeaponClasses));
                NotifyOfPropertyChange(nameof(SelectedWeaponClass));
            }
        }
    }

    public void ClearWeaponSearch() => WeaponSearchText = string.Empty;

    private string _selectedWeaponClass = "Daggers";

    public string SelectedWeaponClass
    {
        get => _selectedWeaponClass;
        set
        {
            if (value != null)
            {
                Set(ref _selectedWeaponClass, value);
            }
        }
    }

    public bool HighlightWeapon { get; set; }
    public string[] WeaponElements { get; } = ["Any element", "Fire", "Cold", "Lightning", "Chaos"];
    public bool ShowWeaponElementPicker => HighlightWeapon && SelectedWeaponClass == "Wands & Staves";
    public string SelectedWeaponElement { get; set; } = "Any element";

    public bool HighlightValuableItems { get; set; }
    public bool HasCustomNinjaSound { get; set; }
    public bool ShowNinjaCustomSound => HighlightValuableItems;
    public string NinjaEconomyStatus => "Conquerors of Wraeclast";
    public string NinjaEconomyUpdatedAgo => "5 minutes ago";
    public void LoadNinjaEconomyStatus()
    {
        NotifyOfPropertyChange(nameof(NinjaEconomyStatus));
        NotifyOfPropertyChange(nameof(NinjaEconomyUpdatedAgo));
    }

    public bool IncludeInventorySlots { get; set; } = true;

    public bool IncludePassives { get; set; } = true;

    public bool IncludeSkills { get; set; } = true;

    public bool HasPlannerSyncExclusions => false;

    public string FilterStatus => "";
    public string[] BaseFilters => ["0 - Soft", "1 - Regular", "2 - Semi-Strict", "3 - Strict", "4 - Very Strict", "5 - Uber Strict", "6 - Uber Plus Strict"];

    public string SelectedBaseFilter { get; set; } = "1 - Regular";

    public bool ShowHideOverrides => Array.IndexOf(BaseFilters, SelectedBaseFilter) >= 4;

    public bool HideExaltedOrbs { get; set; }

    public bool HideSupportGems { get; set; }

    public string FilterVersion => "v8.17.1";

    public bool IsCheckingFilterUpdate => false;

    public bool CanCheckFilterUpdate => true;

    public string[] FilterStyles => ["Default", "Dark Mode", "Vaal"];

    public bool HasMultipleFilterStyles => FilterStyles.Length > 1;

    public string SelectedFilterStyle { get; set; } = "Default";

    public bool IsDefaultFilterStyleSelected => true;

    public bool ItemFilterEnabled { get; set; } = true;

    public string AdditionalFilter => string.Empty;


    public bool AdditionalFilterEditorOpen { get; set; }

    public bool CustomFilterEditorOpen { get; set; }

    public bool AdvancedFilterOptionsVisible => AdditionalFilterEditorOpen && !CustomFilterEditorOpen;

    public bool MainFilterViewVisible => !AdditionalFilterEditorOpen && !WaystoneIconEditorOpen;

    public string AdditionalFilterDraft { get; set; } = string.Empty;

    public bool HasCustomFilter => !string.IsNullOrWhiteSpace(AdditionalFilterDraft);

    public bool HideLowValueUniques { get; set; }
    public bool FilterTablets { get; set; }

    public int MinimumUniqueExaltedValue { get; set; } = 5;

    private bool _highlightBuildAttributeDraft = true;

    public bool HighlightBuildAttributeDraft
    {
        get => _highlightBuildAttributeDraft;
        set => Set(ref _highlightBuildAttributeDraft, value);
    }

    public string BuildAttributeClass { get; set; } = "INT + DEX";

    public bool HasHybridAttributeClass { get; set; } = true;

    public Color PrimaryAttributeColor { get; set; } = Color.FromRgb(105, 169, 238);

    public Color SecondaryAttributeColor { get; set; } = Color.FromRgb(125, 187, 103);

    public bool HasCustomAttributes { get; set; }
    public string ClearAttributesText => HasBuild ? "Reset" : "Clear";
    public string ClearAttributesToolTip => HasBuild ? "Use the build's inferred attributes" : "Clear the selected attributes";
    public bool IsAttributePickerOpen { get; set; }
    public bool ShowAttributePrompt => string.IsNullOrEmpty(BuildAttributeClass) && !IsAttributePickerOpen;
    public bool ShowArmourControls => !string.IsNullOrEmpty(BuildAttributeClass) && !IsAttributePickerOpen;
    public bool CanOpenAttributePicker => true;
    public bool CanConfirmAttributes => true;

    private static readonly BuildDetailsViewModel.AttributeOption[] SampleAttributeOptions =
    [
        new(null, "None", Colors.Transparent),
        new("Str", "Strength", Color.FromRgb(228, 102, 98)),
        new("Dex", "Dexterity", Color.FromRgb(125, 187, 103)),
        new("Int", "Intelligence", Color.FromRgb(105, 169, 238)),
    ];

    public IReadOnlyList<BuildDetailsViewModel.AttributeOption> DominantAttributeOptions => SampleAttributeOptions;
    public IEnumerable<BuildDetailsViewModel.AttributeOption> SecondaryAttributeOptions => SampleAttributeOptions.Where(option => option != SelectedDominantAttribute);
    public BuildDetailsViewModel.AttributeOption SelectedDominantAttribute { get; set; } = SampleAttributeOptions[1];
    public BuildDetailsViewModel.AttributeOption SelectedSecondaryAttribute { get; set; } = SampleAttributeOptions[2];

    public void OpenAttributePicker() { }
    public void CancelAttributePicker() { }
    public void ConfirmAttributes() { }
    public void ClearAttributes() { }

    public ICompletionProvider CompletionProvider { get; } = new ItemFilterCompletionProvider();


    public bool ShowBuildPlannerGuide { get; set; } = true;

    public bool ShowSupportCard { get; set; } = true;

    public WaystoneIconsViewModel WaystoneIcons { get; }

    public WaystoneTutorialViewModel WaystoneTutorial { get; } = new(0.6, isCompact: true);

    private bool _mapLurkerEnabled = true;

    public bool MapLurkerEnabled
    {
        get => _mapLurkerEnabled;
        set
        {
            if (Set(ref _mapLurkerEnabled, value))
            {
                NotifyOfPropertyChange(nameof(CanOpenWaystoneIconEditor));
            }
        }
    }

    public bool CanOpenWaystoneIconEditor => MapLurkerEnabled && MainFilterViewVisible;

    public bool WaystoneIconEditorOpen { get; set; }

    public void OpenWaystoneIconEditor()
    {
        WaystoneIconEditorOpen = true;
        RefreshEditor();
    }

    public void CloseWaystoneIconEditor()
    {
        WaystoneIconEditorOpen = false;
        RefreshEditor();
    }

    public void DismissSupportCard()
    {
        ShowSupportCard = false;
        NotifyOfPropertyChange(nameof(ShowSupportCard));
    }

    public void DismissBuildPlannerGuide()
    {
        ShowBuildPlannerGuide = false;
        NotifyOfPropertyChange(nameof(ShowBuildPlannerGuide));
    }

    public void CheckFilterUpdate()
    {
    }

    public void OpenAdditionalFilterEditor()
    {
        AdditionalFilterEditorOpen = true;
        RefreshEditor();
    }

    public void ApplyAdditionalFilter() { }

    public void OpenCustomFilterEditor()
    {
        CustomFilterEditorOpen = true;
        RefreshEditor();
    }

    public void CloseAdditionalFilterEditor()
    {
        if (CustomFilterEditorOpen)
        {
            CustomFilterEditorOpen = false;
        }
        else
        {
            AdditionalFilterEditorOpen = false;
        }
        RefreshEditor();
    }

    private void RefreshEditor()
    {
        NotifyOfPropertyChange(nameof(MainFilterViewVisible));
        NotifyOfPropertyChange(nameof(AdditionalFilterEditorOpen));
        NotifyOfPropertyChange(nameof(AdvancedFilterOptionsVisible));
        NotifyOfPropertyChange(nameof(CustomFilterEditorOpen));
        NotifyOfPropertyChange(nameof(WaystoneIconEditorOpen));
        NotifyOfPropertyChange(nameof(CanOpenWaystoneIconEditor));
    }

    public void BackToBuildSelector()
    {
    }
}

public sealed class WaystoneSampleViewModel : PropertyChangedBase
{
    public double ContentScale => 1;
    public bool FireDamage => true;
    public bool TemporalChain => true;
    public bool HasCurse => true;
    public bool Safe => false;
    public bool NoElemental => false;
    public bool ReflectElemental => false;
    public bool ReflectPhysical => false;
    public bool BothReflect => false;
    public bool LightningDamage => false;
    public bool ColdDamage => false;
    public bool ChaosDamage => false;
    public bool ElementalWeakness => false;
    public bool Vulnerability => false;
    public bool Enfeeble => false;
    public bool Critical => false;
    public bool Damage => false;
    public bool CritOrDamage => false;

    public WaystoneOverlayIcon[] CustomIcons { get; } =
    [
        new(WaystoneIcon.Find("shield").Data, "Ailment & Stun Threshold"),
        new(WaystoneIcon.Find("target").Data, "Additional Projectiles"),
    ];
}
