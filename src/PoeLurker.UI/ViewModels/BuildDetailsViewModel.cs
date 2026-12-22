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
using PoeLurker.Core.Extensions;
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
    private static readonly AttributeOption NoAttribute = new(null, "None", Colors.Transparent);
    private static readonly AttributeOption[] AttributeOptions =
    [
        new("Str", "Strength", GetAttributeColor("Str")),
        new("Dex", "Dexterity", GetAttributeColor("Dex")),
        new("Int", "Intelligence", GetAttributeColor("Int")),
    ];

    private readonly Action _showBuildSelector;
    private readonly Action<bool, bool, bool> _updatePlannerBuild;
    private readonly Action<Build> _saveWeaponClass;
    private readonly Action<SkillTreeInformation> _selectVariant;
    private readonly Func<CancellationToken, Task> _refreshGuide;
    private CancellationTokenSource _guideRefresh;
    private string _guideStatus;
    private readonly ItemFilterService _itemFilterService;
    private readonly SettingsService _settingsService;
    private readonly SoundService _soundService;
    private readonly PlayerService _playerService;
    private readonly Player _player;
    private readonly SoundPreview _soundPreview = new();
    private CancellationTokenSource _pendingVolumeSave;
    private CancellationTokenSource _pendingUniqueFilterApply;
    private bool _includeInventorySlots;
    private bool _includePassives;
    private bool _includeSkills;
    private DetailsEditor _editor;
    private string _additionalFilterDraft;
    private bool _highlightBuildAttributeDraft;
    private AttributeOption _selectedDominantAttribute = NoAttribute;
    private AttributeOption _selectedSecondaryAttribute = NoAttribute;
    private string _selectedAttributeItemClass = AllItemClasses;
    private string _itemClassSearchText = string.Empty;
    private string _weaponSearchText = string.Empty;
    private string _filterStatus;
    private int _filterOperationVersion;
    private bool _isApplyingAdditionalFilter;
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
        bool includeSkills,
        Action<SkillTreeInformation> selectVariant = null,
        Func<CancellationToken, Task> refreshGuide = null)
    {
        Build = build;
        _showBuildSelector = showBuildSelector;
        _updatePlannerBuild = updatePlannerBuild;
        _saveWeaponClass = saveWeaponClass;
        _selectVariant = selectVariant;
        _refreshGuide = refreshGuide;
        _itemFilterService = itemFilterService;
        _settingsService = settingsService;
        _soundService = soundService;
        _playerService = playerService;
        _player = playerService.SettingsPlayer;
        if (playerService.ActivePlayer != null)
        {
            WaystoneIcons = new WaystoneIconsViewModel(_player, playerService.Save);
        }
        _includeInventorySlots = includeInventorySlots;
        _includePassives = includePassives;
        _includeSkills = includeSkills;
        _highlightBuildAttributeDraft = _itemFilterService.HighlightBuildAttribute;
        var itemClass = _itemFilterService.BuildAttributeItemClass;
        _selectedAttributeItemClass = _highlightBuildAttributeDraft && AttributeItemClasses.Contains(itemClass) ? itemClass : AllItemClasses;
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

    public bool IsImportedGuide => Build?.IsImportedGuide == true;

    public string GuideSource => Build?.ImportedGuide?.Source;

    public bool CanSelectConfiguration => IsImportedGuide || IncludePassives;

    public bool CanRefreshGuide => IsImportedGuide && _guideRefresh == null;

    public bool CanCancelGuideRefresh => _guideRefresh != null;

    public string GuideStatus
    {
        get => _guideStatus;
        set
        {
            if (Set(ref _guideStatus, value))
            {
                NotifyOfPropertyChange(nameof(HasGuideStatus));
            }
        }
    }

    public bool HasGuideStatus => !string.IsNullOrEmpty(GuideStatus);

    public void OpenGuide()
    {
        if (IsImportedGuide)
        {
            ProcessExtensions.OpenUrl(Build.SourceUrl);
        }
    }

    public async Task RefreshGuide()
    {
        if (!CanRefreshGuide || _refreshGuide == null) return;
        using var cancellation = new CancellationTokenSource();
        _guideRefresh = cancellation;
        NotifyOfPropertyChange(nameof(CanRefreshGuide));
        NotifyOfPropertyChange(nameof(CanCancelGuideRefresh));
        GuideStatus = "Refreshing guide…";
        try
        {
            await _refreshGuide(cancellation.Token);
            GuideStatus = "Guide refreshed.";
        }
        catch (OperationCanceledException)
        {
            GuideStatus = "Refresh canceled.";
        }
        catch (Exception ex)
        {
            GuideStatus = ex.Message;
        }
        finally
        {
            _guideRefresh = null;
            NotifyOfPropertyChange(nameof(CanRefreshGuide));
            NotifyOfPropertyChange(nameof(CanCancelGuideRefresh));
        }
    }

    public void CancelGuideRefresh() => _guideRefresh?.Cancel();

    public IReadOnlyList<string> WeaponClasses { get; } = [NoWeaponClass, .. ItemBaseTypes.WeaponClasses];

    public IEnumerable<string> MatchingWeaponClasses =>
        WeaponClasses.Where(itemClass => itemClass.Contains(WeaponSearchText.Trim(), StringComparison.OrdinalIgnoreCase));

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

    public bool HighlightWeapon
    {
        get => _itemFilterService.HighlightWeapon;
        set
        {
            if (_player != _playerService.SettingsPlayer || HighlightWeapon == value)
            {
                return;
            }

            _itemFilterService.HighlightWeapon = value;
            NotifyOfPropertyChange();
            if (ItemFilterEnabled)
            {
                _ = ApplyFilter();
            }
        }
    }

    public bool HasCustomNinjaSound => _itemFilterService.HasCustomNinjaSound;

    public bool HideLowValueUniques
    {
        get => _itemFilterService.HideLowValueUniques;
        set
        {
            if (_player != _playerService.SettingsPlayer || HideLowValueUniques == value)
            {
                return;
            }

            _pendingUniqueFilterApply?.Cancel();
            _itemFilterService.HideLowValueUniques = value;
            NotifyOfPropertyChange();
            if (ItemFilterEnabled)
            {
                _ = ApplyFilter();
            }
        }
    }

    public int MinimumUniqueExaltedValue
    {
        get => _itemFilterService.MinimumUniqueExaltedValue;
        set
        {
            if (_player != _playerService.SettingsPlayer || MinimumUniqueExaltedValue == value)
            {
                return;
            }

            _itemFilterService.MinimumUniqueExaltedValue = value;
            NotifyOfPropertyChange();
            if (ItemFilterEnabled && HideLowValueUniques)
            {
                _ = ApplyUniqueThresholdAsync();
            }
        }
    }

    private async Task ApplyUniqueThresholdAsync()
    {
        _pendingUniqueFilterApply?.Cancel();
        using var pending = new CancellationTokenSource();
        _pendingUniqueFilterApply = pending;
        try
        {
            await Task.Delay(500, pending.Token);
            if (_player == _playerService.SettingsPlayer && ItemFilterEnabled && HideLowValueUniques && CanSaveFilter)
            {
                await ApplyFilter();
            }
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested)
        {
        }
        finally
        {
            if (_pendingUniqueFilterApply == pending)
            {
                _pendingUniqueFilterApply = null;
            }
        }
    }

    public async Task SelectNinjaSound()
    {
        if (_player != _playerService.SettingsPlayer)
        {
            return;
        }

        var hadCustomSound = HasCustomNinjaSound;
        CustomSoundPicker.Toggle(SoundService.NinjaFilterSoundFileName);
        NotifyOfPropertyChange(nameof(HasCustomNinjaSound));
        if (hadCustomSound != HasCustomNinjaSound && HighlightValuableItems && ItemFilterEnabled)
        {
            await ApplyFilter();
        }
    }

    public bool ShowNinjaCustomSound => HighlightValuableItems;

    public string NinjaEconomyStatus => _itemFilterService.EconomyStatus;

    public void RefreshNinjaEconomyStatus() => NotifyOfPropertyChange(nameof(NinjaEconomyStatus));

    public bool HighlightValuableItems
    {
        get => _itemFilterService.HighlightValuableItems;
        set
        {
            if (_player != _playerService.SettingsPlayer || HighlightValuableItems == value)
            {
                return;
            }

            _itemFilterService.HighlightValuableItems = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(ShowNinjaCustomSound));
            NotifyOfPropertyChange(nameof(NinjaEconomyStatus));
            if (ItemFilterEnabled)
            {
                _ = ApplyFilter();
            }
        }
    }

    public string SelectedWeaponClass
    {
        get => (Build == null ? _itemFilterService.StandaloneWeaponClass : Build.SelectedWeaponClass) ?? NoWeaponClass;
        set
        {
            if (_player != _playerService.SettingsPlayer || value == null || !WeaponClasses.Contains(value) || SelectedWeaponClass == value)
            {
                return;
            }

            var weaponClass = value == NoWeaponClass ? null : value;
            if (Build == null)
            {
                _itemFilterService.StandaloneWeaponClass = weaponClass;
            }
            else
            {
                Build.SelectedWeaponClass = weaponClass;
                _saveWeaponClass?.Invoke(Build);
            }

            NotifyOfPropertyChange();
            if (ItemFilterEnabled && HighlightWeapon)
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
            if (Build == null || value == null || !value.IsAvailable || Build.SelectedSkillTree == value)
            {
                return;
            }

            if (IsImportedGuide)
            {
                _selectVariant?.Invoke(value);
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
            NotifyOfPropertyChange(nameof(CanSelectConfiguration));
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

    public string FilterStatus
    {
        get => _filterStatus;
        private set => Set(ref _filterStatus, value);
    }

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
        if (IsCheckingFilterUpdate || _player != _playerService.SettingsPlayer)
        {
            return;
        }

        var operation = ++_filterOperationVersion;
        IsCheckingFilterUpdate = true;
        try
        {
            var refreshed = await _itemFilterService.RefreshFilterAsync(applyInGame: true, onlyIfNewer: false);
            if (_player == _playerService.SettingsPlayer && operation == _filterOperationVersion)
            {
                FilterStatus = refreshed ? string.Empty : "Filter refresh failed";
                NotifyOfPropertyChange(nameof(NinjaEconomyStatus));
                NotifyOfPropertyChange(nameof(FilterVersion));
            }
        }
        finally
        {
            IsCheckingFilterUpdate = false;
        }
    }

    private async Task RefreshFilterVersion()
    {
        if (_player != _playerService.SettingsPlayer)
        {
            return;
        }

        await _itemFilterService.RefreshFilterVersionAsync();
        if (_player == _playerService.SettingsPlayer)
        {
            NotifyOfPropertyChange(nameof(NinjaEconomyStatus));
            NotifyOfPropertyChange(nameof(FilterVersion));
        }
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
            if (_player != _playerService.SettingsPlayer || !FilterStyles.Contains(value) || _itemFilterService.SelectedFilterStyle == value)
            {
                return;
            }

            _itemFilterService.SelectedFilterStyle = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(IsDefaultFilterStyleSelected));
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
            if (_player != _playerService.SettingsPlayer || !BaseFilters.Contains(value) || _itemFilterService.SelectedBaseFilter == value)
            {
                return;
            }

            _itemFilterService.SelectedBaseFilter = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(FilterStyles));
            NotifyOfPropertyChange(nameof(HasMultipleFilterStyles));
            NotifyOfPropertyChange(nameof(SelectedFilterStyle));
            NotifyOfPropertyChange(nameof(IsDefaultFilterStyleSelected));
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
            if (_player != _playerService.SettingsPlayer || _itemFilterService.AdditionalFilter == value)
            {
                return;
            }

            _itemFilterService.AdditionalFilter = value;
            NotifyOfPropertyChange();
        }
    }

    public bool AdditionalFilterEditorOpen => AdvancedFilterOptionsVisible || CustomFilterEditorOpen;

    public bool AdvancedFilterOptionsVisible => _editor == DetailsEditor.AdditionalFilter;

    public bool CustomFilterEditorOpen => _editor == DetailsEditor.CustomFilter;

    public bool HasCustomFilter => !string.IsNullOrWhiteSpace(AdditionalFilterDraft);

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
            NotifyOfPropertyChange(nameof(HasCustomFilter));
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
                Set(ref _selectedAttributeItemClass, AllItemClasses, nameof(SelectedAttributeItemClass));
            }

            ApplyBuildAttributeFilter();
        }
    }

    private IReadOnlyList<string> PreferredAttributes => _itemFilterService.PreferredAttributes;

    public string BuildAttributeClass => string.Join(" + ", PreferredAttributes).ToUpperInvariant();

    public bool HasHybridAttributeClass => PreferredAttributes.Count == 2;

    public Color PrimaryAttributeColor => GetAttributeColor(PreferredAttributes.FirstOrDefault());

    public Color SecondaryAttributeColor => GetAttributeColor(PreferredAttributes.LastOrDefault());

    public bool HasCustomAttributes => _itemFilterService.CustomAttributes.Count > 0;

    public string ClearAttributesText => HasBuild ? "Reset" : "Clear";

    public string ClearAttributesToolTip => HasBuild ? "Use the build's inferred attributes" : "Clear the selected attributes";

    public bool IsAttributePickerOpen { get; private set; }

    public bool ShowAttributePrompt => PreferredAttributes.Count == 0 && !IsAttributePickerOpen;

    public bool ShowArmourControls => PreferredAttributes.Count > 0 && !IsAttributePickerOpen;

    public bool CanOpenAttributePicker => _player == _playerService.SettingsPlayer;

    public IReadOnlyList<AttributeOption> DominantAttributeOptions { get; } = [NoAttribute, .. AttributeOptions];

    public IEnumerable<AttributeOption> SecondaryAttributeOptions => new[] { NoAttribute }
        .Concat(AttributeOptions.Where(attribute => attribute != SelectedDominantAttribute));

    public AttributeOption SelectedDominantAttribute
    {
        get => _selectedDominantAttribute;
        set
        {
            if (value == null || !Set(ref _selectedDominantAttribute, value))
            {
                return;
            }

            if (SelectedSecondaryAttribute == value)
            {
                SelectedSecondaryAttribute = NoAttribute;
            }

            NotifyOfPropertyChange(nameof(SecondaryAttributeOptions));
            NotifyOfPropertyChange(nameof(SelectedSecondaryAttribute));
            NotifyOfPropertyChange(nameof(CanConfirmAttributes));
        }
    }

    public AttributeOption SelectedSecondaryAttribute
    {
        get => _selectedSecondaryAttribute;
        set
        {
            if (value != null && (value == NoAttribute || value != SelectedDominantAttribute))
            {
                Set(ref _selectedSecondaryAttribute, value);
            }
        }
    }

    public bool CanConfirmAttributes => CanOpenAttributePicker && SelectedDominantAttribute.Code != null;

    public void OpenAttributePicker()
    {
        if (!CanOpenAttributePicker)
        {
            return;
        }

        var selection = PreferredAttributes;
        SelectedDominantAttribute = AttributeOptions.FirstOrDefault(attribute => attribute.Code == selection.FirstOrDefault()) ?? NoAttribute;
        SelectedSecondaryAttribute = AttributeOptions.FirstOrDefault(attribute => attribute.Code == selection.Skip(1).FirstOrDefault()) ?? NoAttribute;
        IsAttributePickerOpen = true;
        NotifyAttributePickerState();
    }

    public void CancelAttributePicker()
    {
        IsAttributePickerOpen = false;
        NotifyAttributePickerState();
    }

    public void ConfirmAttributes()
    {
        if (CanConfirmAttributes)
        {
            SavePreferredAttributes([SelectedDominantAttribute.Code, SelectedSecondaryAttribute.Code]);
        }
    }

    public void ClearAttributes()
    {
        if (CanOpenAttributePicker)
        {
            SavePreferredAttributes([]);
        }
    }

    private void SavePreferredAttributes(string[] attributes)
    {
        var previousRule = _itemFilterService.BuildAttributeRule;
        _itemFilterService.SetPreferredAttributes(attributes);
        NotifyOfPropertyChange(nameof(BuildAttributeClass));
        NotifyOfPropertyChange(nameof(HasHybridAttributeClass));
        NotifyOfPropertyChange(nameof(PrimaryAttributeColor));
        NotifyOfPropertyChange(nameof(SecondaryAttributeColor));
        NotifyOfPropertyChange(nameof(HasCustomAttributes));
        CancelAttributePicker();

        if (ItemFilterEnabled && previousRule != _itemFilterService.BuildAttributeRule)
        {
            _ = ApplyFilter();
        }
    }

    private void NotifyAttributePickerState()
    {
        NotifyOfPropertyChange(nameof(IsAttributePickerOpen));
        NotifyOfPropertyChange(nameof(ShowAttributePrompt));
        NotifyOfPropertyChange(nameof(ShowArmourControls));
    }

    public sealed record AttributeOption(string Code, string Name, Color Color);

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
            if (value != null && Set(ref _selectedAttributeItemClass, value))
            {
                ApplyBuildAttributeFilter();
            }
        }
    }

    public void ClearItemClassSearch() => ItemClassSearchText = string.Empty;

    public bool CanSaveFilter => !_itemFilterService.IsSelectedFilterCurrent;

    private async Task<bool> SaveFilter(bool applyInGame = true)
    {
        if (_player != _playerService.SettingsPlayer)
        {
            return false;
        }

        var operation = ++_filterOperationVersion;
        var saved = await _itemFilterService.SaveFilter(SelectedBaseFilter, AdditionalFilter, applyInGame, style: SelectedFilterStyle);
        if (_player == _playerService.SettingsPlayer && operation == _filterOperationVersion)
        {
            FilterStatus = saved ? string.Empty : "Filter could not be saved. Retry Apply.";
            NotifyOfPropertyChange(nameof(NinjaEconomyStatus));
        }

        return saved;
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

    public WaystoneTutorialViewModel WaystoneTutorial { get; } = new(0.6, isCompact: true);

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
        MapLurkerEnabled && MainFilterViewVisible && _player == _playerService.ActivePlayer;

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

    private Task ApplyFilter() => SaveFilter();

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

    public bool CanApplyAdditionalFilter => !_isApplyingAdditionalFilter;

    public bool CanCloseAdditionalFilterEditor => CanApplyAdditionalFilter;

    public bool CanOpenCustomFilterEditor => AdvancedFilterOptionsVisible && CanApplyAdditionalFilter;

    public void OpenCustomFilterEditor()
    {
        if (CanOpenCustomFilterEditor)
        {
            SetEditor(DetailsEditor.CustomFilter);
        }
    }

    public Task ApplyAdditionalFilter() => SaveAdditionalFilterAsync(closeEditor: false);

    public Task CloseAdditionalFilterEditor() => SaveAdditionalFilterAsync(closeEditor: true);

    private async Task SaveAdditionalFilterAsync(bool closeEditor)
    {
        if (!CanApplyAdditionalFilter || !AdditionalFilterEditorOpen || _player != _playerService.SettingsPlayer)
        {
            return;
        }

        _isApplyingAdditionalFilter = true;
        NotifyOfPropertyChange(nameof(CanApplyAdditionalFilter));
        NotifyOfPropertyChange(nameof(CanCloseAdditionalFilterEditor));
        NotifyOfPropertyChange(nameof(CanOpenCustomFilterEditor));
        try
        {
            var draft = AdditionalFilterDraft;
            _pendingUniqueFilterApply?.Cancel();
            AdditionalFilter = draft;
            UpdateBuildAttributeFilter();

            var saved = closeEditor && !CanSaveFilter || await SaveFilter(applyInGame: ItemFilterEnabled);
            if (closeEditor && saved && _player == _playerService.SettingsPlayer
                && AdditionalFilterEditorOpen && draft == AdditionalFilterDraft)
            {
                FilterStatus = string.Empty;
                SetEditor(CustomFilterEditorOpen ? DetailsEditor.AdditionalFilter : DetailsEditor.None);
            }
        }
        finally
        {
            _isApplyingAdditionalFilter = false;
            NotifyOfPropertyChange(nameof(CanApplyAdditionalFilter));
            NotifyOfPropertyChange(nameof(CanCloseAdditionalFilterEditor));
            NotifyOfPropertyChange(nameof(CanOpenCustomFilterEditor));
        }
    }

    private void ApplyBuildAttributeFilter()
    {
        if (!AdditionalFilterEditorOpen || _player != _playerService.SettingsPlayer)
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
    }

    public async Task SaveAdditionalFilterOnShortcut(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            e.Handled = true;
            await ApplyAdditionalFilter();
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
        if (IsAttributePickerOpen)
        {
            CancelAttributePicker();
        }
        NotifyOfPropertyChange(nameof(MainFilterViewVisible));
        NotifyOfPropertyChange(nameof(AdditionalFilterEditorOpen));
        NotifyOfPropertyChange(nameof(AdvancedFilterOptionsVisible));
        NotifyOfPropertyChange(nameof(CustomFilterEditorOpen));
        NotifyOfPropertyChange(nameof(CanOpenCustomFilterEditor));
        NotifyOfPropertyChange(nameof(WaystoneIconEditorOpen));
        NotifyOfPropertyChange(nameof(CanOpenWaystoneIconEditor));
    }

    private enum DetailsEditor
    {
        None,
        AdditionalFilter,
        CustomFilter,
        WaystoneIcons,
    }
}
