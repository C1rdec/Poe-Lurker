//-----------------------------------------------------------------------
// <copyright file="BuildViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Caliburn.Micro;
using MahApps.Metro.Controls.Dialogs;
using PoeLurker.Core;
using PoeLurker.Core.Extensions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using ProcessLurker;

/// <summary>
/// Represents a build viewmodel.
/// </summary>
/// <seealso cref="PoeOverlayBase" />
public class BuildViewModel : PoeOverlayBase
{
    #region Fields

    private const double OverlayWidth = 350;
    private const double OverlayHeight = 500;
    private const double RightInset = 33;
    private const double BottomInsetAt1080p = 220;

    private readonly HttpClient _httpClient;
    private double _contentScale = 1;
    private bool _isOpen;
    private DateTime _lastClosed = DateTime.UtcNow;
    private bool _isPinned;
    private DateTime _lastBuildRefresh = DateTime.UtcNow;
    private bool _isVisible;
    private string _ascendancy;
    private bool _skillTimelineEnabled;
    private readonly IEventAggregator _eventAggregator;
    private readonly PlayerService _playerService;
    private Player _activePlayer;
    private readonly BuildService _buildService;
    private Build _currentBuild;
    private BuildDetailsViewModel _buildDetails;
    private bool _includeInventorySlots = true;
    private bool _includePassives = true;
    private bool _includeSkills = true;
    private readonly SettingsViewModel _settings;
    private readonly PathOfBuildingService _pathOfBuildingService;
    private readonly ItemFilterService _itemFilterService;
    private readonly MouseLurker _mouseLurker;
    private bool _isSkillTreeOpen;
    private bool _isPlannerSettingsOpen;
    private bool _isSelectorOpen;
    private int _pendingOverlayFilterApplies;
    private int _selectionVersion;
    private readonly BuildFileWatcher _buildWatcher;
    private readonly BuildFileWatcher _plannerConfigWatcher;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildViewModel" /> class.
    /// </summary>
    /// <param name="windowManager">The window manager.</param>
    /// <param name="dockingHelper">The docking helper.</param>
    /// <param name="processLurker">The process lurker.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="buildService">The build service.</param>
    /// <param name="playerService">The player service.</param>
    /// <param name="settingsViewModel">The settings view model.</param>
    /// <param name="mouseLurker">The mouse lurker.</param>
    /// <param name="pathOfBuildingService">The path of building service.</param>
    public BuildViewModel(
        DockingHelper dockingHelper,
        ProcessService processLurker,
        SettingsService settingsService,
        BuildService buildService,
        PlayerService playerService,
        SettingsViewModel settingsViewModel,
        MouseLurker mouseLurker,
        PathOfBuildingService pathOfBuildingService,
        ItemFilterService itemFilterService,
        IEventAggregator eventAggregator,
        HttpClient httpClient)
        : base(dockingHelper, processLurker, settingsService)
    {
        _pathOfBuildingService = pathOfBuildingService;
        _itemFilterService = itemFilterService;
        _settings = settingsViewModel;
        _playerService = playerService;
        _buildService = buildService;
        _activePlayer = playerService.ActivePlayer;
        _skillTimelineEnabled = SettingsService.TimelineEnabled;
        _eventAggregator = eventAggregator;
        _httpClient = httpClient;
        _buildWatcher = new BuildFileWatcher(RefreshWatchedBuild);
        _plannerConfigWatcher = new BuildFileWatcher(_ => QueueBackgroundWork(RefreshPlannerSelection));

        Skills = [];
        UniqueItems = [];
        SkillTreeInformation = [];

        _mouseLurker = mouseLurker;

        // TODO : Set current build from player  

        IsVisible = true;

        ActivePlayer = new PlayerViewModel(playerService, buildService);

        BuildSelector = new BuildSelectorViewModel(buildService, _playerService.SettingsPlayer.BuildPath, ImportGuideAsync, DeleteBuildAsync);
        BuildSelector.BuildsReloaded += (_, _) =>
        {
            NotifyOfPropertyChange(nameof(HasNoBuilds));
            NotifyOfPropertyChange(nameof(HasNoBuildSelected));
        };
        var launchPath = _playerService.SettingsPlayer.BuildPath;
        if (!string.IsNullOrEmpty(launchPath))
        {
            var launchBuild = _buildService.Get(launchPath);
            if (launchBuild != null)
            {
                launchBuild.FilePath = launchPath;
                ApplyPlayerBuildSelections(launchBuild);
                _currentBuild = launchBuild;
                BuildDetails = CreateBuildDetails(launchBuild);
            }
        }
        _buildWatcher.Watch(_currentBuild?.IsImportedGuide == true ? null : launchPath);
        if (!string.IsNullOrEmpty(launchPath) && System.IO.File.Exists(launchPath))
        {
            QueueBackgroundWork(() => RefreshWatchedBuild(launchPath));
        }

        BuildDetails ??= CreateBuildDetails(null);

        if (_itemFilterService.ItemFilterEnabled)
        {
            _ = EnsureSelectedFilterUpToDate();
        }
    }

    #endregion

    #region Properties

    protected override bool IsOverlayEnabled => SettingsService.BuildViewEnabled;

    /// <summary>
    /// Gets the scale applied to the overlay content.
    /// </summary>
    public double ContentScale
    {
        get => _contentScale;
        private set => Set(ref _contentScale, value);
    }

    /// <summary>
    /// Gets or sets skill trees.
    /// </summary>
    public ObservableCollection<SkillTreeInformation> SkillTreeInformation { get; set; }

    /// <summary>
    /// Gets or sets skill trees.
    /// </summary>
    public SkillTreeInformation SelectedSkillTreeInformation { get; set; }

    /// <summary>
    /// Gets or sets the build selector.
    /// </summary>
    public BuildSelectorViewModel BuildSelector { get; set; }

    /// <summary>
    /// Gets or sets the selected build details view model.
    /// </summary>
    public BuildDetailsViewModel BuildDetails
    {
        get
        {
            return _buildDetails;
        }

        private set
        {
            _buildDetails = value;
            _isSelectorOpen = false;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(() => ActiveBuildContent);
            NotifyOfPropertyChange(() => IsBuildSelectorVisible);
        }
    }

    /// <summary>
    /// Gets the active build content.
    /// </summary>
    public object ActiveBuildContent => _isSelectorOpen || BuildDetails == null ? BuildSelector : BuildDetails;

    /// <summary>
    /// Gets a value indicating whether the build selector is visible.
    /// </summary>
    public bool IsBuildSelectorVisible => _isSelectorOpen || BuildDetails == null;

    /// <summary>
    /// Gets or sets a value indicating whether the popup is open.
    /// </summary>
    public bool IsSkillTreeOpen
    {
        get
        {
            return _isSkillTreeOpen;
        }

        set
        {
            _isSkillTreeOpen = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether this instance is open.
    /// </summary>
    public bool IsOpen
    {
        get
        {
            return _isOpen;
        }

        set
        {
            if (_isOpen != value)
            {
                _isOpen = value;

                if (!_isOpen)
                {
                    _lastClosed = DateTime.UtcNow;
                    IsPlannerSettingsOpen = false;
                }
                else if (DateTime.UtcNow - _lastClosed >= TimeSpan.FromMinutes(2))
                {
                    ShowBuildDetails();
                    BuildDetails.ResetNavigation();
                    IsSkillTreeOpen = false;
                }

                NotifyOfPropertyChange();

                if (_isOpen && DateTime.UtcNow - _lastBuildRefresh >= TimeSpan.FromSeconds(20))
                {
                    _lastBuildRefresh = DateTime.UtcNow;
                    BuildSelector?.Refresh();
                }
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the overlay stays visible when it loses focus.
    /// </summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned != value)
            {
                _isPinned = value;
                NotifyOfPropertyChange();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether an alert plays when a player joins the hideout.
    /// </summary>
    public bool PlayerHideoutAlertEnabled => _settings.JoinHideoutEnabled;

    /// <summary>
    /// Gets or sets a value indicating whether the Build Planner sync settings popup is open.
    /// </summary>
    public bool IsPlannerSettingsOpen
    {
        get => _isPlannerSettingsOpen;
        set
        {
            if (_isPlannerSettingsOpen != value)
            {
                _isPlannerSettingsOpen = value;
                NotifyOfPropertyChange();
            }
        }
    }

    /// <summary>
    /// Toggles the pinned state.
    /// </summary>
    public void TogglePin()
    {
        IsPinned = !IsPinned;
    }

    /// <summary>
    /// Toggles the player hideout alert and persists the notification setting.
    /// </summary>
    public void TogglePlayerHideoutAlert()
    {
        _settings.JoinHideoutEnabled = !PlayerHideoutAlertEnabled;
        SettingsService.Save(false);
    }

    /// <summary>
    /// Gets the ascendancy.
    /// </summary>
    public string Ascendancy
    {
        get
        {
            return _ascendancy;
        }

        private set
        {
            _ascendancy = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets the active player.
    /// </summary>
    public PlayerViewModel ActivePlayer { get; private set; }

    /// <summary>
    /// Gets a value indicating whether no build is selected.
    /// </summary>
    public bool HasNoBuildSelected => BuildSelector?.Builds.Count > 0 && BuildSelector.IsNoBuildSelected;

    /// <summary>
    /// Gets a value indicating whether no build was detected.
    /// </summary>
    public bool HasNoBuilds => BuildSelector == null || BuildSelector.Builds.Count == 0;

    /// <summary>
    /// Gets or sets the skills.
    /// </summary>
    public ObservableCollection<SkillViewModel> Skills { get; set; }

    /// <summary>
    /// Gets or sets the unique items.
    /// </summary>
    public ObservableCollection<UniqueItemViewModel> UniqueItems { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this instance is visible.
    /// </summary>
    public bool IsVisible
    {
        get
        {
            return _isVisible;
        }

        set
        {
            _isVisible = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [skill timeline enabled].
    /// </summary>
    public bool SkillTimelineEnabled
    {
        get
        {
            return _skillTimelineEnabled;
        }

        set
        {
            _skillTimelineEnabled = value;
            NotifyOfPropertyChange();
            SetTimelineSettings(_skillTimelineEnabled);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [automatic close enabled].
    /// </summary>
    public bool AutoCloseEnabled
    {
        get
        {
            return SettingsService.BuildAutoClose;
        }

        set
        {
            SettingsService.BuildAutoClose = value;
            SettingsService.Save();
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [group by skill].
    /// </summary>
    public bool GroupBySkill
    {
        get
        {
            return SettingsService.GroupBySkill;
        }

        set
        {
            SettingsService.GroupBySkill = value;
            SettingsService.Save(false);
            NotifyOfPropertyChange();

            // Just to refresh the items
            _eventAggregator.PublishOnUIThreadAsync(new SkillMessage());
        }
    }

    /// <summary>
    /// Gets or sets the build.
    /// </summary>
    public Build Build { get; set; }

    /// <summary>
    /// Gets the data click command.
    /// </summary>
    public MyCommand<Build> DataClickCommand => new()
    {
        ExecuteDelegate = p => SelectBuild(p),
    };

    #endregion

    #region Methods

    /// <summary>
    /// Selects the build.
    /// </summary>
    /// <param name="build">The build.</param>
    public void SelectBuild(Build build)
    {
        _selectionVersion++;
        _currentBuild = build;
        var player = _playerService.SettingsPlayer;
        if (build == null)
        {
            player.BuildPath = null;
            player.SkillTreeIndex = null;
            player.BuildWeaponClass = null;
            player.BuildWeaponElement = null;
            player.BuildAttributeSelection = null;
            player.MobalyticsVariantId = null;
            _playerService.Save();

            BuildSelector.SetSelected(null);
            _buildWatcher.Watch(null);
            IsPlannerSettingsOpen = false;
            UpdateBuildDetailsAndFilter(null, initiatedFromOverlay: true, forceApply: true);
            return;
        }

        if (IsSamePath(player.BuildPath, build.FilePath))
        {
            ApplyPlayerBuildSelections(build);
        }
        else
        {
            player.SkillTreeIndex = null;
            player.BuildWeaponClass = null;
            player.BuildWeaponElement = null;
            player.BuildAttributeSelection = null;
            player.MobalyticsVariantId = null;
            if (build.IsImportedGuide)
            {
                _pathOfBuildingService.SelectGuideVariant(build, null);
            }
        }

        player.BuildPath = build.FilePath;
        if (build.IsImportedGuide)
        {
            player.MobalyticsVariantId = build.SelectedSkillTree?.VariantId;
        }

        _playerService.Save();

        // Add the build to POE 2 Build Planner
        var includeInventorySlots = _includeInventorySlots;
        var includePassives = _includePassives;
        var includeSkills = _includeSkills;
        QueueBackgroundWork(() =>
        {
            if (ReferenceEquals(_currentBuild, build))
            {
                _pathOfBuildingService.AddToPlanner(build, includeInventorySlots, includePassives, includeSkills);
            }
        });

        _buildWatcher.Watch(build.IsImportedGuide ? null : build.FilePath);
        UpdateBuildDetailsAndFilter(build, initiatedFromOverlay: true, forceApply: true);
    }

    private async Task DeleteBuildAsync(Build build)
    {
        var coordinator = DialogCoordinator.Instance;
        var source = build.IsImportedGuide ? $"the locally imported {build.ImportedGuide.Source} build" : "the Path of Building file";
        var result = await coordinator.ShowMessageAsync(this, "Delete build?",
            $"Permanently delete {build.Name}? This will delete {source} and clear its character selections.",
            MessageDialogStyle.AffirmativeAndNegative, new MetroDialogSettings
            {
                AffirmativeButtonText = "Delete",
                NegativeButtonText = "Cancel",
                DefaultButtonFocus = MessageDialogResult.Negative,
            });
        if (result != MessageDialogResult.Affirmative)
        {
            return;
        }

        if (IsSamePath(_currentBuild?.FilePath, build.FilePath))
        {
            BuildDetails?.CancelGuideRefresh();
        }

        try
        {
            await _buildService.DeleteAsync(build);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            await coordinator.ShowMessageAsync(this, "Could not delete build", ex.Message);
            return;
        }

        if (IsSamePath(_currentBuild?.FilePath, build.FilePath) || IsSamePath(_playerService.SettingsPlayer.BuildPath, build.FilePath))
        {
            SelectBuild(null);
            ShowBuildSelector();
        }

        var players = _playerService.Players.Append(_playerService.SettingsPlayer).Distinct().Where(player => IsSamePath(player.BuildPath, build.FilePath)).ToArray();
        foreach (var player in players)
        {
            player.BuildPath = null;
            player.SkillTreeIndex = null;
            player.BuildWeaponClass = null;
            player.BuildWeaponElement = null;
            player.BuildAttributeSelection = null;
            player.MobalyticsVariantId = null;
        }

        if (players.Length > 0)
        {
            QueueBackgroundWork(_playerService.Save);
        }

        BuildSelector.Refresh();
    }

    private async Task ImportGuideAsync(string url, CancellationToken token)
    {
        var selectionVersion = _selectionVersion;
        var player = _activePlayer;
        var build = await _buildService.ImportGuideAsync(url, token);
        if (!token.IsCancellationRequested && selectionVersion == _selectionVersion && ReferenceEquals(player, _activePlayer))
        {
            BuildSelector.SetSelected(build.FilePath);
            BuildSelector.SearchText = string.Empty;
            SelectBuild(build);
            BuildDetails.SetGuideUpdated("Build imported.");
            DockingHelper.SetForeground();
        }

        BuildSelector.Refresh();
    }

    private async Task RefreshGuideAsync(Build current, CancellationToken token)
    {
        var selectionVersion = _selectionVersion;
        var selectedVariant = current.SelectedSkillTree?.VariantId;
        var refreshed = await _buildService.RefreshGuideAsync(current, token);
        token.ThrowIfCancellationRequested();
        if (selectionVersion == _selectionVersion && ReferenceEquals(current, _currentBuild))
        {
            if (refreshed == null)
            {
                BuildDetails.SetGuideUpdated("Build is up to date.", showVersionWarning: true);
                return;
            }

            SelectBuild(refreshed);
            var removed = selectedVariant != null && refreshed.SelectedSkillTree?.VariantId != selectedVariant;
            BuildDetails.SetGuideUpdated(
                removed ? "Build updated. Using the guide default because the selected variant is unavailable." : "Build updated.",
                showNotice: removed,
                showVersionWarning: true);
        }

        BuildSelector.Refresh();
    }

    private void SelectGuideVariant(SkillTreeInformation configuration)
    {
        if (_currentBuild is not { IsImportedGuide: true } build || !configuration.IsAvailable || !build.SkillTrees.Contains(configuration))
        {
            return;
        }

        BuildDetails?.CancelGuideRefresh();
        _selectionVersion++;
        _pathOfBuildingService.SelectGuideVariant(build, configuration.VariantId);
        UpdatePlannerBuild(_includeInventorySlots, _includePassives, _includeSkills);
        UpdateBuildDetailsAndFilter(build, initiatedFromOverlay: true);
    }

    private void QueueBackgroundWork(System.Action work)
    {
        lock (_backgroundWorkLock)
        {
            _backgroundWork = _backgroundWork.ContinueWith(
                _ =>
                {
                    try
                    {
                        work();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                },
                TaskScheduler.Default);
        }
    }

    private void RefreshWatchedBuild(string path)
    {
        try
        {
            if (!IsSamePath(_playerService.SettingsPlayer.BuildPath, path) && !IsSamePath(_currentBuild?.FilePath, path))
            {
                return;
            }

            var build = _buildService.Get(path);
            if (build == null)
            {
                return;
            }

            build.FilePath = path;
            var isSelected = false;
            Execute.OnUIThread(() =>
            {
                if (!IsSamePath(_currentBuild?.FilePath, path))
                {
                    return;
                }

                ApplyPlayerBuildSelections(build);
                _currentBuild = build;
                UpdateBuildDetailsAndFilter(build);
                isSelected = true;
            });

            if (isSelected)
            {
                _pathOfBuildingService.AddToPlanner(build, _includeInventorySlots, _includePassives, _includeSkills);
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Xml.XmlException)
        {
        }
    }

    /// <summary>
    /// Imports this instance.
    /// </summary>
    public async Task Import()
    {
        try
        {
            var text = ClipboardHelper.GetClipboardText();
            if (Uri.TryCreate(text, UriKind.Absolute, out var url))
            {
                var rawUri = new Uri($"https://pastebin.com/raw{url.AbsolutePath}");
                text = await _httpClient.GetStringAsync(rawUri);
            }

            if (await Initialize(text))
            {
                var selectedSKill = Skills.FirstOrDefault(s => s.Selected);
                if (selectedSKill != null)
                {
                    // Handled in BuildTimelineViewModel
                    await _eventAggregator.PublishOnUIThreadAsync(new SkillMessage() { Clear = true, Skill = selectedSKill.Skill });
                }
            }
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Warn(ex, "Could not import the build.");
        }
    }

    /// <summary>
    /// Opens the tree.
    /// </summary>
    public void OpenTree()
    {
        IsSkillTreeOpen = true;
    }

    /// <summary>
    /// Toggles this instance.
    /// </summary>
    public void Toggle()
    {
        IsVisible = !IsVisible;
    }

    /// <summary>
    /// Initializes the specified build value.
    /// </summary>
    /// <param name="buildValue">The build value.</param>
    /// <returns>
    /// Representing the asynchronous operation.
    /// </returns>
    public async Task<bool> Initialize(string buildValue)
    {
        if (string.IsNullOrEmpty(buildValue))
        {
            return false;
        }

        Build = null;

        try
        {
            await _pathOfBuildingService.InitializeAsync();
            Build = _pathOfBuildingService.Decode(buildValue);

            SkillTreeInformation.Clear();

            foreach (var tree in Build.SkillTrees.Reverse<SkillTreeInformation>())
            {
                SkillTreeInformation.Add(tree);
            }

            Ascendancy = Build.Ascendancy;

            // To notify that we are initialize.
            NotifyOfPropertyChange(nameof(Skills));
        }
        catch
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Opens the tree.
    /// </summary>
    public void OpenSelectedTree()
    {
        if (SelectedSkillTreeInformation != null && !string.IsNullOrEmpty(SelectedSkillTreeInformation.Url))
        {
            ProcessExtensions.OpenUrl(SelectedSkillTreeInformation.Url);
        }
    }

    /// <summary>
    /// Creates new build.
    /// </summary>
    public void NewBuild()
    {
        _settings.SelectedTab = SettingsTab.Audio;
        _eventAggregator.PublishOnUIThreadAsync(_settings);
    }

    public void OpenApplicationSettings()
    {
        IsPlannerSettingsOpen = false;
        _settings.SelectedTab = SettingsTab.AffixLens;
        _eventAggregator.PublishOnUIThreadAsync(_settings);
    }

    /// <summary>
    /// Opens the settings window on the Lurker Pro tab.
    /// </summary>
    public void OpenLurkerPro()
    {
        _settings.SelectedTab = SettingsTab.LurkerPro;
        _eventAggregator.PublishOnUIThreadAsync(_settings);
    }

    public void ShowBuildSelector()
    {
        _isSelectorOpen = true;
        IsPlannerSettingsOpen = false;
        NotifyOfPropertyChange(() => ActiveBuildContent);
        NotifyOfPropertyChange(() => IsBuildSelectorVisible);
    }

    internal void DismissBuildSelector()
    {
        IsOpen = false;
        DockingHelper.SetForeground();
    }

    public void ShowBuildDetails()
    {
        if (BuildDetails == null)
        {
            BuildDetails = CreateBuildDetails(_currentBuild);
            return;
        }

        _isSelectorOpen = false;
        NotifyOfPropertyChange(() => ActiveBuildContent);
        NotifyOfPropertyChange(() => IsBuildSelectorVisible);
    }

    private IDisposable BeginOverlayFilterApply()
    {
        if (!IsActive || !IsOpen)
        {
            return null;
        }

        var scope = new OverlayFilterApplyScope(this);
        Interlocked.Increment(ref _pendingOverlayFilterApplies);
        return scope;
    }

    private async Task ApplyFilterIfChanged(bool force = false, bool initiatedFromOverlay = false)
    {
        if (!_itemFilterService.ItemFilterEnabled || (!force && _itemFilterService.IsSelectedFilterCurrent))
        {
            return;
        }

        using var apply = initiatedFromOverlay ? BeginOverlayFilterApply() : null;
        try
        {
            await _itemFilterService.SaveFilter(_itemFilterService.SelectedBaseFilter, _itemFilterService.AdditionalFilter,
                debounce: initiatedFromOverlay);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.IO.IOException)
        {
        }
    }

    private async Task EnsureSelectedFilterUpToDate()
    {
        try
        {
            await _itemFilterService.SaveFilter(_itemFilterService.SelectedBaseFilter, _itemFilterService.AdditionalFilter, applyInGame: false);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.IO.IOException)
        {
        }
    }

    private readonly object _backgroundWorkLock = new();
    private Task _backgroundWork = Task.CompletedTask;

    private BuildDetailsViewModel CreateBuildDetails(Build build)
    {
        _itemFilterService.SetBuild(build);
        return new BuildDetailsViewModel(
            build,
            ShowBuildSelector,
            UpdatePlannerBuild,
            SaveWeaponClass,
            _itemFilterService,
            SettingsService,
            _playerService,
            _includeInventorySlots,
            _includePassives,
            _includeSkills,
            SelectGuideVariant,
            build?.IsImportedGuide == true ? token => RefreshGuideAsync(build, token) : null,
            BeginOverlayFilterApply)
        {
            IsBuildPlannerGuideDismissed = BuildDetails?.IsBuildPlannerGuideDismissed ?? false,
            PlannerBuildSelected = BuildDetails?.PlannerBuildSelected,
            IsSupportCardDismissed = BuildDetails?.IsSupportCardDismissed ?? false,
        };
    }

    private void UpdateBuildDetailsAndFilter(Build build, bool initiatedFromOverlay = false, bool forceApply = false)
    {
        var previousRule = _itemFilterService.BuildFilterRule;
        BuildDetails = CreateBuildDetails(build);
        if (forceApply || !string.Equals(previousRule, _itemFilterService.BuildFilterRule, StringComparison.Ordinal))
        {
            _ = ApplyFilterIfChanged(force: true, initiatedFromOverlay: initiatedFromOverlay);
        }
    }

    private void RefreshPlannerSelection()
    {
        var selected = _pathOfBuildingService.IsPlannerBuildSelected();
        Execute.OnUIThread(() => BuildDetails.PlannerBuildSelected = selected);
    }

    private void UpdatePlannerBuild(bool includeInventorySlots, bool includePassives, bool includeSkills)
    {
        _includeInventorySlots = includeInventorySlots;
        _includePassives = includePassives;
        _includeSkills = includeSkills;

        if (_currentBuild == null)
        {
            return;
        }

        var build = _currentBuild;
        var savePlayer = false;
        var player = _playerService.SettingsPlayer;
        if (IsSamePath(player.BuildPath, build.FilePath))
        {
            if (build.IsImportedGuide)
            {
                var variantId = build.SelectedSkillTree?.VariantId;
                if (player.MobalyticsVariantId != variantId)
                {
                    player.MobalyticsVariantId = variantId;
                    savePlayer = true;
                }
            }
            else
            {
                var index = build.SelectedSkillTree == build.DefaultSkillTree ? (int?)null : build.SelectedSkillTree?.Index;
                if (player.SkillTreeIndex != index)
                {
                    player.SkillTreeIndex = index;
                    savePlayer = true;
                }
            }
        }

        if (savePlayer)
        {
            _playerService.Save();
        }

        QueueBackgroundWork(() =>
        {
            if (ReferenceEquals(_currentBuild, build))
            {
                _pathOfBuildingService.AddToPlanner(build, includeInventorySlots, includePassives, includeSkills);
            }
        });
    }

    private void SaveWeaponClass(Build build, string weaponClass)
    {
        if (!ReferenceEquals(build, _currentBuild))
        {
            return;
        }

        var player = _playerService.SettingsPlayer;
        if (IsSamePath(player.BuildPath, build.FilePath))
        {
            player.BuildWeaponClass = weaponClass ?? string.Empty;
            _playerService.Save();
        }
    }

    private void ApplyPlayerBuildSelections(Build build)
    {
        var player = _playerService.SettingsPlayer;
        if (build == null || !IsSamePath(player.BuildPath, build.FilePath))
        {
            return;
        }

        if (build.IsImportedGuide)
        {
            _pathOfBuildingService.SelectGuideVariant(build, player.MobalyticsVariantId);
            return;
        }
        var index = player.SkillTreeIndex;
        if (index == null)
        {
            return;
        }

        var tree = build.SkillTrees.FirstOrDefault(t => t.Index == index);
        if (tree != null)
        {
            build.SelectedSkillTree = tree;
        }
    }

    private static bool IsSamePath(string leftPath, string rightPath)
    {
        if (string.IsNullOrWhiteSpace(leftPath) || string.IsNullOrWhiteSpace(rightPath))
        {
            return false;
        }

        try
        {
            leftPath = System.IO.Path.GetFullPath(leftPath);
            rightPath = System.IO.Path.GetFullPath(rightPath);
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException)
        {
        }

        return string.Equals(leftPath, rightPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Called when activating.
    /// </summary>
    protected override Task OnActivatedAsync(CancellationToken token)
    {
        _mouseLurker.MouseLeftButtonUp += MouseLurker_MouseLeftButtonUp;
        BuildSelector.BuildSelected += BuildSelector_BuildSelected;
        _playerService.PlayerChanged += PlayerService_PlayerChanged;
        _settings.PropertyChanged += Settings_PropertyChanged;
        ItemDataLoader.Default.CatalogChanged += OnCatalogChanged;
        BuildDetails?.RefreshCatalog();
        BuildDetails?.RefreshSupportCard();
        _buildWatcher.Watch(_currentBuild?.IsImportedGuide == true ? null : _playerService.SettingsPlayer.BuildPath);
        _plannerConfigWatcher.Watch(_pathOfBuildingService.PlannerConfigPath, watchForCreation: true);
        QueueBackgroundWork(RefreshPlannerSelection);
        if (View != null)
        {
            View.Deactivated += View_Deactivated;
        }

        return base.OnActivatedAsync(token);
    }

    private void OnCatalogChanged()
    {
        Execute.BeginOnUIThread(() =>
        {
            if (IsActive)
            {
                BuildDetails?.RefreshCatalog();
            }
        });
    }

    /// <summary>
    /// Handles the MouseLeftButtonUp event of the MouseLurker control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
    private void MouseLurker_MouseLeftButtonUp(object sender, EventArgs e)
    {
        // Drop releases received during an apply, even if it finishes before dispatch.
        if (Volatile.Read(ref _pendingOverlayFilterApplies) > 0)
        {
            return;
        }

        Execute.OnUIThread(() =>
        {
            if (Volatile.Read(ref _pendingOverlayFilterApplies) > 0 || IsPinned || View?.IsMouseOver == true)
            {
                return;
            }

            IsOpen = false;
        });
    }

    private sealed class OverlayFilterApplyScope(BuildViewModel owner) : IDisposable
    {
        private BuildViewModel _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            if (owner != null)
            {
                Interlocked.Decrement(ref owner._pendingOverlayFilterApplies);
            }
        }
    }

    /// <summary>
    /// Applies the saved overlay setting and refreshes the Patreon card.
    /// </summary>
    protected override void OnSettingsSaved(object sender, EventArgs e)
    {
        base.OnSettingsSaved(sender, e);
        Execute.BeginOnUIThread(() =>
        {
            if (!IsActive)
            {
                return;
            }

            if (!IsOverlayEnabled)
            {
                IsOpen = false;
                IsSkillTreeOpen = false;
            }

            RefreshOverlayVisibility();
            BuildDetails?.RefreshSupportCard();
            NotifyOfPropertyChange(nameof(PlayerHideoutAlertEnabled));
        });
    }

    /// <summary>
    /// Keeps the build overlay alert state synchronized with Notification Settings.
    /// </summary>
    private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.JoinHideoutEnabled))
        {
            NotifyOfPropertyChange(nameof(PlayerHideoutAlertEnabled));
        }
    }

    /// <summary>
    /// Called when deactivating.
    /// </summary>
    /// <param name="close">Inidicates whether this instance will be closed.</param>
    protected override Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        ItemDataLoader.Default.CatalogChanged -= OnCatalogChanged;
        _selectionVersion++;
        BuildSelector.CancelImport();
        BuildDetails?.CancelGuideRefresh();
        _mouseLurker.MouseLeftButtonUp -= MouseLurker_MouseLeftButtonUp;
        _playerService.PlayerChanged -= PlayerService_PlayerChanged;
        BuildSelector.BuildSelected -= BuildSelector_BuildSelected;
        _settings.PropertyChanged -= Settings_PropertyChanged;
        _buildWatcher.Dispose();
        _plannerConfigWatcher.Dispose();

        if (View != null)
        {
            View.Deactivated -= View_Deactivated;
        }

        if (close)
        {
            ActivePlayer.Dispose();
        }

        return base.OnDeactivateAsync(close, token);
    }

    /// <summary>
    /// Sets the window position.
    /// </summary>
    /// <param name="windowInformation">The window information.</param>
    protected override void SetWindowPosition(PoeWindowInformation windowInformation)
    {
        if (windowInformation == null)
        {
            return;
        }

        var bottomInset = BottomInsetAt1080p * windowInformation.Height / DefaultHeight;
        var availableWidth = windowInformation.Width - RightInset;
        var availableHeight = windowInformation.Height - bottomInset;

        Execute.OnUIThread(() =>
        {
            if (View == null || availableWidth <= 0 || availableHeight <= 0)
            {
                return;
            }

            var scale = Math.Min(SettingsService.TradebarScaling, Math.Min(availableWidth / OverlayWidth, availableHeight / OverlayHeight));
            var width = OverlayWidth * scale;
            var height = OverlayHeight * scale;

            ContentScale = ApplyAbsoluteScalingX(scale);
            View.Width = ApplyAbsoluteScalingX(width);
            View.Height = ApplyAbsoluteScalingY(height);
            View.Left = ApplyScalingX(windowInformation.Position.Right - RightInset - width);
            View.Top = ApplyScalingY(windowInformation.Position.Bottom - bottomInset - height);
        });
    }

    /// <summary>
    /// Called when an attached view's Loaded event fires.
    /// </summary>
    /// <param name="view">The view.</param>
    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        View.Deactivated -= View_Deactivated;
        View.Deactivated += View_Deactivated;
    }

    /// <summary>
    /// Builds the selector build selected.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void BuildSelector_BuildSelected(object sender, Build e)
    {
        SelectBuild(e);
        NotifyOfPropertyChange(() => HasNoBuildSelected);
        DockingHelper.SetForeground();
    }

    /// <summary>
    /// Handles the Deactivated event of the View control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.EventArgs"/> instance containing the event data.</param>
    private void View_Deactivated(object sender, System.EventArgs e)
    {
        ActivePlayer?.SelectionVisible = false;
        IsPlannerSettingsOpen = false;
    }

    /// <summary>
    /// Players the service player changed.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void PlayerService_PlayerChanged(object sender, Player e)
    {
        if (e != null && ReferenceEquals(_activePlayer, e))
        {
            return;
        }

        _activePlayer = e;
        _selectionVersion++;

        Execute.OnUIThread(() =>
        {
            BuildSelector.SetSelected(e?.BuildPath);
            _currentBuild = _buildService.Get(e?.BuildPath);
            if (_currentBuild != null)
            {
                _currentBuild.FilePath = e.BuildPath;
                ApplyPlayerBuildSelections(_currentBuild);
                var build = _currentBuild;
                QueueBackgroundWork(() =>
                {
                    if (ReferenceEquals(_currentBuild, build))
                    {
                        _pathOfBuildingService.AddToPlanner(build, _includeInventorySlots, _includePassives, _includeSkills);
                    }
                });
            }

            BuildDetails = CreateBuildDetails(_currentBuild);
            _buildWatcher.Watch(_currentBuild?.IsImportedGuide == true ? null : e?.BuildPath);
            NotifyOfPropertyChange(() => HasNoBuildSelected);
            _ = ApplyFilterIfChanged(e == null);
            DockingHelper.SetForeground();
        });
    }

    /// <summary>
    /// Sets the timeline settings.
    /// </summary>
    /// <param name="enabled">if set to <c>true</c> [enabled].</param>
    private void SetTimelineSettings(bool enabled)
    {
        if (!enabled)
        {
            _eventAggregator.PublishOnUIThreadAsync(new SkillMessage() { Clear = true });
        }

        SettingsService.TimelineEnabled = enabled;
        SettingsService.Save(false);

        foreach (var skill in Skills)
        {
            skill.SetSelectable(enabled);
        }

        foreach (var item in UniqueItems)
        {
            item.SetSelectable(enabled);
        }

        // Handled in ShellviewModel
        _eventAggregator.PublishOnUIThreadAsync(new SkillTimelineMessage() { IsVisible = enabled });
        foreach (var skillViewModel in Skills.Where(s => s.Selected))
        {
            _eventAggregator.PublishOnUIThreadAsync(new SkillMessage() { Skill = skillViewModel.Skill });
        }
    }

    #endregion
}
