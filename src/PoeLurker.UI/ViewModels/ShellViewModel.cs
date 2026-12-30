//-----------------------------------------------------------------------
// <copyright file="ShellViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Caliburn.Micro;
using Microsoft.Extensions.Logging;
using PoeLurker.Core;
using PoeLurker.Core.Extensions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Events;
using PoeLurker.Patreon.Models;
using PoeLurker.Patreon.Services;
using PoeLurker.UI.Helpers;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using ProcessLurker;
using Winook;

/// <summary>
/// Represents the SHellViewModel.
/// </summary>
public class ShellViewModel : Conductor<Screen>.Collection.AllActive, IViewAware, IHandle<Screen>, IHandle<SkillTimelineMessage>
{
    #region Fields

    private readonly PoeLurkerPatreonService PatreonService = new();
    private readonly PoeLurkerUpdateManager _updateManager;
    private readonly ILogger<ShellViewModel> _logger;
    private readonly WinookService _winookService;
    private readonly SoundService _soundService;
    private readonly SimpleContainer _container;
    private ProcessService _processLurker;
    private GameSession _session;
    private readonly ItemFilterFiles _filterFiles;
    private readonly BuildService _buildService;
    private bool _overlaysStarted;
    private BuildTimelineViewModel _skillTimelineOverlay;
    private TradebarViewModel _incomingTradeBarOverlay;
    private OutgoingbarViewModel _outgoingTradeBarOverlay;
    private readonly SemaphoreSlim _tradeBarRefresh = new(1);
    private PopupViewModel _popup;
    private ItemInspectionViewModel _itemInspection;
    private ItemInspectionStreamViewModel _itemInspectionStream;
    private ManaBulbViewModel _manaBulbOverlay;
    private HideoutViewModel _hideoutOverlay;
    private readonly SettingsService _settingsService;
    private readonly HotkeyService _keyCodeService;
    private AfkService _afkService;
    private readonly SettingsViewModel _settingsViewModel;
    private BuildViewModel _buildViewModel;
    private HelpViewModel _helpOverlay;
    private readonly IEventAggregator _eventAggregator;
    private bool _startWithWindows;
    private bool _needUpdate;
    private bool _showUpdateSuccess;
    private bool _closing;
    private bool _isUpdating;
    private Task _openingTask;
    private readonly IWindowManager _windowManager;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ShellViewModel" /> class.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="keyCodeService">The key code service.</param>
    /// <param name="buildService">The build service.</param>
    /// <param name="settingsViewModel">The settings view model.</param>
    /// <param name="soundService">The sound service.</param>
    /// <param name="eventAggregator">The event aggregator.</param>
    public ShellViewModel(
        SimpleContainer container,
        SettingsService settingsService,
        HotkeyService keyCodeService,
        SoundService soundService,
        WinookService winookService,
        SettingsViewModel settingsViewModel,
        PathOfBuildingService pathOfBuildingService,
        IEventAggregator eventAggregator,
        IWindowManager windowManager,
        PoeLurkerUpdateManager updateManager,
        ItemFilterFiles filterFiles,
        BuildService buildService,
        ILoggerFactory loggerFactory)
    {
        _windowManager = windowManager;
        _updateManager = updateManager;
        _filterFiles = filterFiles;
        _buildService = buildService;
        _logger = loggerFactory.CreateLogger<ShellViewModel>();
        _winookService = winookService;
        _soundService = soundService;
        _eventAggregator = eventAggregator;
        _settingsService = settingsService;
        _keyCodeService = keyCodeService;
        _container = container;
        _settingsViewModel = settingsViewModel;
        _settingsViewModel.SendTradeTestWhisper = SendTradeTestWhisperAsync;

        _openingTask = WaitForPoe();
        _ = ObserveAsync(pathOfBuildingService.InitializeAsync(), "initialize the build planner");
        StartWithWindows = File.Exists(ShortcutFilePath);
        _settingsService.OnSave += SettingsService_OnSave;
        _settingsService.MapEnabledChanged += SettingsService_MapEnabledChanged;
        _settingsService.AffixLensEnabledChanged += SettingsService_AffixLensSettingsChanged;
        _settingsService.AffixLensStreamerModeChanged += SettingsService_AffixLensSettingsChanged;
        if (settingsService.FirstLaunch)
        {
            if (StartWithWindows)
            {
                // RefreshShortcut
                File.Delete(ShortcutFilePath);
                CreateLink();
            }

            settingsService.FirstLaunch = false;
            _showUpdateSuccess = true;
            settingsService.Save(false);

            if (settingsService.ShowReleaseNote)
            {
                ProcessExtensions.OpenUrl("https://github.com/C1rdec/Poe-Lurker/releases/latest");
            }
        }

        _eventAggregator.SubscribeOnUIThread(this);
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets the command.
    /// </summary>
    public DoubleClickCommand ShowSettingsCommand => new(async () =>
    {
        try
        {
            await ShowSettings();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not open settings.");
        }
    });

    /// <summary>
    /// Gets or sets a value indicating whether [start with windows].
    /// </summary>
    public bool StartWithWindows
    {
        get
        {
            return _startWithWindows;
        }

        set
        {
            _startWithWindows = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [need update].
    /// </summary>
    public bool NeedUpdate
    {
        get
        {
            return _needUpdate;
        }

        set
        {
            _needUpdate = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets the name of the shortcut.
    /// </summary>
    public string ShortcutName => "PoeLurker.lnk";

    /// <summary>
    /// Gets the application data folder path.
    /// </summary>
    public string ApplicationDataFolderPath => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>
    /// Gets the startup folder path.
    /// </summary>
    public string StartupFolderPath => Path.Combine(ApplicationDataFolderPath, @"Microsoft\Windows\Start Menu\Programs\Startup");

    /// <summary>
    /// Gets the shortcut file path.
    /// </summary>
    public string ShortcutFilePath => Path.Combine(StartupFolderPath, ShortcutName);

    /// <summary>
    /// Gets the version.
    /// </summary>
    public string Version => GetAssemblyVersion();

    #endregion

    #region Methods

    protected override async void OnViewLoaded(object view)
    {
        try
        {
            await Task.Delay(200);
            await _winookService.InstallAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not initialize the settings hotkey hook.");
        }

        await ObserveAsync(RefreshItemInspectionModeAsync(), "open the Affix Lens stream window");
    }

    /// <summary>
    /// Closes this instance.
    /// </summary>
    public void Close()
    {
        Application.Current.Shutdown();
    }

    /// <summary>
    /// Creates the short cut.
    /// </summary>
    public void CreateShortCut()
    {
        if (File.Exists(ShortcutFilePath))
        {
            File.Delete(ShortcutFilePath);
        }
        else
        {
            CreateLink();
        }

        StartWithWindows = !StartWithWindows;
    }

    /// <summary>
    /// When the system tray opens.
    /// </summary>
    public void OnTrayOpen()
    {
        // Hide mana overlay for 10s
        var message = new ManaBulbMessage()
        {
            NeedToHide = true,
        };

        _eventAggregator.PublishOnUIThreadAsync(message);
    }
    /// <summary>
    /// Updates this instance.
    /// </summary>
    public async Task Update()
    {
        var updateWindow = new UpdateWindowViewModel();
        await _windowManager.ShowWindowAsync(updateWindow);
        await UpdateAsync(updateWindow);
    }

    private async Task UpdateAsync(UpdateWindowViewModel updateWindow)
    {
        if (_isUpdating)
        {
            await updateWindow.TryCloseAsync();
            return;
        }

        _isUpdating = true;

        try
        {
            await _updateManager.Update(updateWindow.ReportProgress, () =>
            {
                _closing = true;
                CleanUp();
            });
        }
        finally
        {
            await updateWindow.TryCloseAsync();
            _isUpdating = false;
        }
    }

    /// <summary>
    /// Shows the settings.
    /// </summary>
    public async Task ShowSettings()
    {
        _buildService.Get();

        if (_settingsViewModel.IsActive)
        {
            _settingsViewModel.ActivateWindow();
            return;
        }

        //await ActivateItemAsync(_settingsViewModel);
        await _windowManager.ShowWindowAsync(_settingsViewModel);
    }

    /// <summary>
    /// Desactivate the item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="close">if set to <c>true</c> [close].</param>
    public Task DeactivateItemAsync(Screen item)
    {
        if (item != null && item.IsActive)
        {
            return Execute.OnUIThreadAsync(() => item.TryCloseAsync());
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Creates the link.
    /// </summary>
    private void CreateLink()
    {
        var link = (IShellLink)new ShellLink();
        link.SetDescription("PoeLurker");
        link.SetPath(Path.ChangeExtension(Assembly.GetExecutingAssembly().Location, ".exe"));
        var file = (IPersistFile)link;
        file.Save(ShortcutFilePath, false);
    }

    /// <summary>
    /// Gets the assembly version.
    /// </summary>
    /// <returns>The assembly version.</returns>
    private static string GetAssemblyVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var information = FileVersionInfo.GetVersionInfo(assembly.Location);

        return information.FileVersion.Remove(information.FileVersion.Length - 2); ;
    }

    /// <summary>
    /// Handles the OnSave event of the SettingsService control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs" /> instance containing the event data.</param>
    private async void SettingsService_OnSave(object sender, EventArgs e)
    {
        await ObserveAsync(Execute.OnUIThreadAsync(RefreshTradeBarsAsync), "update the trade bars");
        await CheckPledgeStatus();

        if (_settingsService.HideoutEnabled)
        {
            await ShowViewModel(_hideoutOverlay);
        }
        else
        {
            await HideViewModel(_hideoutOverlay);
        }
    }

    private async Task RefreshTradeBarsAsync()
    {
        await _tradeBarRefresh.WaitAsync();
        try
        {
            _incomingTradeBarOverlay = await UpdateTradeBarAsync(_incomingTradeBarOverlay, _settingsService.IncomingTradeEnabled);
            _outgoingTradeBarOverlay = await UpdateTradeBarAsync(_outgoingTradeBarOverlay, _settingsService.OutgoingTradeEnabled);
        }
        finally
        {
            _tradeBarRefresh.Release();
        }
    }

    private async Task<string> SendTradeTestWhisperAsync()
    {
        var session = _session;
        var playerName = session?.Player.ActivePlayer?.Name;
        if (_closing || session?.Commands == null || string.IsNullOrWhiteSpace(playerName))
        {
            return "Enter the game with an active character to send a test whisper.";
        }

        if (_incomingTradeBarOverlay is not { IsActive: true })
        {
            return "Enable the incoming trade bar and save settings first.";
        }

        var message = TradeEventHelper.CreateTestBuyWhisper(_settingsService.RecentLeagueName);
        await session.Commands.Whisper(playerName, message);
        return $"Check the incoming trade bar for the test whisper to {playerName}.";
    }

    private async Task<T> UpdateTradeBarAsync<T>(T overlay, bool enabled) where T : PoeOverlayBase
    {
        if (_closing || !_overlaysStarted || !enabled)
        {
            await DeactivateItemAsync(overlay);
            return null;
        }

        if (overlay is { IsActive: true })
        {
            return overlay;
        }

        var newOverlay = _container.GetInstance<T>();
        try
        {
            await ShowViewModel(newOverlay);
            return newOverlay;
        }
        catch
        {
            await DeactivateItemAsync(newOverlay);
            throw;
        }
    }

    public Task HideViewModel(Screen item)
    {
        if (item != null)
        {
            return Execute.OnUIThreadAsync(() => DeactivateItemAsync(item, true, CancellationToken.None));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Registers the instances.
    /// </summary>
    private void ShowOverlays()
    {
        Execute.OnUIThread(() =>
        {
            _session.Attach(_processLurker, _settingsService, _keyCodeService);
            _session.Keyboard.BuildToggled += KeyboardLurker_BuildToggled;
            _session.Keyboard.EscapePressed += DismissItemInspection;
            _session.Mouse.ItemInspected += ShowItemInspection;
            _session.Mouse.ItemIdentified += ItemIdentified;
            _session.Mouse.MouseLeftButtonUp += DismissItemInspection;
            _session.Player.PlayerChanged += RefreshMapLurker;

            _skillTimelineOverlay = _container.GetInstance<BuildTimelineViewModel>();
            _popup = _container.GetInstance<PopupViewModel>();
            _manaBulbOverlay = _container.GetInstance<ManaBulbViewModel>();
            _afkService = _container.GetInstance<AfkService>();
            _hideoutOverlay = _container.GetInstance<HideoutViewModel>();
            _helpOverlay = _container.GetInstance<HelpViewModel>();
            _helpOverlay.Initialize(ToggleBuildHelper);
            _buildViewModel = _container.GetInstance<BuildViewModel>();

            ShowViewModel(_buildViewModel);
            ShowViewModel(_helpOverlay);

            if (_settingsService.HideoutEnabled)
            {
                ShowViewModel(_hideoutOverlay);
            }

            if (PoeApplicationContext.Poe2)
            {
                var lifeBulbOverlay = _container.GetInstance<LifeBulbViewModel>();
                lifeBulbOverlay.AttachSession(_session);
                ShowViewModel(lifeBulbOverlay);

                var factionWarOverlay = _container.GetInstance<FactionWarViewModel>();
                factionWarOverlay.AttachSession(_session, _manaBulbOverlay);
                ShowViewModel(factionWarOverlay);
            }

            ShowViewModel(_manaBulbOverlay);
            _session.Keyboard.InstallHandlers();
        });
    }

    /// <summary>
    /// Handles the BuildToggled event of the KeyboardLurker control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
    private void KeyboardLurker_BuildToggled(object sender, Hotkey hotkey)
    {
        _ = ObserveAsync(Execute.OnUIThreadAsync(() =>
        {
            if (!_closing && _session?.Keyboard is { } keyboard && keyboard == sender &&
                keyboard.IsCurrentBuildHotkey(hotkey) && _session.Docking.IsWindowInForeground)
            {
                ToggleBuildHelper();
            }

            return Task.CompletedTask;
        }), "toggle Build View");
    }

    /// <summary>
    /// Toggles the build helper.
    /// </summary>
    private void ToggleBuildHelper()
    {
        if (_buildViewModel is { IsActive: true } buildView)
        {
            buildView.IsOpen = !buildView.IsOpen;
        }
    }

    /// <summary>
    /// Handles the PoeClosed event of the CurrentLurker control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.EventArgs"/> instance containing the event data.</param>
    private void PoeClosed(object sender, EventArgs e)
        => _ = ObserveAsync(Execute.OnUIThreadAsync(HandleProcessClosedAsync), "close the game session");

    private async Task HandleProcessClosedAsync()
    {
        if (_closing)
        {
            return;
        }

        if (_openingTask != null)
        {
            await _openingTask;
        }

        if (_closing)
        {
            return;
        }

        _overlaysStarted = false;
        await ObserveAsync(RefreshTradeBarsAsync(), "close the trade bars");
        if (_closing)
        {
            return;
        }

        CleanUp();
        _openingTask = WaitForPoe();
    }

    /// <summary>
    /// Cleans up.
    /// </summary>
    protected override async Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        if (close)
        {
            _closing = true;
            _settingsService.OnSave -= SettingsService_OnSave;
            _settingsService.MapEnabledChanged -= SettingsService_MapEnabledChanged;
            _settingsService.AffixLensEnabledChanged -= SettingsService_AffixLensSettingsChanged;
            _settingsService.AffixLensStreamerModeChanged -= SettingsService_AffixLensSettingsChanged;
            _eventAggregator.Unsubscribe(this);
        }

        try
        {
            if (close)
            {
                await ObserveAsync(CloseItemInspectionStreamAsync(), "close the Affix Lens stream window");
            }

            await base.OnDeactivateAsync(close, token);
        }
        finally
        {
            if (close)
            {
                CleanUp();
            }
        }
    }

    private void CleanUp()
    {
        _buildViewModel = null;
        _itemInspectionStream?.Inspection.StopObserving();
        if (_session != null)
        {
            _session.Player.PlayerChanged -= RefreshMapLurker;
            _session.Client.AdminRequested -= CurrentLurker_AdminRequested;
            _session.Client.LeagueChanged -= CurrentLurker_LeagueChanged;
            if (_session.Mouse != null)
            {
                _session.Mouse.ItemInspected -= ShowItemInspection;
                _session.Mouse.ItemIdentified -= ItemIdentified;
                _session.Mouse.MouseLeftButtonUp -= DismissItemInspection;
            }

            if (_session.Keyboard != null)
            {
                _session.Keyboard.BuildToggled -= KeyboardLurker_BuildToggled;
                _session.Keyboard.EscapePressed -= DismissItemInspection;
            }

            _session.Dispose();
            _session = null;
        }

        _overlaysStarted = false;
        _itemInspection = null;
        _incomingTradeBarOverlay = null;
        _outgoingTradeBarOverlay = null;

        if (_processLurker != null)
        {
            _processLurker.ProcessClosed -= PoeClosed;
            _processLurker.Dispose();
            _processLurker = null;
        }

        _afkService?.Dispose();
        _afkService = null;
    }

    /// <summary>
    /// Waits for poe.
    /// </summary>
    private async Task WaitForPoe()
    {
        // Process Lurker
        _processLurker = new PathOfExileProcessLurker();
        var existingProcess = _processLurker.GetProcess();
        _processLurker.ProcessClosed += PoeClosed;
        var processId = await _processLurker.WaitForProcess(waitForExit: true, waitForWindowHandle: true, timeout: 0);

        if (_closing)
        {
            return;
        }

        _session = new GameSession(_container, processId, _filterFiles, _settingsService, _soundService);
        if (PoeApplicationContext.Poe2)
        {
            _ = ItemDataLoader.Default.RefreshAsync(_container.GetInstance<HttpClient>());
        }

        var client = _session.Client;
        client.AdminRequested += CurrentLurker_AdminRequested;
        client.LeagueChanged += CurrentLurker_LeagueChanged;
        _ = UpdateItemFilterAsync(_session.ItemFilter);

        if (existingProcess != null)
        {
            BeginGameSession(client);
        }
        else
        {
            EventHandler<LocationChangedEvent> handler = default;
            EventHandler<GeneratingLevelEvent> poe2Handler = default;
            handler = (object s, LocationChangedEvent e) =>
            {
                BeginGameSession(client);
                client.LocationChanged -= handler;
                if (poe2Handler != null)
                {
                    client.GeneratingLevel -= poe2Handler;
                }
            };

            // Poe 2
            poe2Handler = (object s, GeneratingLevelEvent e) =>
            {
                BeginGameSession(client);
                client.GeneratingLevel -= poe2Handler;
                if (handler != null)
                {
                    client.LocationChanged -= handler;
                }
            };
            client.LocationChanged += handler;
            client.GeneratingLevel += poe2Handler;
        }
    }

    private async Task UpdateItemFilterAsync(ItemFilterService itemFilterService)
    {
        try
        {
            if (itemFilterService.ItemFilterEnabled)
            {
                await itemFilterService.RefreshFilterAsync(applyInGame: false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not update the item filter.");
        }
    }

    private void BeginGameSession(ClientLurker client)
        => _ = ObserveAsync(Execute.OnUIThreadAsync(() => StartAsync(client)), "start the game session");

    private async Task ObserveAsync(Task task, string operation)
    {
        try
        {
            await task;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not {Operation}.", operation);
        }
    }

    private async Task StartAsync(ClientLurker client)
    {
        if (_closing || _overlaysStarted || _session?.Client != client)
        {
            return;
        }

        _overlaysStarted = true;
        var affixServiceTask = AffixService.InitializeAsync();
        ShowOverlays();
        await ObserveAsync(RefreshTradeBarsAsync(), "open the trade bars");

        await ShowStartupMessage();
        await CheckPledgeStatus();

        await affixServiceTask;
    }

    /// <summary>
    /// Set the league name.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="leagueName">The league name.</param>
    private void CurrentLurker_LeagueChanged(object sender, string leagueName)
    {
        if (_settingsService.RecentLeagueName != leagueName)
        {
            _settingsService.RecentLeagueName = leagueName;
            _settingsService.Save();
        }
    }

    /// <summary>
    /// Handles the AdminRequested event of the CurrentLurker control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
    private void CurrentLurker_AdminRequested(object sender, EventArgs e)
    {
        if (AdminRequestHelper.RequestAdmin())
        {
            _closing = true;
        }
    }

    /// <summary>
    /// Updates this instance.
    /// </summary>
    public async Task CheckForUpdate()
    {
        var updateWindow = new UpdateWindowViewModel();
        await _windowManager.ShowWindowAsync(updateWindow);

        var minimumDisplay = Task.Delay(TimeSpan.FromSeconds(2));
        NeedUpdate = await _updateManager.CheckForUpdate();
        await minimumDisplay;
        if (NeedUpdate)
        {
            await UpdateAsync(updateWindow);
            return;
        }

        updateWindow.ReportUpToDate();
        await Task.Delay(TimeSpan.FromSeconds(3));
        await updateWindow.TryCloseAsync();
    }

    /// <summary>
    /// Shows the startup message in the mana bulb.
    /// </summary>
    private async Task ShowStartupMessage()
    {
        if (_showUpdateSuccess)
        {
            _showUpdateSuccess = false;
            await _eventAggregator.PublishOnUIThreadAsync(new ManaBulbMessage() { IsUpdate = true, View = new UpdateViewModel(UpdateState.Success), DisplayTime = TimeSpan.FromSeconds(5) });
        }
        else
        {

            await _eventAggregator.PublishOnUIThreadAsync(new ManaBulbMessage() { View = new SplashscreenViewModel(_settingsViewModel, _windowManager, PatreonService), DisplayTime = TimeSpan.FromSeconds(10) });
        }
    }

    private void ItemIdentified(object sender, (PoeItem Item, string ClipboardText) copy)
    {
        var session = _session;
        if (session == null || session.Mouse != sender)
        {
            return;
        }

        var (item, clipboardText) = copy;
        if (_settingsService.MapEnabled && item is Map map)
        {
            _ = ObserveAsync(Execute.OnUIThreadAsync(() => ShowMap(session, map, clipboardText)), "show the map overlay");
        }
        else if (_settingsService.ItemAlertEnabled && item.IsGood(_settingsService.ItemScoreOptions))
        {
            _soundService.PlayItemAlert(_settingsService.ItemAlertVolume);
        }
    }

    /// <summary>
    /// Shows the map.
    /// </summary>
    /// <param name="session">The game session that copied the item.</param>
    /// <param name="item">The item.</param>
    /// <param name="clipboardText">The copied item text.</param>
    private async Task ShowMap(GameSession session, Map item, string clipboardText)
    {
        if (item.Rarity == Rarity.Normal || _session != session || !_settingsService.MapEnabled)
        {
            return;
        }

        if (!_popup.IsActive)
        {
            await Execute.OnUIThreadAsync(() => _windowManager.ShowWindowAsync(_popup));
            await Execute.OnUIThreadAsync(() => ActivateItemAsync(_popup));
        }

        if (_session != session || !_settingsService.MapEnabled)
        {
            return;
        }

        var waystone = new WaystoneViewModel(item, clipboardText);
        waystone.ApplyCustomIcons(session.Player.ActivePlayer);
        _popup.Open(waystone);
    }

    private void RefreshMapLurker(object sender, Player player)
        => Execute.OnUIThread(() =>
        {
            if (_session?.Player == sender && _popup?.PopupContent is WaystoneViewModel waystone)
            {
                waystone.ApplyCustomIcons(_session.Player.ActivePlayer);
            }
        });

    private void SettingsService_MapEnabledChanged(object sender, EventArgs e)
        => Execute.OnUIThread(() =>
        {
            if (!_settingsService.MapEnabled && _popup?.PopupContent is WaystoneViewModel)
            {
                _popup.ClearContent();
            }
        });

    private bool IsItemInspectionStreaming => _settingsService.AffixLensEnabled && _settingsService.AffixLensStreamerMode;

    private void SettingsService_AffixLensSettingsChanged(object sender, EventArgs e)
        => _ = ObserveAsync(Execute.OnUIThreadAsync(RefreshItemInspectionModeAsync), "switch Affix Lens display mode");

    private Task RefreshItemInspectionModeAsync()
    {
        if (_closing)
        {
            return Task.CompletedTask;
        }

        if (!_settingsService.AffixLensEnabled || IsItemInspectionStreaming)
        {
            _itemInspection?.Dismiss();
        }

        return IsItemInspectionStreaming ? ShowItemInspectionStreamAsync() : CloseItemInspectionStreamAsync();
    }

    private async Task ShowItemInspectionStreamAsync(MouseLurker mouse = null, PoeItem item = null, string clipboardText = null)
    {
        if (_itemInspectionStream is { } open)
        {
            if (mouse != null)
            {
                open.Inspection.Inspect(mouse, item, clipboardText);
            }

            return;
        }

        var stream = new ItemInspectionStreamViewModel();
        _itemInspectionStream = stream;
        stream.Deactivated += (_, args) =>
        {
            if (args.WasClosed && _itemInspectionStream == stream)
            {
                _itemInspectionStream = null;
            }

            return Task.CompletedTask;
        };

        try
        {
            if (mouse != null)
            {
                stream.Inspection.Inspect(mouse, item, clipboardText);
            }

            await _windowManager.ShowWindowAsync(stream, settings: new Dictionary<string, object> { [nameof(Window.Owner)] = null });
            if (_itemInspectionStream != stream && stream.IsActive)
            {
                await stream.TryCloseAsync();
            }
        }
        catch
        {
            stream.Inspection.StopObserving();
            if (_itemInspectionStream == stream)
            {
                _itemInspectionStream = null;
            }

            throw;
        }
    }

    private async Task CloseItemInspectionStreamAsync()
    {
        if (_itemInspectionStream is { } stream)
        {
            _itemInspectionStream = null;
            stream.Inspection.StopObserving();
            await stream.TryCloseAsync();
        }
    }

    private void DismissItemInspection(object sender, EventArgs e)
    {
        if (e is MouseMessageEventArgs click && (click.Shift || click.Alt || click.Control))
        {
            return;
        }

        Execute.BeginOnUIThread(() =>
        {
            if (!_closing && _session is { } session &&
                (session.Keyboard == sender || session.Mouse == sender) && session.Docking.IsWindowInForeground)
            {
                _itemInspection?.Dismiss();
            }
        });
    }

    private void ShowItemInspection(object sender, (PoeItem Item, string ClipboardText, int X) capture)
        => _ = ObserveAsync(Execute.OnUIThreadAsync(async () =>
        {
            if (_closing || !_overlaysStarted || !_settingsService.AffixLensEnabled || _session?.Mouse != sender)
            {
                return;
            }

            if (IsItemInspectionStreaming)
            {
                await ShowItemInspectionStreamAsync(_session.Mouse, capture.Item, capture.ClipboardText);
                return;
            }

            if (_itemInspection is { } open)
            {
                open.Inspect(capture.Item, capture.ClipboardText, capture.X);
                return;
            }

            var overlay = _container.GetInstance<ItemInspectionViewModel>();
            _itemInspection = overlay;
            try
            {
                overlay.Inspect(capture.Item, capture.ClipboardText, capture.X);
                await _windowManager.ShowWindowAsync(overlay);
                await ActivateItemAsync(overlay);
            }
            catch
            {
                overlay.Dismiss();
                if (_itemInspection == overlay)
                {
                    _itemInspection = null;
                }

                throw;
            }
        }), "show the item inspection");

    /// <summary>
    /// Handles the specified screen.
    /// </summary>
    /// <param name="screen">The screen.</param>
    public Task HandleAsync(Screen screen, CancellationToken token)
    {
        // Settings is a window; activating it as a conductor item leaves it active without a view.
        if (screen == _settingsViewModel)
        {
            return Execute.OnUIThreadAsync(ShowSettings);
        }

        if (screen.IsActive)
        {
            return Task.CompletedTask;
        }

        return Execute.OnUIThreadAsync(() => ActivateItemAsync(screen));
    }

    /// <summary>
    /// Handles the message.
    /// </summary>
    /// <param name="message">The message.</param>
    public Task HandleAsync(SkillTimelineMessage message, CancellationToken token)
    {
        if (message.IsVisible)
        {
            return Execute.OnUIThreadAsync(() => ActivateItemAsync(_skillTimelineOverlay));
        }
        else
        {
            return Execute.OnUIThreadAsync(() => DeactivateItemAsync(_skillTimelineOverlay, true, CancellationToken.None));
        }
    }

    /// <summary>
    /// Checks the pledge status.
    /// </summary>
    private async Task CheckPledgeStatus()
    {
        if (_settingsService.ConnectedToPatreon)
        {
            await ClipboardHelper.CheckPledgeStatusAsync();
        }
    }

    private Task ShowViewModel(PoeOverlayBase overlay)
    {
        if (overlay == null || overlay.IsActive)
        {
            return Task.CompletedTask;
        }

        return Execute.OnUIThreadAsync(() => _windowManager.ShowWindowAsync(overlay));
    }

    #endregion
}

#pragma warning disable
[ComImport]
[Guid("00021401-0000-0000-C000-000000000046")]
internal class ShellLink
{
}

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("000214F9-0000-0000-C000-000000000046")]
internal interface IShellLink
{
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, int fFlags);
    void GetIDList(out IntPtr ppidl);
    void SetIDList(IntPtr pidl);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
    void GetHotkey(out short pwHotkey);
    void SetHotkey(short wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
    void Resolve(IntPtr hwnd, int fFlags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
}
