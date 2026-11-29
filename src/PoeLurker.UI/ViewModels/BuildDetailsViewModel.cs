//-----------------------------------------------------------------------
// <copyright file="BuildDetailsViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Linq;
using System.Threading.Tasks;
using PoeLurker.Core.Models;
using PoeLurker.UI.Controls;
using PoeLurker.UI.Services;

/// <summary>
/// Represents build details.
/// </summary>
public class BuildDetailsViewModel : Caliburn.Micro.PropertyChangedBase
{
    private static readonly string[] KnownAscendancies =
    [
        "Assassin", "Ascendant", "Berserker", "Champion", "Chieftain", "Deadeye", "Elementalist",
        "Gladiator", "Guardian", "Hierophant", "Inquisitor", "Juggernaut", "Necromancer", "Occultist",
        "Pathfinder", "Raider", "Saboteur", "Slayer", "Trickster",
                "Titan", "Warbringer", "Smith of Kitava", "Warden", "Amazon", "Ritualist", "Stormweaver", "Chronomancer",
                "Disciple of Varashta", "Infernalist", "Blood Mage", "Lich", "Abyssal Lich", "Invoker", "Acolyte of Chayula",
                "Witchhunter", "Gemling Legionnaire", "Tactician", "Oracle", "Shaman",
    ];

    private readonly Action _showBuildSelector;
    private readonly Action<bool, bool, bool> _updatePlannerBuild;
    private readonly ItemFilterService _itemFilterService;
    private bool _includeInventorySlots;
    private bool _includePassives;
    private bool _includeSkills;
    private bool _additionalFilterEditorOpen;
    private string _additionalFilterDraft;
    private string _lastAppliedBaseFilter;
    private string _lastAppliedFilterStyle;
    private string _lastAppliedAdditionalFilter;

    public BuildDetailsViewModel(
        Build build,
        Action showBuildSelector,
        Action<bool, bool, bool> updatePlannerBuild,
        ItemFilterService itemFilterService,
        bool includeInventorySlots,
        bool includePassives,
        bool includeSkills)
    {
        Build = build;
        _showBuildSelector = showBuildSelector;
        _updatePlannerBuild = updatePlannerBuild;
        _itemFilterService = itemFilterService;
        _includeInventorySlots = includeInventorySlots;
        _includePassives = includePassives;
        _includeSkills = includeSkills;
        _lastAppliedBaseFilter = _itemFilterService.SelectedBaseFilter;
        _lastAppliedFilterStyle = SelectedFilterStyle;
        _lastAppliedAdditionalFilter = _itemFilterService.AdditionalFilter;
        _ = RefreshFilterVersion();
    }

    public Build Build { get; }

    public string BuildName => Build?.Name;

    public bool HasBuildName => !string.IsNullOrEmpty(BuildName);

    public bool HasNoBuildName => !HasBuildName;

    public string DisplayName => Build == null ? "Select a build" : $"{ClassName} ({Ascendancy})";

    public string ClassName => Build?.Class ?? "Unknown";

    public string Ascendancy => Build?.Ascendancy ?? "Unknown";

    public bool HasUnknownAscendancy => !KnownAscendancies.Contains(Ascendancy);

    public System.Collections.Generic.List<SkillTreeInformation> SkillTrees => Build?.SkillTrees;

    public bool HasMultipleSkillTrees => SkillTrees?.Count > 1;

    public bool IsDefaultSkillTreeSelected => Build?.SelectedSkillTree == Build?.DefaultSkillTree;

    public SkillTreeInformation SelectedSkillTree
    {
        get
        {
            return Build?.SelectedSkillTree;
        }

        set
        {
            if (Build == null || value == null || Build.SelectedSkillTree == value)
            {
                return;
            }

            Build.SelectedSkillTree = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(IsDefaultSkillTreeSelected));
            _updatePlannerBuild?.Invoke(IncludeInventorySlots, IncludePassives, IncludeSkills);
        }
    }

    public bool IncludeInventorySlots
    {
        get
        {
            return _includeInventorySlots;
        }

        set
        {
            if (_includeInventorySlots == value)
            {
                return;
            }

            _includeInventorySlots = value;
            NotifyOfPropertyChange();
            _updatePlannerBuild?.Invoke(IncludeInventorySlots, IncludePassives, IncludeSkills);
        }
    }

    public bool IncludePassives
    {
        get
        {
            return _includePassives;
        }

        set
        {
            if (_includePassives == value)
            {
                return;
            }

            _includePassives = value;
            NotifyOfPropertyChange();
            _updatePlannerBuild?.Invoke(IncludeInventorySlots, IncludePassives, IncludeSkills);
        }
    }

    public bool IncludeSkills
    {
        get
        {
            return _includeSkills;
        }

        set
        {
            if (_includeSkills == value)
            {
                return;
            }

            _includeSkills = value;
            NotifyOfPropertyChange();
            _updatePlannerBuild?.Invoke(IncludeInventorySlots, IncludePassives, IncludeSkills);
        }
    }

    public string[] BaseFilters => _itemFilterService.BaseFilters;

    public string FilterVersion => string.IsNullOrEmpty(_itemFilterService.FilterVersion) ? string.Empty : $"v{_itemFilterService.FilterVersion}";

    private static readonly TimeSpan FilterUpdateCooldown = TimeSpan.FromSeconds(5);
    private bool _isCheckingFilterUpdate;
    private DateTime _lastFilterUpdateCheck = DateTime.MinValue;

    public bool IsCheckingFilterUpdate
    {
        get => _isCheckingFilterUpdate;
        private set
        {
            _isCheckingFilterUpdate = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(CanCheckFilterUpdate));
        }
    }

    public bool CanCheckFilterUpdate => !IsCheckingFilterUpdate;

    public async Task CheckFilterUpdate()
    {
        if (IsCheckingFilterUpdate || DateTime.UtcNow - _lastFilterUpdateCheck < FilterUpdateCooldown)
        {
            return;
        }

        IsCheckingFilterUpdate = true;
        try
        {
            await _itemFilterService.UpdateFilterIfNewerAsync();
            NotifyOfPropertyChange(nameof(FilterVersion));
        }
        finally
        {
            _lastFilterUpdateCheck = DateTime.UtcNow;
            IsCheckingFilterUpdate = false;
        }
    }

    private async Task RefreshFilterVersion()
    {
        await _itemFilterService.RefreshFilterVersionAsync();
        NotifyOfPropertyChange(nameof(FilterVersion));
    }

    public string[] FilterStyles => _itemFilterService.GetAvailableStyles(SelectedBaseFilter);

    public bool HasMultipleFilterStyles => FilterStyles.Length > 1;

    public bool IsDefaultFilterStyleSelected => SelectedFilterStyle == ItemFilterService.DefaultStyle;

    public string SelectedFilterStyle
    {
        get
        {
            var style = _itemFilterService.SelectedFilterStyle;
            return Array.IndexOf(FilterStyles, style) >= 0 ? style : ItemFilterService.DefaultStyle;
        }

        set
        {
            if (value == null || _itemFilterService.SelectedFilterStyle == value)
            {
                return;
            }

            _itemFilterService.SelectedFilterStyle = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(IsDefaultFilterStyleSelected));
            NotifyOfPropertyChange(nameof(CanSaveFilter));
            _ = ApplyFilter();
        }
    }

    public bool ItemFilterEnabled
    {
        get
        {
            return _itemFilterService.ItemFilterEnabled;
        }

        set
        {
            if (_itemFilterService.ItemFilterEnabled == value)
            {
                return;
            }

            _itemFilterService.UpdateItemFilterEnabled(value);
            NotifyOfPropertyChange();
        }
    }

    public string SelectedBaseFilter
    {
        get
        {
            return _itemFilterService.SelectedBaseFilter;
        }

        set
        {
            if (_itemFilterService.SelectedBaseFilter == value)
            {
                return;
            }

            _itemFilterService.SelectedBaseFilter = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(FilterStyles));
            NotifyOfPropertyChange(nameof(HasMultipleFilterStyles));
            NotifyOfPropertyChange(nameof(SelectedFilterStyle));
            NotifyOfPropertyChange(nameof(IsDefaultFilterStyleSelected));
            NotifyOfPropertyChange(nameof(CanSaveFilter));
            _ = ApplyFilter();
        }
    }

    public string AdditionalFilter
    {
        get
        {
            return _itemFilterService.AdditionalFilter;
        }

        set
        {
            if (_itemFilterService.AdditionalFilter == value)
            {
                return;
            }

            _itemFilterService.AdditionalFilter = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(HasAdditionalFilter));
            NotifyOfPropertyChange(nameof(CanSaveFilter));
        }
    }

    public bool HasAdditionalFilter => !string.IsNullOrWhiteSpace(AdditionalFilter);

    public bool AdditionalFilterEditorOpen
    {
        get
        {
            return _additionalFilterEditorOpen;
        }

        set
        {
            if (_additionalFilterEditorOpen == value)
            {
                return;
            }

            _additionalFilterEditorOpen = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(MainFilterViewVisible));
        }
    }

    public ICompletionProvider CompletionProvider { get; } = new ItemFilterCompletionProvider();

    public bool MainFilterViewVisible => !AdditionalFilterEditorOpen;

    public string AdditionalFilterDraft
    {
        get
        {
            return _additionalFilterDraft;
        }

        set
        {
            if (_additionalFilterDraft == value)
            {
                return;
            }

            _additionalFilterDraft = value;
            NotifyOfPropertyChange();
        }
    }

    public bool CanSaveFilter => !string.Equals(SelectedBaseFilter, _lastAppliedBaseFilter, StringComparison.Ordinal)
        || !string.Equals(SelectedFilterStyle, _lastAppliedFilterStyle, StringComparison.Ordinal)
        || !string.Equals(AdditionalFilter ?? string.Empty, _lastAppliedAdditionalFilter ?? string.Empty, StringComparison.Ordinal);

    public async Task SaveFilter()
    {
        await _itemFilterService.SaveFilter(SelectedBaseFilter, AdditionalFilter, style: SelectedFilterStyle);
        _lastAppliedBaseFilter = SelectedBaseFilter;
        _lastAppliedFilterStyle = SelectedFilterStyle;
        _lastAppliedAdditionalFilter = AdditionalFilter;
        _itemFilterService.MarkFilterApplied();
        NotifyOfPropertyChange(nameof(CanSaveFilter));
        NotifyOfPropertyChange(nameof(ShowApplyButton));
    }

    public bool ShowApplyButton => !_itemFilterService.HasAppliedItemFilter;

    public void RefreshApplyButton()
    {
        NotifyOfPropertyChange(nameof(ShowApplyButton));
    }

    public async Task ApplyToClient()
    {
        await ApplyFilter();
    }

    private async Task ApplyFilter()
    {
        try
        {
            await SaveFilter();
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException)
        {
        }
    }

    public void OpenAdditionalFilterEditor()
    {
        AdditionalFilterDraft = AdditionalFilter;
        AdditionalFilterEditorOpen = true;
    }

    public async Task AddAdditionalFilter()
    {
        AdditionalFilter = AdditionalFilterDraft;
        AdditionalFilterEditorOpen = false;
        await SaveFilter();
    }

    public async Task SaveAdditionalFilterOnShortcut(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            e.Handled = true;
            await AddAdditionalFilter();
        }
    }

    public void BackToBuildSelector()
    {
        _showBuildSelector?.Invoke();
    }
}
