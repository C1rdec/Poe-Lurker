//-----------------------------------------------------------------------
// <copyright file="BuildDetailsViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Controls;
using PoeLurker.UI.Services;

/// <summary>
/// Represents build details.
/// </summary>
public class BuildDetailsViewModel : Caliburn.Micro.PropertyChangedBase
{
    private const string AllItemClasses = "All classes";
    private const string NoWeaponClass = "None";
    private static readonly string[] AttributeItemClasses = [AllItemClasses, .. ItemBaseTypes.AttributeItemClasses];

    private readonly Action _showBuildSelector;
    private readonly Action<bool, bool, bool> _updatePlannerBuild;
    private readonly Action<Build> _saveWeaponClass;
    private readonly ItemFilterService _itemFilterService;
    private readonly SettingsService _settingsService;
    private readonly SoundService _soundService;
    private readonly PlayerService _playerService;
    private readonly Player _player;
    private readonly SoundPreview _soundPreview = new();
    private CancellationTokenSource _pendingVolumeSave;
    private bool _includeInventorySlots;
    private bool _includePassives;
    private bool _includeSkills;
    private DetailsEditor _editor;
    private string _additionalFilterDraft;
    private bool _highlightBuildAttributeDraft;
    private string _selectedAttributeItemClass = AllItemClasses;
    private string _itemClassSearchText = string.Empty;
    private string _weaponSearchText = string.Empty;
    private string _lastAppliedBaseFilter;
    private string _lastAppliedFilterStyle;
    private string _lastAppliedAdditionalFilter;
    private string _lastAppliedBuildFilterRule;
    private bool? _plannerBuildSelected;

    public BuildDetailsViewModel(
        Build build,
        Action showBuildSelector,
        Action<bool, bool, bool> updatePlannerBuild,
        Action<Build> saveWeaponClass,
        ItemFilterService itemFilterService,
        SettingsService settingsService,
        SoundService soundService,
        PlayerService playerService,
        bool includeInventorySlots,
        bool includePassives,
        bool includeSkills)
    {
        Build = build;
        _showBuildSelector = showBuildSelector;
        _updatePlannerBuild = updatePlannerBuild;
        _saveWeaponClass = saveWeaponClass;
        _itemFilterService = itemFilterService;
        _settingsService = settingsService;
        _soundService = soundService;
        _playerService = playerService;
        _player = playerService.ActivePlayer;
        if (_player != null)
        {
            WaystoneIcons = new WaystoneIconsViewModel(_player, playerService.Save);
        }
        _includeInventorySlots = includeInventorySlots;
        _includePassives = includePassives;
        _includeSkills = includeSkills;
        _lastAppliedBaseFilter = _itemFilterService.SelectedBaseFilter;
        _lastAppliedFilterStyle = SelectedFilterStyle;
        _lastAppliedAdditionalFilter = _itemFilterService.AdditionalFilter;
        _lastAppliedBuildFilterRule = _itemFilterService.BuildFilterRule;
        _ = RefreshFilterVersion();
    }

    public Build Build { get; }

    public string BuildName => Build?.Name;

    public bool HasBuildName => !string.IsNullOrEmpty(BuildName);

    public bool HasNoBuildName => !HasBuildName;

    public string DisplayName => Build == null ? "Select a build" : $"{ClassName} ({Ascendancy})";

    public string ClassName => Build?.Class ?? "Unknown";

    public string Ascendancy => Build?.Ascendancy ?? "Unknown";

    public bool HasUnknownAscendancy => !PoeLurker.UI.Converters.AscendancyImageConverter.HasAvatar(Build);

    public System.Collections.Generic.List<SkillTreeInformation> SkillTrees => Build?.SkillTrees;

    public bool HasMultipleSkillTrees => SkillTrees?.Count > 1;

    public bool IsDefaultSkillTreeSelected => Build?.SelectedSkillTree == Build?.DefaultSkillTree;

    public bool HasBuild => Build != null;

    public IReadOnlyList<string> WeaponClasses { get; } = [NoWeaponClass, .. ItemBaseTypes.WeaponClasses];

    public IEnumerable<string> MatchingWeaponClasses => WeaponClasses.Where(itemClass =>
        itemClass.Contains(WeaponSearchText.Trim(), StringComparison.OrdinalIgnoreCase));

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

    public bool HasSelectedWeaponClass => Build?.SelectedWeaponClass != null;

    public string SelectedWeaponClass
    {
        get => Build?.SelectedWeaponClass ?? NoWeaponClass;
        set
        {
            if (Build == null || value == null || !WeaponClasses.Contains(value) || SelectedWeaponClass == value)
            {
                return;
            }

            Build.SelectedWeaponClass = value == NoWeaponClass ? null : value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(HasSelectedWeaponClass));
            _saveWeaponClass?.Invoke(Build);
            NotifyOfPropertyChange(nameof(HasAdditionalFilter));
            NotifyOfPropertyChange(nameof(CanSaveFilter));
            if (ItemFilterEnabled)
            {
                _ = ApplyFilter();
            }
        }
    }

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
            NotifyOfPropertyChange(nameof(HasPlannerSyncExclusions));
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
            NotifyOfPropertyChange(nameof(HasPlannerSyncExclusions));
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
            NotifyOfPropertyChange(nameof(HasPlannerSyncExclusions));
            _updatePlannerBuild?.Invoke(IncludeInventorySlots, IncludePassives, IncludeSkills);
        }
    }

    public bool HasPlannerSyncExclusions => !(IncludePassives && IncludeInventorySlots && IncludeSkills);

    public string[] BaseFilters => _itemFilterService.BaseFilters;

    public string FilterVersion => string.IsNullOrEmpty(_itemFilterService.FilterVersion) ? string.Empty : $"v{_itemFilterService.FilterVersion}";

    private bool _isCheckingFilterUpdate;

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
        if (IsCheckingFilterUpdate)
        {
            return;
        }

        IsCheckingFilterUpdate = true;
        try
        {
            await _itemFilterService.RefreshFilterAsync(applyInGame: true, onlyIfNewer: false);
            NotifyOfPropertyChange(nameof(FilterVersion));
        }
        finally
        {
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
            if (value)
            {
                _ = ApplyFilter();
            }
        }
    }

    public bool ItemAlertEnabled
    {
        get
        {
            return _settingsService.ItemAlertEnabled;
        }

        set
        {
            if (_settingsService.ItemAlertEnabled == value)
            {
                return;
            }

            _settingsService.ItemAlertEnabled = value;
            NotifyOfPropertyChange();
            _settingsService.Save(false);
        }
    }

    public int ItemAlertVolume
    {
        get
        {
            return (int)Math.Round(_settingsService.ItemAlertVolume * 100);
        }

        set
        {
            value = Math.Clamp(value, 0, 100);
            if (ItemAlertVolume == value)
            {
                return;
            }

            _settingsService.ItemAlertVolume = value / 100f;
            NotifyOfPropertyChange();
            _ = _soundPreview.PlayAsync(() => _soundService.PlayItemAlert(_settingsService.ItemAlertVolume));
            _ = SaveVolumeAsync();
        }
    }

    public void RefreshItemAlert()
    {
        NotifyOfPropertyChange(nameof(ItemAlertEnabled));
        NotifyOfPropertyChange(nameof(ItemAlertVolume));
    }

    public void StopSoundPreview()
    {
        _soundPreview.Stop();
    }

    private async Task SaveVolumeAsync()
    {
        _pendingVolumeSave?.Cancel();
        using var pending = new CancellationTokenSource();
        _pendingVolumeSave = pending;
        try
        {
            await Task.Delay(500, pending.Token);
            _settingsService.Save(false);
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested)
        {
        }
        finally
        {
            if (_pendingVolumeSave == pending)
            {
                _pendingVolumeSave = null;
            }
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

    public bool HasAdditionalFilter => !string.IsNullOrWhiteSpace(AdditionalFilter) || _itemFilterService.BuildFilterRule != null;

    public bool AdditionalFilterEditorOpen => _editor == DetailsEditor.AdditionalFilter;

    public bool WaystoneIconEditorOpen => _editor == DetailsEditor.WaystoneIcons;

    public ICompletionProvider CompletionProvider { get; } = new ItemFilterCompletionProvider();

    public bool MainFilterViewVisible => _editor == DetailsEditor.None;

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

    public bool HighlightBuildAttributeDraft
    {
        get => _highlightBuildAttributeDraft;
        set
        {
            if (!Set(ref _highlightBuildAttributeDraft, value))
            {
                return;
            }

            if (!value)
            {
                ClearItemClassSearch();
                SetSelectedAttributeItemClass(AllItemClasses);
            }

            ApplyBuildAttributeFilter();
        }
    }

    public string BuildAttributeClass => Build == null
        ? string.Empty
        : string.Join(" + ", Build.PreferredAttributes).ToUpperInvariant();

    public bool HasHybridAttributeClass => Build?.PreferredAttributes.Count == 2;

    public Color PrimaryAttributeColor => GetAttributeColor(Build?.DominantAttribute);

    public Color SecondaryAttributeColor => GetAttributeColor(Build?.PreferredAttributes.LastOrDefault());

    private static Color GetAttributeColor(string attribute) => attribute switch
    {
        "Str" => Color.FromRgb(228, 102, 98),
        "Dex" => Color.FromRgb(125, 187, 103),
        "Int" => Color.FromRgb(105, 169, 238),
        _ => Colors.Transparent,
    };

    public IEnumerable<string> MatchingAttributeItemClasses
    {
        get
        {
            var query = ItemClassSearchText.Trim();
            return AttributeItemClasses.Where(itemClass => itemClass.Contains(query, StringComparison.OrdinalIgnoreCase));
        }
    }

    public string ItemClassSearchText
    {
        get => _itemClassSearchText;
        set
        {
            if (Set(ref _itemClassSearchText, value ?? string.Empty))
            {
                NotifyOfPropertyChange(nameof(MatchingAttributeItemClasses));
                NotifyOfPropertyChange(nameof(SelectedAttributeItemClass));
            }
        }
    }

    public string SelectedAttributeItemClass
    {
        get => _selectedAttributeItemClass;
        set
        {
            if (value != null && SetSelectedAttributeItemClass(value))
            {
                ApplyBuildAttributeFilter();
            }
        }
    }

    private bool SetSelectedAttributeItemClass(string value)
    {
        if (!Set(ref _selectedAttributeItemClass, value, nameof(SelectedAttributeItemClass)))
        {
            return false;
        }

        NotifyOfPropertyChange(nameof(CanClearSelectedItemClass));
        return true;
    }

    public void ClearItemClassSearch() => ItemClassSearchText = string.Empty;

    public bool CanClearSelectedItemClass => SelectedAttributeItemClass != AllItemClasses;

    public void ClearSelectedItemClass()
    {
        ClearItemClassSearch();
        SelectedAttributeItemClass = AllItemClasses;
    }

    public bool CanSaveFilter => !string.Equals(SelectedBaseFilter, _lastAppliedBaseFilter, StringComparison.Ordinal)
        || !string.Equals(SelectedFilterStyle, _lastAppliedFilterStyle, StringComparison.Ordinal)
        || !string.Equals(AdditionalFilter ?? string.Empty, _lastAppliedAdditionalFilter ?? string.Empty, StringComparison.Ordinal)
        || !string.Equals(_itemFilterService.BuildFilterRule, _lastAppliedBuildFilterRule, StringComparison.Ordinal);

    public async Task SaveFilter()
    {
        var baseFilter = SelectedBaseFilter;
        var style = SelectedFilterStyle;
        var additionalFilter = AdditionalFilter;
        var buildRule = _itemFilterService.BuildFilterRule;
        await _itemFilterService.SaveFilter(baseFilter, additionalFilter, style: style);
        _lastAppliedBaseFilter = baseFilter;
        _lastAppliedFilterStyle = style;
        _lastAppliedAdditionalFilter = additionalFilter;
        _lastAppliedBuildFilterRule = buildRule;
        NotifyOfPropertyChange(nameof(CanSaveFilter));
    }

    internal bool? PlannerBuildSelected
    {
        get => _plannerBuildSelected;
        set
        {
            if (_plannerBuildSelected != value)
            {
                _plannerBuildSelected = value;
                NotifyOfPropertyChange(nameof(ShowBuildPlannerGuide));
            }
        }
    }

    internal bool IsBuildPlannerGuideDismissed { get; set; }

    public bool ShowBuildPlannerGuide => PlannerBuildSelected == false && !IsBuildPlannerGuideDismissed;

    public void DismissBuildPlannerGuide()
    {
        IsBuildPlannerGuideDismissed = true;
        NotifyOfPropertyChange(nameof(ShowBuildPlannerGuide));
    }

    internal bool IsSupportCardDismissed { get; set; }

    public bool ShowSupportCard => !_settingsService.ConnectedToPatreon && !IsSupportCardDismissed;

    public void DismissSupportCard()
    {
        IsSupportCardDismissed = true;
        RefreshSupportCard();
    }

    public WaystoneIconsViewModel WaystoneIcons { get; }

    public bool MapLurkerEnabled
    {
        get => _settingsService.MapEnabled;
        set
        {
            if (MapLurkerEnabled != value)
            {
                _settingsService.UpdateMapEnabled(value);
                NotifyOfPropertyChange();
                NotifyOfPropertyChange(nameof(CanOpenWaystoneIconEditor));
                if (!value && WaystoneIconEditorOpen)
                {
                    CloseWaystoneIconEditor();
                }
            }
        }
    }

    public bool CanOpenWaystoneIconEditor =>
        MapLurkerEnabled && MainFilterViewVisible && _player != null && _player == _playerService.ActivePlayer;

    public void OpenWaystoneIconEditor()
    {
        if (CanOpenWaystoneIconEditor)
        {
            SetEditor(DetailsEditor.WaystoneIcons);
        }
    }

    public void CloseWaystoneIconEditor() => SetEditor(DetailsEditor.None);

    public void RefreshSupportCard()
    {
        NotifyOfPropertyChange(nameof(ShowSupportCard));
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
        if (AdditionalFilterEditorOpen)
        {
            return;
        }

        AdditionalFilterDraft = AdditionalFilter;
        HighlightBuildAttributeDraft = _itemFilterService.HighlightBuildAttribute;
        var itemClass = _itemFilterService.BuildAttributeItemClass;
        SelectedAttributeItemClass = HighlightBuildAttributeDraft && AttributeItemClasses.Contains(itemClass) ? itemClass : AllItemClasses;
        SetEditor(DetailsEditor.AdditionalFilter);
    }

    public async Task AddAdditionalFilter()
    {
        AdditionalFilter = AdditionalFilterDraft;
        UpdateBuildAttributeFilter();
        SetEditor(DetailsEditor.None);
        await SaveFilter();
    }

    private void ApplyBuildAttributeFilter()
    {
        if (!AdditionalFilterEditorOpen || _player != _playerService.ActivePlayer)
        {
            return;
        }

        UpdateBuildAttributeFilter();
        if (ItemFilterEnabled)
        {
            _ = ApplyFilter();
        }
    }

    private void UpdateBuildAttributeFilter()
    {
        _itemFilterService.SetBuildAttributeFilter(HighlightBuildAttributeDraft,
            SelectedAttributeItemClass == AllItemClasses ? null : SelectedAttributeItemClass);
        NotifyOfPropertyChange(nameof(HasAdditionalFilter));
        NotifyOfPropertyChange(nameof(CanSaveFilter));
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

    private void SetEditor(DetailsEditor editor)
    {
        if (_editor == editor)
        {
            return;
        }

        _editor = editor;
        NotifyOfPropertyChange(nameof(MainFilterViewVisible));
        NotifyOfPropertyChange(nameof(AdditionalFilterEditorOpen));
        NotifyOfPropertyChange(nameof(WaystoneIconEditorOpen));
        NotifyOfPropertyChange(nameof(CanOpenWaystoneIconEditor));
    }

    private enum DetailsEditor
    {
        None,
        AdditionalFilter,
        WaystoneIcons,
    }
}
