namespace PoeLurker.UI.ViewModels;

using System.Windows;
using System.ComponentModel;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Services;
using ProcessLurker;

public sealed class FactionWarViewModel : BulbViewModelBase
{
    private GameSession _session;
    private ManaBulbViewModel _manaBulb;
    private LeagueViewModel _leagueView;

    public FactionWarViewModel(
        DockingHelper dockingHelper,
        ProcessService processLurker,
        SettingsService settingsService,
        ClientLurker clientLurker)
        : base(dockingHelper, processLurker, settingsService, clientLurker)
    {
    }

    public FactionWarStandings Standings => _session?.FactionWarStandings;

    public GridLength EzomyteWidth => new(Standings?.Ezomyte ?? 0, GridUnitType.Star);
    public GridLength MarakethWidth => new(Standings?.Maraketh ?? 0, GridUnitType.Star);
    public GridLength KaruiWidth => new(Standings?.Karui ?? 0, GridUnitType.Star);

    private bool CanShow => SettingsService.FactionWarEnabled && _session?.IsInHideoutOrTown == true && Standings != null
        && (_manaBulb?.ActionView == null || _manaBulb.ActionView is LeagueViewModel { Animate: false });

    internal void AttachSession(GameSession session, ManaBulbViewModel manaBulb)
    {
        _session = session;
        _manaBulb = manaBulb;
        session.HideoutOrTownChanged += Session_HideoutOrTownChanged;
        session.FactionWarStandingsChanged += Session_FactionWarStandingsChanged;
        manaBulb.PropertyChanged += ManaBulb_PropertyChanged;
        ObserveLeagueView();
    }

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        UpdateVisibility();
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
        Execute.BeginOnUIThread(UpdateVisibility);
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        if (close && _session != null)
        {
            _session.HideoutOrTownChanged -= Session_HideoutOrTownChanged;
            _session.FactionWarStandingsChanged -= Session_FactionWarStandingsChanged;
            _session = null;
            _manaBulb.PropertyChanged -= ManaBulb_PropertyChanged;
            _manaBulb = null;
            ObserveLeagueView();
        }

        return base.OnDeactivateAsync(close, token);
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
        NotifyOfPropertyChange(nameof(Standings));
        NotifyOfPropertyChange(nameof(EzomyteWidth));
        NotifyOfPropertyChange(nameof(MarakethWidth));
        NotifyOfPropertyChange(nameof(KaruiWidth));
        UpdateVisibility();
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
