namespace PoeLurker.UI.ViewModels;

using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using PoeLurker.UI.Views;
using ProcessLurker;

public sealed class FactionWarViewModel : BulbViewModelBase
{
    private readonly IWindowManager _windowManager;
    private readonly DispatcherTimer _weaponTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private GameSession _session;
    private ManaBulbViewModel _manaBulb;
    private LeagueViewModel _leagueView;
    private volatile FactionWarMapViewModel _map;
    private string _weaponCountdown;

    public FactionWarViewModel(
        DockingHelper dockingHelper,
        ProcessService processLurker,
        SettingsService settingsService,
        ClientLurker clientLurker,
        IWindowManager windowManager)
        : base(dockingHelper, processLurker, settingsService, clientLurker)
    {
        _windowManager = windowManager;
        _weaponTimer.Tick += (_, _) => UpdateWeaponCountdown();
    }

    public FactionWarStandings Standings => _session?.FactionWarStandings;

    public string WeaponCountdown => _weaponCountdown;

    public bool HasWeaponCountdown => WeaponCountdown != null;

    public string WeaponHolderName => Standings?.WeaponCastleAccount?.Split('#', 2)[0];

    public GridLength EzomyteWidth => new(Standings?.Ezomyte ?? 0, GridUnitType.Star);
    public GridLength MarakethWidth => new(Standings?.Maraketh ?? 0, GridUnitType.Star);
    public GridLength KaruiWidth => new(Standings?.Karui ?? 0, GridUnitType.Star);

    public async Task OpenFactionWarMap()
    {
        if (_map != null)
        {
            FocusOpenMap();
            return;
        }

        if (Standings == null)
        {
            return;
        }

        var map = new FactionWarMapViewModel(Standings);
        _map = map;
        map.Deactivated += (_, args) =>
        {
            if (args.WasClosed)
            {
                ClearMap(map);
            }
            return Task.CompletedTask;
        };
        var settings = new Dictionary<string, object>
        {
            [nameof(FactionWarMapView.GameWindowHandle)] = DockingHelper.GameWindowHandle,
        };
        if (DockingHelper.TryGetWindowBounds(out var bounds))
        {
            settings[nameof(Window.WindowStartupLocation)] = WindowStartupLocation.Manual;
            settings[nameof(FactionWarMapView.GameBounds)] = bounds;
        }
        try
        {
            _manaBulb?.SetClickThrough(true);
            await _windowManager.ShowWindowAsync(map, settings: settings);
            if (ReferenceEquals(_map, map))
            {
                FocusOpenMap();
            }
        }
        catch
        {
            ClearMap(map);
            throw;
        }
    }

    private void ClearMap(FactionWarMapViewModel map)
    {
        if (ReferenceEquals(_map, map))
        {
            _map = null;
            _manaBulb?.SetClickThrough(false);
        }
    }

    private void FocusOpenMap()
    {
        if (_map?.GetView() is FactionWarMapView view)
        {
            view.FocusMap();
        }
    }

    private void GameMouseButtonDown(object sender, IntPtr window)
    {
        var map = _map;
        if (map == null || !DockingHelper.IsGameWindow(window))
        {
            return;
        }

        Execute.BeginOnUIThread(() =>
        {
            if (ReferenceEquals(_map, map) && map.GetView() is Window { IsVisible: true } view)
            {
                view.Close();
            }
        });
    }

    private bool CanShow => SettingsService.FactionWarEnabled && _session?.CanShowBulbOverlays == true && Standings != null
        && (_manaBulb?.ActionView == null || _manaBulb.ActionView is LeagueViewModel { Animate: false });

    internal void AttachSession(GameSession session, ManaBulbViewModel manaBulb)
    {
        _session = session;
        _manaBulb = manaBulb;
        session.HideoutOrTownChanged += Session_HideoutOrTownChanged;
        session.FactionWarStandingsChanged += Session_FactionWarStandingsChanged;
        session.Mouse.MouseButtonDown += GameMouseButtonDown;
        manaBulb.PropertyChanged += ManaBulb_PropertyChanged;
        ObserveLeagueView();
    }

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        View.IsVisibleChanged += View_IsVisibleChanged;
        UpdateVisibility();
        UpdateWeaponCountdown();
    }

    protected override void ShowView()
    {
        if (CanShow)
        {
            base.ShowView();
        }
    }

    protected override void OnSettingsSaved(object sender, EventArgs e)
    {
        base.OnSettingsSaved(sender, e);
        Execute.BeginOnUIThread(() =>
        {
            _session?.UpdateBulbOverlayRefresh();
            UpdateVisibility();
        });
    }

    protected override async Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        if (close)
        {
            _weaponTimer.Stop();
            if (View != null)
            {
                View.IsVisibleChanged -= View_IsVisibleChanged;
            }
            if (_session?.Mouse != null)
            {
                _session.Mouse.MouseButtonDown -= GameMouseButtonDown;
            }
            if (_map != null)
            {
                await _map.TryCloseAsync();
            }
        }

        if (close && _session != null)
        {
            _session.HideoutOrTownChanged -= Session_HideoutOrTownChanged;
            _session.FactionWarStandingsChanged -= Session_FactionWarStandingsChanged;
            _session = null;
            _manaBulb.PropertyChanged -= ManaBulb_PropertyChanged;
            _manaBulb = null;
            ObserveLeagueView();
        }

        await base.OnDeactivateAsync(close, token);
    }

    protected override void SetWindowPosition(PoeWindowInformation windowInformation)
    {
        var size = DefaultBulbHeight * windowInformation.Height / (double)DefaultHeight;
        var margin = SettingsService.CentredUI ? windowInformation.FlaskBarWidth * 0.8 : 0;
        Execute.OnUIThread(() =>
        {
            View.Height = ApplyAbsoluteScalingY(size);
            View.Width = ApplyAbsoluteScalingX(size);
            View.Left = ApplyScalingX(windowInformation.Position.Right - size - margin);
            View.Top = ApplyScalingY(windowInformation.Position.Bottom - size);
        });
    }

    private void Session_HideoutOrTownChanged(object sender, EventArgs e) => UpdateVisibility();

    private void ManaBulb_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ManaBulbViewModel.ActionView))
        {
            Execute.BeginOnUIThread(() =>
            {
                ObserveLeagueView();
                UpdateVisibility();
            });
        }
    }

    private void ObserveLeagueView()
    {
        if (_leagueView != null)
        {
            _leagueView.PropertyChanged -= LeagueView_PropertyChanged;
        }

        _leagueView = _manaBulb?.ActionView as LeagueViewModel;
        if (_leagueView != null)
        {
            _leagueView.PropertyChanged += LeagueView_PropertyChanged;
        }
    }

    private void LeagueView_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LeagueViewModel.Animate))
        {
            Execute.BeginOnUIThread(UpdateVisibility);
        }
    }

    private void Session_FactionWarStandingsChanged(object sender, EventArgs e)
    {
        _map?.UpdateStandings(Standings);
        NotifyOfPropertyChange(nameof(Standings));
        NotifyOfPropertyChange(nameof(WeaponHolderName));
        NotifyOfPropertyChange(nameof(EzomyteWidth));
        NotifyOfPropertyChange(nameof(MarakethWidth));
        NotifyOfPropertyChange(nameof(KaruiWidth));
        UpdateVisibility();
        UpdateWeaponCountdown();
    }

    private void View_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateWeaponCountdown();

    private void UpdateWeaponCountdown()
    {
        var display = View?.IsVisible == true ? FactionWarCountdown.Format(Standings?.WeaponReadyAt, DateTimeOffset.UtcNow) : null;
        if (display != null)
        {
            _weaponTimer.Start();
        }
        else
        {
            _weaponTimer.Stop();
        }
        SetWeaponCountdown(display);
    }

    private void SetWeaponCountdown(string value)
    {
        if (Set(ref _weaponCountdown, value, nameof(WeaponCountdown)))
        {
            NotifyOfPropertyChange(nameof(HasWeaponCountdown));
        }
    }

    private void UpdateVisibility()
    {
        if (CanShow && (!SettingsService.HideInBackground || PoeApplicationContext.InForeground || DockingHelper.IsWindowInForeground))
        {
            ShowView();
        }
        else
        {
            HideView();
        }
    }
}
