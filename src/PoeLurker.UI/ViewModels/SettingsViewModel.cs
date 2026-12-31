//-----------------------------------------------------------------------
// <copyright file="SettingsViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Caliburn.Micro;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using PoeLurker.Core.Extensions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using PoeLurker.Patreon.Services;
using PoeLurker.UI.Helpers;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using TextCopy;
using Winook;

/// <summary>
/// Represents the settings view model.
/// </summary>
/// <seealso cref="PoeLurker.UI.ViewModels.Screen" />
public class SettingsViewModel : Screen
{
    #region Fields

    private static readonly string PoweredThankYou = "Thanks (This trade was powered by Poe Lurker)";
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly string LottieFileName = "LurckerIconSettings.json";
    private readonly SettingsService _settingService;
    private readonly ItemInspectionWindowService _itemInspectionWindow;
    private readonly HotkeyService _hotkeyService;
    private bool _modified;
    private string _blessingtext;
    private bool _needsUpdate;
    private bool _pledging;
    private bool _activated;
    private SettingsTab _selectedTab = SettingsTab.AffixLens;
    private int _itemAlertVolume;
    private int _joinHideoutVolume;
    private readonly PoeLurkerPatreonService _currentPatreonService;
    private readonly SoundService _soundService;
    private readonly SoundPreview _soundPreview = new();
    private readonly PoeLurkerUpdateManager _updateManager;
    private bool _isPushBulletOpen;
    private PushProviderViewModel _selectedPushprovider;
    private CancellationTokenSource _hotkeyCapture;
    private HotkeySettings _hotkeyDraft;
    private bool _hotkeyDraftModified;
    private MetroWindow _view;
    private readonly IEnumerable<string> _excludePropertyNames;
    private readonly WinookService _winookService;
    private readonly HttpClient _httpClient;
    private bool _refreshingItemCatalog;
    private string _itemCatalogStatus;
    private bool _sendingTradeTestWhisper;
    private string _tradeTestStatus;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsViewModel" /> class.
    /// </summary>
    /// <param name="windowManager">The window manager.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="hotkeyService">The key code service.</param>
    /// <param name="soundService">The sound service.</param>
    /// <param name="pushBulletService">
    /// <param name="pushHoverService">The pushHover service.</param>
    public SettingsViewModel(
        SettingsService settingsService,
        SoundService soundService,
        HotkeyService hotkeyService,
        PushBulletService pushBulletService,
        PushHoverService pushHoverService,
        WinookService winookService,
        PoeLurkerPatreonService patreonService,
        PoeLurkerUpdateManager updateManager,
        HttpClient httpClient,
        ItemInspectionWindowService itemInspectionWindow)
    {
        _currentPatreonService = patreonService;
        _updateManager = updateManager;
        _httpClient = httpClient;
        _winookService = winookService;
        _settingService = settingsService;
        _itemInspectionWindow = itemInspectionWindow;
        _hotkeyService = hotkeyService;
        _soundService = soundService;
        DisplayName = "Settings";
        _excludePropertyNames = GetExcludedPropertyNames();
        PropertyChanged += SettingsViewModel_PropertyChanged;

        PushProviders = [];
        var pushBulletViewModel = new PushProviderViewModel("Pushbullet", pushBulletService);
        var pushHoverViewModel = new PushProviderViewModel("Pushover", pushHoverService);
        PushProviders.Add(pushBulletViewModel);
        PushProviders.Add(pushHoverViewModel);
        SelectedPushProvider = pushHoverService.Enable ? pushHoverViewModel : pushBulletViewModel;

        SetupHotkeys();
    }

    #endregion

    #region Events

    /// <summary>
    /// Raises the Close event.
    /// </summary>
    public event EventHandler OnClose;

    #endregion

    #region Properties

    public bool CanRefreshItemCatalog => !_refreshingItemCatalog;

    public string ItemCatalogStatus => _itemCatalogStatus ?? $"Catalog version {ItemDataLoader.Default.Current.GamePatch}";

    /// <summary>
    /// Gets a value indicating whether HasHotkeys.
    /// </summary>
    public bool HasHotkeys => BuildViewHotkey.HasKeyCode || HideoutHotkey.HasKeyCode || KingsmarchHotkey.HasKeyCode;

    /// <summary>
    /// Gets the version.
    /// </summary>
    public string Version
    {
        get
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    /// <summary>
    /// Gets or Sets the PushBullet.
    /// </summary>
    public PushProviderViewModel SelectedPushProvider
    {
        get
        {
            return _selectedPushprovider;
        }

        set
        {
            _selectedPushprovider = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(() => PushProviderViewModel);
        }
    }

    /// <summary>
    /// Gets the push provider.
    /// </summary>
    public PropertyChangedBase PushProviderViewModel => SelectedPushProvider.GetViewModel();

    public HotkeyViewModel BuildViewHotkey { get; private set; }

    public HotkeyViewModel ItemInspectorHotkey { get; private set; }

    /// <summary>
    /// Gets or sets the main hot key.
    /// </summary>
    public HotkeyViewModel KingsmarchHotkey { get; set; }

    /// <summary>
    /// Gets or sets the main hot key.
    /// </summary>
    public HotkeyViewModel HideoutHotkey { get; set; }

    /// <summary>
    /// Gets or sets the PushProviders.
    /// </summary>
    public ObservableCollection<PushProviderViewModel> PushProviders { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this instance is character open.
    /// </summary>
    public bool IsPushBulletOpen
    {
        get
        {
            return _isPushBulletOpen;
        }

        set
        {
            _isPushBulletOpen = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether HasCustom sound for Item.
    /// </summary>
    public bool HasCustomItemSound => _soundService.HasCustomItemAlert();

    /// <summary>
    /// Gets or sets the selected tab.
    /// </summary>
    public SettingsTab SelectedTab
    {
        get
        {
            return _selectedTab;
        }

        set
        {
            _selectedTab = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets a value indicating whether this <see cref="SettingsViewModel"/> is saved.
    /// </summary>
    public bool Modified
    {
        get
        {
            return _modified;
        }

        private set
        {
            _modified = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets the animation file path.
    /// </summary>
    public string AnimationFilePath => AssetService.GetFilePath(LottieFileName);

    /// <summary>
    /// Gets the blessing text.
    /// </summary>
    public string BlessingText
    {
        get
        {
            return _blessingtext;
        }

        private set
        {
            _blessingtext = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the PoE 2 Divine ratio overlay is enabled.
    /// </summary>
    public bool DivineRatioEnabled
    {
        get => _settingService.DivineRatioEnabled;

        set
        {
            _settingService.DivineRatioEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    public bool IncomingTradeEnabled
    {
        get => _settingService.IncomingTradeEnabled;
        set
        {
            _settingService.IncomingTradeEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    public bool OutgoingTradeEnabled
    {
        get => _settingService.OutgoingTradeEnabled;
        set
        {
            _settingService.OutgoingTradeEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    public bool AutoWhisperEnabled
    {
        get => _settingService.AutoWhisperEnabled;
        set
        {
            _settingService.AutoWhisperEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    internal Func<Task<string>> SendTradeTestWhisper { get; set; }

    public bool CanTestTradeBar => !_sendingTradeTestWhisper;

    public string TradeTestStatus
    {
        get => _tradeTestStatus;
        private set => Set(ref _tradeTestStatus, value);
    }

    public async Task TestTradeBar()
    {
        if (!CanTestTradeBar)
        {
            return;
        }

        _sendingTradeTestWhisper = true;
        NotifyOfPropertyChange(nameof(CanTestTradeBar));
        TradeTestStatus = string.Empty;
        try
        {
            TradeTestStatus = SendTradeTestWhisper == null
                ? "Enter the game with an active character to send a test whisper."
                : await SendTradeTestWhisper();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not send a test trade whisper.");
            TradeTestStatus = "The test whisper could not be sent.";
        }
        finally
        {
            _sendingTradeTestWhisper = false;
            NotifyOfPropertyChange(nameof(CanTestTradeBar));
        }
    }

    public bool FactionWarEnabled
    {
        get => _settingService.FactionWarEnabled;
        set
        {
            _settingService.FactionWarEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    public bool ShowBulbOverlaysInAllAreas
    {
        get => _settingService.ShowBulbOverlaysInAllAreas;
        set
        {
            _settingService.ShowBulbOverlaysInAllAreas = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the color of the lifebar.
    /// </summary>
    public Color LifebarColor
    {
        get
        {
            return (Color)ColorConverter.ConvertFromString(_settingService.LifeForeground);
        }

        set
        {
            _settingService.LifeForeground = value.ToString();
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the tradebar scaling.
    /// </summary>
    public double TradebarScaling
    {
        get
        {
            return _settingService.UiScaling;
        }

        set
        {
            _settingService.UiScaling = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [show startup animation].
    /// </summary>
    public bool CenteredUI
    {
        get
        {
            return _settingService.CentredUI;
        }

        set
        {
            _settingService.CentredUI = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets a value indicating whether this <see cref="SettingsViewModel"/> is connected.
    /// </summary>
    public bool NotConnected
    {
        get
        {
            return !_settingService.ConnectedToPatreon;
        }
    }

    /// <summary>
    /// Gets the patreon identifier.
    /// </summary>
    public string PatreonId => _currentPatreonService.PatreonId;

    /// <summary>
    /// Gets or sets a value indicating whether this <see cref="SettingsViewModel"/> is pledging.
    /// </summary>
    public bool Pledging
    {
        get
        {
            return _pledging;
        }

        set
        {
            _pledging = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(NotPledging));
            NotifyOfPropertyChange(nameof(ConnectedWithoutPledging));
        }
    }

    /// <summary>
    /// Gets a value indicating whether [not pledgin].
    /// </summary>
    public bool NotPledging => !Pledging;

    /// <summary>
    /// Gets a value indicating whether [connected without pledge].
    /// </summary>
    public bool ConnectedWithoutPledging => !NotConnected && NotPledging;

    /// <summary>
    /// Gets or sets a value indicating whether [needs update].
    /// </summary>
    public bool NeedsUpdate
    {
        get
        {
            return _needsUpdate;
        }

        set
        {
            _needsUpdate = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [dashboard enabled].
    /// </summary>
    public bool DashboardEnabled
    {
        get
        {
            return _settingService.DashboardEnabled;
        }

        set
        {
            _settingService.DashboardEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    public string BusyMessage
    {
        get => _settingService.BusyMessage;
        set
        {
            _settingService.BusyMessage = value;
            NotifyOfPropertyChange();
        }
    }

    public string StillInterestedMessage
    {
        get => _settingService.StillInterestedMessage;
        set
        {
            _settingService.StillInterestedMessage = value;
            NotifyOfPropertyChange();
        }
    }

    public string SoldMessage
    {
        get => _settingService.SoldMessage;
        set
        {
            _settingService.SoldMessage = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the thank you message.
    /// </summary>
    public string ThankYouMessage
    {
        get
        {
            return _settingService.ThankYouMessage;
        }

        set
        {
            _settingService.ThankYouMessage = value;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(() => IsThankYouDifferent);
        }
    }

    public bool IsThankYouDifferent => !string.Equals(ThankYouMessage, PoweredThankYou, StringComparison.InvariantCultureIgnoreCase);

    public bool AffixLensEnabled
    {
        get => _settingService.AffixLensEnabled;
        set
        {
            if (_settingService.AffixLensEnabled != value)
            {
                _settingService.AffixLensEnabled = value;
                NotifyOfPropertyChange();
            }
        }
    }

    public bool CanResetItemInspectorPosition => _itemInspectionWindow.CanResetPosition;

    public Task ResetItemInspectorPosition() => _itemInspectionWindow.ResetPositionAsync();

    public bool AffixLensStreamerMode
    {
        get => _settingService.AffixLensStreamerMode;
        set => _settingService.AffixLensStreamerMode = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether [alert enabled].
    /// </summary>
    public bool ItemAlertEnabled
    {
        get
        {
            return _settingService.ItemAlertEnabled;
        }

        set
        {
            _settingService.ItemAlertEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the item alert resistance threshold in percent.
    /// </summary>
    public int ItemAlertResistanceThreshold
    {
        get
        {
            return ToPercent(_settingService.ItemAlertResistanceThreshold);
        }

        set
        {
            var percent = SnapThresholdPercent(value);
            if (percent == ItemAlertResistanceThreshold)
            {
                return;
            }

            _settingService.ItemAlertResistanceThreshold = percent / 100.0;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(CanResetItemAlertThresholds));
        }
    }

    /// <summary>
    /// Gets or sets the item alert life threshold in percent.
    /// </summary>
    public int ItemAlertLifeThreshold
    {
        get
        {
            return ToPercent(_settingService.ItemAlertLifeThreshold);
        }

        set
        {
            var percent = SnapThresholdPercent(value);
            if (percent == ItemAlertLifeThreshold)
            {
                return;
            }

            _settingService.ItemAlertLifeThreshold = percent / 100.0;
            NotifyOfPropertyChange();
            NotifyOfPropertyChange(nameof(CanResetItemAlertThresholds));
        }
    }

    /// <summary>
    /// Gets a value indicating whether the item alert thresholds can be reset.
    /// </summary>
    public bool CanResetItemAlertThresholds
        => ItemAlertResistanceThreshold != DefaultResistanceThresholdPercent || ItemAlertLifeThreshold != DefaultLifeThresholdPercent;

    private static int DefaultResistanceThresholdPercent => ToPercent(ItemScoreOptions.DefaultResistanceThreshold);

    private static int DefaultLifeThresholdPercent => ToPercent(ItemScoreOptions.DefaultLifeThreshold);

    /// <summary>
    /// Gets or sets a value indicating whether [join hideout enabled].
    /// </summary>
    public bool JoinHideoutEnabled
    {
        get
        {
            return _settingService.JoinHideoutEnabled;
        }

        set
        {
            _settingService.JoinHideoutEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [alert enabled].
    /// </summary>
    public bool SearchEnabled
    {
        get
        {
            return _settingService.SearchEnabled;
        }

        set
        {
            _settingService.SearchEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [debug enabled].
    /// </summary>
    public bool DebugEnabled
    {
        get
        {
            return _settingService.DebugEnabled;
        }

        set
        {
            _settingService.DebugEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the alert volume.
    /// </summary>
    public int ItemAlertVolume
    {
        get
        {
            return _itemAlertVolume;
        }

        set
        {
            _itemAlertVolume = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the join hideout volume.
    /// </summary>
    public int JoinHideoutVolume
    {
        get
        {
            return _joinHideoutVolume;
        }

        set
        {
            _joinHideoutVolume = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [always visible].
    /// </summary>
    public bool AlwaysVisible
    {
        get
        {
            return !_settingService.HideInBackground;
        }

        set
        {
            _settingService.HideInBackground = !value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [delete item enabled].
    /// </summary>
    public bool DeleteItemEnabled
    {
        get
        {
            return _settingService.DeleteItemEnabled;
        }

        set
        {
            _settingService.DeleteItemEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [vulkan renderer].
    /// </summary>
    public bool VulkanRenderer
    {
        get
        {
            return _settingService.VulkanRenderer;
        }

        set
        {
            _settingService.VulkanRenderer = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [show release note].
    /// </summary>
    public bool ShowReleaseNote
    {
        get
        {
            return _settingService.ShowReleaseNote;
        }

        set
        {
            _settingService.ShowReleaseNote = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [synchronize build].
    /// </summary>
    public bool SyncBuild
    {
        get
        {
            return _settingService.SyncBuild;
        }

        set
        {
            _settingService.SyncBuild = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [hideout enabled].
    /// </summary>
    public bool HideoutEnabled
    {
        get
        {
            return _settingService.HideoutEnabled;
        }

        set
        {
            _settingService.HideoutEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets whether the Build View overlay is enabled.
    /// </summary>
    public bool BuildViewEnabled
    {
        get => _settingService.BuildViewEnabled;
        set
        {
            _settingService.BuildViewEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [hideout enabled].
    /// </summary>
    public bool KingsmarchEnabled
    {
        get
        {
            return _settingService.KingsmarchEnabled;
        }

        set
        {
            _settingService.KingsmarchEnabled = value;
            NotifyOfPropertyChange();
        }
    }

    #endregion

    #region Methods

    public async Task RefreshItemCatalog()
    {
        if (!CanRefreshItemCatalog)
        {
            return;
        }

        _refreshingItemCatalog = true;
        _itemCatalogStatus = "Checking for item data…";
        NotifyOfPropertyChange(nameof(CanRefreshItemCatalog));
        NotifyOfPropertyChange(nameof(ItemCatalogStatus));

        try
        {
            var result = await ItemDataLoader.Default.RefreshAsync(_httpClient);
            var version = ItemDataLoader.Default.Current.GamePatch;
            _itemCatalogStatus = result switch
            {
                ItemDataLoader.RefreshResult.Updated => $"Catalog {version} loaded. Use Apply in the filter editor to reload your filter.",
                ItemDataLoader.RefreshResult.SessionOnly => $"Catalog {version} loaded for this session. Use Apply in the filter editor to reload your filter.",
                ItemDataLoader.RefreshResult.Unchanged => $"Catalog {version} is up to date.",
                ItemDataLoader.RefreshResult.Older => $"The branch catalog is older. Still using {version}.",
                ItemDataLoader.RefreshResult.Failed => $"Could not refresh item data. Still using {version}.",
                _ => null,
            };
        }
        finally
        {
            _refreshingItemCatalog = false;
            NotifyOfPropertyChange(nameof(ItemCatalogStatus));
            NotifyOfPropertyChange(nameof(CanRefreshItemCatalog));
        }
    }

    private void OnItemCatalogChanged()
    {
        Execute.BeginOnUIThread(() =>
        {
            if (IsActive && _itemCatalogStatus == null)
            {
                NotifyOfPropertyChange(nameof(ItemCatalogStatus));
            }
        });
    }

    public async Task SetPowered()
    {
        ThankYouMessage = PoweredThankYou;
        await SaveSettingsAsync(saveHotkeys: false);
    }

    /// <summary>
    /// Clears the shortcuts on the Overlays tab.
    /// </summary>
    public async Task ResetHotkeys()
    {
        var result = await ShowMessage("Reset hotkeys?", "This clears the shortcuts on this tab when you save.", MessageDialogStyle.AffirmativeAndNegative);
        if (result != MessageDialogResult.Affirmative)
        {
            return;
        }

        BuildViewHotkey.Remove();
        HideoutHotkey.Remove();
        KingsmarchHotkey.Remove();
    }

    /// <summary>
    /// Set the tab index to lurker pro.
    /// </summary>
    public void OpenLurkerPro()
    {
        SelectedTab = SettingsTab.LurkerPro;
    }

    /// <summary>
    /// Opens the logs.
    /// </summary>
    public void OpenLogs()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folderName = Path.Combine(localAppData, "PoeLurker", $"app-{Version}/logs");

        if (Directory.Exists(folderName))
        {
            ProcessExtensions.OpenUrl(folderName);
        }
    }

    /// <summary>
    /// Opens the discord.
    /// </summary>
    public void OpenDiscord()
        => OpenUrl("https://discord.com/invite/hQERv7K");

    /// <summary>
    /// Opens the patreon.
    /// </summary>
    public void OpenPatreon()
        => OpenUrl("https://www.patreon.com/poelurker");

    /// <summary>
    /// Activates the window.
    /// </summary>
    public void ActivateWindow()
    {
        if (_view == null)
        {
            return;
        }

        _view.WindowState = WindowState.Normal;
        _view.Activate();
    }

    private async Task<(KeyCode Key, Modifiers Modifier)?> GetNextKeyCode(Hotkey edited, string description)
    {
        if (_hotkeyCapture != null)
        {
            return null;
        }

        using var capture = new CancellationTokenSource();
        _hotkeyCapture = capture;
        try
        {
            var controller = await DialogCoordinator.Instance.ShowProgressAsync(this, description,
                "Press a key with optional Ctrl, Alt, or Shift. Press Esc to cancel.");
            controller.SetIndeterminate();

            (KeyCode Key, Modifiers Modifier, bool HasWindowsModifier) key;
            try
            {
                key = await _winookService.GetNextKeyAsync(capture.Token);
            }
            finally
            {
                if (!capture.IsCancellationRequested)
                {
                    await controller.CloseAsync();
                }
            }

            if (capture.IsCancellationRequested || key.Key == KeyCode.Escape)
            {
                return null;
            }

            var error = key.HasWindowsModifier
                ? "Use only Ctrl, Alt, or Shift as a modifier."
                : Hotkey.GetAssignmentError(key.Key, key.Modifier);
            if (error == null && _hotkeyDraft.FindConflict(edited, key.Key, key.Modifier) != null)
            {
                error = "That shortcut is already assigned to another action.";
            }

            if (error != null)
            {
                await ShowMessage("Shortcut unavailable", error, null);
                return null;
            }

            return (key.Key, key.Modifier);
        }
        catch (OperationCanceledException) when (capture.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _hotkeyCapture = null;
        }
    }

    /// <summary>
    /// Select the good item sound.
    /// </summary>
    public void SelectItemSound()
    {
        CustomSoundPicker.Toggle(SoundService.ItemAlertFileName, _soundPreview.Stop);
        NotifyOfPropertyChange(nameof(HasCustomItemSound));
    }

    /// <summary>
    /// Gets the patreon identifier.
    /// </summary>
    public Task GetPatreonId()
    {
        if (string.IsNullOrEmpty(PatreonId))
        {
            return Task.CompletedTask;
        }

        return ClipboardService.SetTextAsync(PatreonId);
    }

    /// <summary>
    /// Updates this instance.
    /// </summary>
    public async Task Update()
    {
        await ShowProgress("Hold on", "Updating...", () => _updateManager.Update());
    }

    /// <summary>
    /// Logins to patreon.
    /// </summary>
    public async Task LoginToPatreon()
    {
        await _currentPatreonService.CheckPledgeStatus();
        Pledging = _currentPatreonService.Pledging;

        if (!Pledging)
        {
            await _currentPatreonService.LoginAsync();
            await _currentPatreonService.CheckPledgeStatus();
            Pledging = _currentPatreonService.Pledging;
        }

        if (Pledging)
        {
            await NotifyPledged();
        }
    }

    private async Task NotifyPledged()
    {
        BlessingText = "A blessing I can’t deny";
        SearchEnabled = true;
        DashboardEnabled = true;
        _settingService.ConnectedToPatreon = true;
        await SaveSettingsAsync(saveHotkeys: false);
        NotifyOfPropertyChange(() => NotConnected);
    }

    /// <summary>
    /// Saves the settings.
    /// </summary>
    public Task SaveSettings() => SaveSettingsAsync(saveHotkeys: true);

    private async Task SaveSettingsAsync(bool saveHotkeys)
    {
        var draft = _hotkeyDraft;
        try
        {
            await ShowProgress("Hold on", "Saving settings...", () => Task.Run(() =>
            {
                _settingService.Save();
                if (saveHotkeys)
                {
                    _hotkeyService.Save(draft);
                }
            }));
            if (saveHotkeys)
            {
                _hotkeyDraftModified = false;
            }

            Modified = _hotkeyDraftModified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not save settings.");
            await ShowMessage("Settings could not be saved", "Your pending changes are still available. Try saving again.", null);
        }
    }

    /// <summary>
    /// Resets the item alert thresholds to their defaults.
    /// </summary>
    public void ResetItemAlertThresholds()
    {
        ItemAlertResistanceThreshold = DefaultResistanceThresholdPercent;
        ItemAlertLifeThreshold = DefaultLifeThresholdPercent;
    }

    /// <summary>
    /// Pledges this instance.
    /// </summary>
    public async Task Pledge()
    {
        if (Keyboard.IsKeyDown(Key.LeftCtrl))
        {
            await GetPatreonId();

            return;
        }

        OpenUrl("https://www.patreon.com/poelurker");
    }

    /// <summary>
    /// Open push bullet flyout.
    /// </summary>
    public void OpenPushBullet()
    {
        IsPushBulletOpen = true;
    }

    /// <summary>
    /// Called when an attached view's Loaded event fires.
    /// </summary>
    /// <param name="view">The view.</param>
    protected override void OnViewLoaded(object view)
    {
        _view = view as MetroWindow;
        ActivateWindow();
        base.OnViewLoaded(view);
    }

    /// <summary>
    /// Called when deactivating.
    /// </summary>
    /// <param name="close">Inidicates whether this instance will be closed.</param>
    protected override async Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        ItemDataLoader.Default.CatalogChanged -= OnItemCatalogChanged;
        _settingService.AffixLensStreamerModeChanged -= OnAffixLensStreamerModeChanged;
        _itemInspectionWindow.OpenStateChanged -= OnItemInspectorOpenStateChanged;
        _soundPreview.Stop();
        if (close)
        {
            _hotkeyCapture?.Cancel();
            _activated = false;
            SetupHotkeys();
            Refresh();
            _settingService.Save();
            OnClose?.Invoke(this, EventArgs.Empty);
            SelectedTab = SettingsTab.AffixLens;
            Modified = false;
        }

        await base.OnDeactivateAsync(close, token);
    }

    /// <summary>
    /// Called when activating.
    /// </summary>
    protected override async Task OnActivatedAsync(CancellationToken token)
    {
        _settingService.AffixLensStreamerModeChanged += OnAffixLensStreamerModeChanged;
        _itemInspectionWindow.OpenStateChanged += OnItemInspectorOpenStateChanged;
        NotifyOfPropertyChange(nameof(HasCustomItemSound));
        ItemAlertVolume = (int)Math.Round(_settingService.ItemAlertVolume * 100);
        NotifyOfPropertyChange(nameof(ItemAlertEnabled));
        NotifyOfPropertyChange(nameof(AffixLensEnabled));
        NotifyOfPropertyChange(nameof(AffixLensStreamerMode));
        NotifyOfPropertyChange(nameof(CanResetItemInspectorPosition));
        NotifyOfPropertyChange(nameof(ItemAlertResistanceThreshold));
        NotifyOfPropertyChange(nameof(ItemAlertLifeThreshold));
        NotifyOfPropertyChange(nameof(CanResetItemAlertThresholds));
        JoinHideoutVolume = (int)(_settingService.JoinHideoutVolume * 100);
        NeedsUpdate = await _updateManager.CheckForUpdate();

        if (_settingService.ConnectedToPatreon)
        {
            try
            {
                await _currentPatreonService.CheckPledgeStatus();
                token.ThrowIfCancellationRequested();

                Pledging = _currentPatreonService.Pledging;
                if (Pledging)
                {
                    BlessingText = "A blessing I can’t deny";
                }
                else
                {
                    SearchEnabled = false;
                    DashboardEnabled = false;
                    _settingService.ConnectedToPatreon = false;
                    _settingService.Save();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.Warn(ex, "Could not check pledge status.");
            }
        }

        _activated = true;

        await base.OnActivatedAsync(token);
        ItemDataLoader.Default.CatalogChanged += OnItemCatalogChanged;
        NotifyOfPropertyChange(nameof(ItemCatalogStatus));
    }

    private void OnAffixLensStreamerModeChanged(object sender, EventArgs e) =>
        NotifyOfPropertyChange(nameof(AffixLensStreamerMode));

    private void OnItemInspectorOpenStateChanged(object sender, EventArgs e) =>
        NotifyOfPropertyChange(nameof(CanResetItemInspectorPosition));

    private static int ToPercent(double value)
    {
        return (int)Math.Round(value * 100);
    }

    private static int SnapThresholdPercent(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        return (int)Math.Round(clamped / 5.0, MidpointRounding.AwayFromZero) * 5;
    }

    /// <summary>
    /// Get the excluded property name for PropertyChanged event.
    /// </summary>
    /// <returns>The list of property names.</returns>
    private IEnumerable<string> GetExcludedPropertyNames()
    {
        return new List<string>()
        {
            nameof(PushProviderViewModel),
            nameof(SelectedPushProvider),
            nameof(IsPushBulletOpen),
            nameof(Modified),
            nameof(SelectedTab),
            nameof(IsActive),
            nameof(NeedsUpdate),
            nameof(CanRefreshItemCatalog),
            nameof(CanResetItemInspectorPosition),
            nameof(ItemCatalogStatus),
            nameof(CanTestTradeBar),
            nameof(TradeTestStatus),
        };
    }

    /// <summary>
    /// Setups the hotkeys.
    /// </summary>
    private void SetupHotkeys()
    {
        _hotkeyDraft = _hotkeyService.CreateDraft();
        _hotkeyDraftModified = false;
        var draft = _hotkeyDraft;
        BuildViewHotkey = CreateHotkeyEditor("Build View", draft.BuildView);
        ItemInspectorHotkey = CreateHotkeyEditor("Toggle Item Inspector", draft.ItemInspector);
        KingsmarchHotkey = CreateHotkeyEditor("Kingsmarch", draft.JoinKingsmarch);
        HideoutHotkey = CreateHotkeyEditor("Hideout", draft.JoinHideout);
    }

    private HotkeyViewModel CreateHotkeyEditor(string name, Hotkey hotkey)
    {
        var editor = new HotkeyViewModel(name, hotkey, GetNextKeyCode);
        editor.PropertyChanged += Hotkey_PropertyChanged;
        return editor;
    }

    /// <summary>
    /// Handles the PropertyChanged event of the Hotkey control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.ComponentModel.PropertyChangedEventArgs"/> instance containing the event data.</param>
    private void Hotkey_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HotkeyViewModel.KeyCode) or nameof(HotkeyViewModel.Modifier))
        {
            _hotkeyDraftModified = true;
            NotifyOfPropertyChange(() => HasHotkeys);
            Modified = true;
        }
    }

    /// <summary>
    /// Handles the PropertyChanged event of the SettingsViewModel control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.ComponentModel.PropertyChangedEventArgs"/> instance containing the event data.</param>
    private void SettingsViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_excludePropertyNames.Contains(e.PropertyName))
        {
            if (!_activated)
            {
                return;
            }

            Logger.Trace($"Modifed: {e.PropertyName}");
            Modified = true;
        }

        if (e.PropertyName == nameof(ItemAlertVolume))
        {
            _settingService.ItemAlertVolume = (float)ItemAlertVolume / 100;
            if (_activated)
            {
                _ = _soundPreview.PlayAsync(() => _soundService.PlayItemAlert(_settingService.ItemAlertVolume));
            }
        }
        else if (e.PropertyName == nameof(JoinHideoutVolume))
        {
            _settingService.JoinHideoutVolume = (float)JoinHideoutVolume / 100;
            if (_activated)
            {
                _ = _soundPreview.PlayAsync(() =>
                {
                    _soundService.PlayJoinHideout(_settingService.JoinHideoutVolume);
                    return null;
                });
            }
        }
    }

    /// <summary>
    /// Shows the progress.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message.</param>
    /// <param name="action">The action.</param>
    private async Task ShowProgress(string title, string message, Func<Task> action)
    {
        var coordinator = DialogCoordinator.Instance;
        var controller = await coordinator.ShowProgressAsync(this, title, message);
        controller.SetIndeterminate();

        try
        {
            await action();
        }
        finally
        {
            await controller.CloseAsync();
        }
    }

    /// <summary>
    /// Shows the message.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message.</param>
    /// <param name="style">The style.</param>
    /// <returns>The result.</returns>
    private Task<MessageDialogResult> ShowMessage(string title, string message, MessageDialogStyle? style)
    {
        var coordinator = DialogCoordinator.Instance;
        if (style.HasValue)
        {
            return coordinator.ShowMessageAsync(this, title, message, style.Value);
        }
        else
        {
            return coordinator.ShowMessageAsync(this, title, message);
        }
    }

    private void OpenUrl(string url)
        => ProcessExtensions.OpenUrl(url);

    #endregion
}
