namespace PoeLurker.UI.Services;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Events;
using PoeLurker.Patreon.Models.Ninja;
using PoeLurker.Patreon.Services;
using ProcessLurker;
using System.Windows.Threading;

internal sealed class GameSession : IAsyncDisposable
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan FilterRefreshInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan OverlayRefreshInterval = TimeSpan.FromMinutes(5);
    private readonly SimpleContainer _container;
    private readonly int _processId;
    private readonly SettingsService _settingsService;
    private readonly SoundService _soundService;
    private readonly ItemInspectionController _itemInspection;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Poe2NinjaService _poe2Ninja;
    private readonly GithubService _githubService;
    private readonly DispatcherTimer _overlayRefreshTimer = new() { Interval = OverlayRefreshInterval };
    private Task _divineCurrencyLoad = Task.CompletedTask;
    private Task _factionWarLoad = Task.CompletedTask;
    private DateTimeOffset _lastFactionWarRefresh = DateTimeOffset.MinValue;
    private DateTimeOffset _lastAutomaticFilterApply = DateTimeOffset.MinValue;
    private bool _refreshingItemFilter;
    private bool _awaitingAreaLoad;
    private bool _areaLoaded;
    private CurrencyLine _divineCurrencyLine;
    private bool _inHideout;
    private bool _inTown;
    private bool _disposed;

    public GameSession(
        SimpleContainer container,
        int processId,
        ItemFilterFiles filterFiles,
        SettingsService settingsService,
        SoundService soundService)
    {
        _container = container;
        _processId = processId;
        _settingsService = settingsService;
        _soundService = soundService;
        Client = new ClientLurker(processId);
        try
        {
            _poe2Ninja = PoeApplicationContext.Poe2 ? new Poe2NinjaService() : null;
            _githubService = PoeApplicationContext.Poe2 ? _container.GetInstance<GithubService>() : null;
            Client.GeneratingLevel += OnGeneratingLevel;
            Client.LoadingScreenCompleted += OnLoadingScreenCompleted;
            Player = new PlayerService(Client);
            ItemFilter = new ItemFilterService(Player, filterFiles, settingsService, _lifetime.Token, _poe2Ninja);
            _container.RegisterInstance(typeof(PlayerService), null, Player);
            _container.RegisterInstance(typeof(ItemFilterService), null, ItemFilter);
            Client.PlayerJoined += OnPlayerJoined;
            _itemInspection = new ItemInspectionController(settingsService, _container.GetInstance<IWindowManager>(),
                _container.GetInstance<ItemInspectionWindowService>(), _container.GetInstance<ItemInspectionSession>());
        }
        catch
        {
            Client.PlayerJoined -= OnPlayerJoined;
            Client.GeneratingLevel -= OnGeneratingLevel;
            Client.LoadingScreenCompleted -= OnLoadingScreenCompleted;
            _poe2Ninja?.Dispose();
            Player?.Dispose();
            Client.Dispose();
            _lifetime.Dispose();
            throw;
        }

        _overlayRefreshTimer.Tick += OnOverlayRefreshTick;
        RefreshDivineCurrencyLine();
        UpdateBulbOverlayRefresh();
    }

    public ClientLurker Client { get; }
    public PlayerService Player { get; }
    public ItemFilterService ItemFilter { get; }
    public Poe2NinjaService Poe2Ninja => _poe2Ninja;

    /// <summary>Gets the latest PoE 2 Divine Orb quote cached for this session.</summary>
    public CurrencyLine DivineCurrencyLine => _divineCurrencyLine;

    public FactionWarStandings FactionWarStandings { get; private set; }

    public bool IsInHideoutOrTown => _inHideout || _inTown;

    public bool CanShowBulbOverlays => !_disposed && (IsInHideoutOrTown || _settingsService.ShowBulbOverlaysInAllAreas);

    public event EventHandler HideoutOrTownChanged;
    public event EventHandler DivineCurrencyLineChanged;
    public event EventHandler FactionWarStandingsChanged;

    public DockingHelper Docking { get; private set; }
    public PoeKeyboardHelper Commands { get; private set; }
    public KeyboardLurker Keyboard { get; private set; }
    public MouseLurker Mouse { get; private set; }
    private ClipboardLurker Clipboard { get; set; }

    public Task InitializeAsync() => _itemInspection.InitializeAsync();

    public void Attach(ProcessService process, SettingsService settings, HotkeyService hotkeys)
    {
        Docking = new DockingHelper(_processId, settings);
        Commands = new PoeKeyboardHelper(_processId);
        Keyboard = new KeyboardLurker(_processId, settings, hotkeys, Commands);
        Mouse = new MouseLurker(_processId, settings);
        Clipboard = new ClipboardLurker(Commands, settings);
        ItemFilter.ApplyInGameAsync = Commands.ItemFilter;

        _container.RegisterInstance(typeof(ProcessService), null, process);
        _container.RegisterInstance(typeof(ClientLurker), null, Client);
        _container.RegisterInstance(typeof(DockingHelper), null, Docking);
        _container.RegisterInstance(typeof(PoeKeyboardHelper), null, Commands);
        _container.RegisterInstance(typeof(KeyboardLurker), null, Keyboard);
        _container.RegisterInstance(typeof(MouseLurker), null, Mouse);
        _container.RegisterInstance(typeof(ClipboardLurker), null, Clipboard);
        _itemInspection.Attach(Mouse, Keyboard, Docking, process);

        _ = RefreshItemFilterOnEntryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _itemInspection.DisposeAsync();
        _overlayRefreshTimer.Stop();
        _overlayRefreshTimer.Tick -= OnOverlayRefreshTick;
        FactionWarStandings = null;
        _divineCurrencyLine = null;
        if (IsInHideoutOrTown)
        {
            _inHideout = false;
            _inTown = false;
            HideoutOrTownChanged?.Invoke(this, EventArgs.Empty);
        }

        Client.PlayerJoined -= OnPlayerJoined;
        Client.GeneratingLevel -= OnGeneratingLevel;
        Client.LoadingScreenCompleted -= OnLoadingScreenCompleted;
        _lifetime.Cancel();
        _poe2Ninja?.Dispose();
        ItemFilter.ApplyInGameAsync = null;
        _container.UnregisterHandler<ItemFilterService>();
        _container.UnregisterHandler<PlayerService>();
        _container.UnregisterHandler<ProcessService>();
        _container.UnregisterHandler<ClientLurker>();
        _container.UnregisterHandler<DockingHelper>();
        _container.UnregisterHandler<PoeKeyboardHelper>();
        _container.UnregisterHandler<KeyboardLurker>();
        _container.UnregisterHandler<MouseLurker>();
        _container.UnregisterHandler<ClipboardLurker>();

        Clipboard?.Dispose();
        Mouse?.Dispose();
        Keyboard?.Dispose();
        Docking?.Dispose();
        Player.Dispose();
        Client.Dispose();
        _lifetime.Dispose();
    }

    // This runs on the shell's UI thread, which also disposes the session.
    public void RefreshDivineCurrencyLine()
    {
        if (!_disposed && _settingsService.DivineRatioEnabled && _githubService != null && _divineCurrencyLoad.IsCompleted)
        {
            _divineCurrencyLoad = LoadDivineCurrencyLineAsync(_lifetime.Token);
        }
    }

    private async Task LoadDivineCurrencyLineAsync(CancellationToken token)
    {
        try
        {
            var line = await _githubService.GetPoe2DivineCurrencyLineAsync(token);
            if (!_disposed && line != null)
            {
                _divineCurrencyLine = line;
                DivineCurrencyLineChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not load the PoE 2 Divine Orb price.");
        }
    }

    public void UpdateBulbOverlayRefresh()
    {
        _overlayRefreshTimer.IsEnabled = !_disposed && _githubService != null && (_inHideout || _settingsService.ShowBulbOverlaysInAllAreas);
        RefreshFactionWarStandings();
    }

    private void RefreshFactionWarStandings()
    {
        if (CanShowBulbOverlays && _settingsService.FactionWarEnabled && _githubService != null && _factionWarLoad.IsCompleted
            && DateTimeOffset.UtcNow - _lastFactionWarRefresh >= OverlayRefreshInterval)
        {
            _lastFactionWarRefresh = DateTimeOffset.UtcNow;
            _factionWarLoad = LoadFactionWarStandingsAsync(_lifetime.Token);
        }
    }

    private async Task LoadFactionWarStandingsAsync(CancellationToken token)
    {
        try
        {
            var standings = await _githubService.GetPoe2FactionWarStandingsAsync(token);
            if (!_disposed && standings != null)
            {
                FactionWarStandings = standings.WithPreviousHolders(FactionWarStandings);
                FactionWarStandingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not load the PoE 2 faction war standings.");
        }
    }

    private void OnGeneratingLevel(object sender, GeneratingLevelEvent e)
    {
        Execute.BeginOnUIThread(() => UpdateLocation(e.Area));
    }

    private void OnOverlayRefreshTick(object sender, EventArgs e)
    {
        if (!_disposed && (_inHideout || _settingsService.ShowBulbOverlaysInAllAreas))
        {
            RefreshDivineCurrencyLine();
            RefreshFactionWarStandings();
        }
    }

    private void OnLoadingScreenCompleted(object sender, EventArgs e)
    {
        Execute.BeginOnUIThread(() =>
        {
            if (_disposed || !_awaitingAreaLoad)
            {
                return;
            }

            _awaitingAreaLoad = false;
            _areaLoaded = true;
            _ = RefreshItemFilterOnEntryAsync();
        });
    }

    private void OnPlayerJoined(object sender, PlayerJoinedEvent e)
    {
        Execute.BeginOnUIThread(() =>
        {
            if (!_disposed && _inHideout && _settingsService.JoinHideoutEnabled)
            {
                _soundService.PlayJoinHideout(_settingsService.JoinHideoutVolume);
            }
        });
    }

    private void UpdateLocation(string area)
    {
        if (_disposed)
        {
            return;
        }

        if (!_settingsService.ShowBulbOverlaysInAllAreas)
        {
            _overlayRefreshTimer.Stop();
        }

        var wasInHideoutOrTown = IsInHideoutOrTown;
        _inHideout = area?.StartsWith("Hideout", StringComparison.Ordinal) == true;
        _inTown = area?.EndsWith("_town", StringComparison.Ordinal) == true;
        _areaLoaded = false;
        _awaitingAreaLoad = IsInHideoutOrTown;

        UpdateBulbOverlayRefresh();

        if (IsInHideoutOrTown != wasInHideoutOrTown)
        {
            HideoutOrTownChanged?.Invoke(this, EventArgs.Empty);
            if (IsInHideoutOrTown)
            {
                RefreshDivineCurrencyLine();
            }
        }
    }

    private bool CanApplyAutomaticFilter() => !_disposed && PoeApplicationContext.Poe2
        && ItemFilter.ItemFilterEnabled && IsInHideoutOrTown && _areaLoaded && Docking?.IsWindowInForeground == true;

    private async Task RefreshItemFilterOnEntryAsync()
    {
        if (!CanApplyAutomaticFilter() || _refreshingItemFilter
            || DateTimeOffset.UtcNow - _lastAutomaticFilterApply < FilterRefreshInterval)
        {
            return;
        }

        _refreshingItemFilter = true;
        try
        {
            if (await ItemFilter.RefreshFilterAsync(
                    applyInGame: true, onlyIfNewer: false, canApplyInGame: CanApplyAutomaticFilter))
            {
                _lastAutomaticFilterApply = DateTimeOffset.UtcNow;
            }
        }
        catch (OperationCanceledException) when (_disposed)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not refresh the item filter on town or hideout entry.");
        }
        finally
        {
            _refreshingItemFilter = false;
        }
    }
}
