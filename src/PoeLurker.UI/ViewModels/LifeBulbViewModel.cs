//-----------------------------------------------------------------------
// <copyright file="LifeBulbViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System.Windows;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using PoeLurker.UI.Views;
using ProcessLurker;

/// <summary>
/// Represents the life bulb viewmodel.
/// </summary>
/// <seealso cref="PoeLurker.UI.ViewModels.BulbViewModelBase" />
public class LifeBulbViewModel : BulbViewModelBase
{
    #region Fields

    private const int QuoteWidth = 248;
    private readonly IEventAggregator _eventAggregator;
    private readonly SettingsViewModel _settings;
    private readonly IWindowManager _windowManager;
    private GameSession _session;
    private volatile CurrencyPricesViewModel _currencyPrices;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LifeBulbViewModel" /> class.
    /// </summary>
    /// <param name="dockingHelper">The docking helper.</param>
    /// <param name="processLurker">The process lurker.</param>
    /// <param name="clientLurker">The client lurker.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="eventAggregator">The event aggregator.</param>
    /// <param name="settings">The settings view model.</param>
    /// <param name="windowManager">The window manager.</param>
    public LifeBulbViewModel(
        DockingHelper dockingHelper,
        ProcessService processLurker,
        ClientLurker clientLurker,
        SettingsService settingsService,
        IEventAggregator eventAggregator,
        SettingsViewModel settings,
        IWindowManager windowManager)
        : base(dockingHelper, processLurker, settingsService, clientLurker)
    {
        _eventAggregator = eventAggregator;
        _settings = settings;
        _windowManager = windowManager;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets the number of Chaos Orbs per Divine Orb.
    /// </summary>
    public string DivineRatio => _session?.DivineCurrencyLine?.ChaosEquivalent.ToString("0") ?? "—";

    public string LifeForeground => SettingsService.LifeForeground;

    public IEnumerable<float?> DivineTrendSamples
    {
        get
        {
            var samples = _session?.DivineCurrencyLine?.BuyLine?.Data;
            return samples?.OfType<float>().Where(float.IsFinite).Take(2).Count() == 2 ? samples : null;
        }
    }

    private bool CanShowDivineRatio => SettingsService.DivineRatioEnabled && _session?.CanShowBulbOverlays == true;

    #endregion

    #region Methods

    /// <summary>
    /// Opens Advanced settings, where the Divine Ratio overlay can be disabled.
    /// </summary>
    public Task OpenDivineRatioSettings()
    {
        _settings.SelectedTab = SettingsTab.Advanced;
        return _eventAggregator.PublishOnUIThreadAsync(_settings);
    }

    public async Task OpenCurrencyPrices()
    {
        if (_session?.Poe2Ninja is not { } ninja || _currencyPrices != null)
        {
            return;
        }

        var prices = new CurrencyPricesViewModel(ninja);
        _currencyPrices = prices;
        prices.Deactivated += (_, args) =>
        {
            if (args.WasClosed)
            {
                ClearCurrencyPrices();
            }

            return Task.CompletedTask;
        };

        (View as LifeBulbView)?.SetClickThrough(true);
        try
        {
            await _windowManager.ShowWindowAsync(prices, settings: GameCenteredWindow.CreateSettings(DockingHelper));
        }
        catch
        {
            ClearCurrencyPrices();
            throw;
        }
    }

    private void ClearCurrencyPrices()
    {
        _currencyPrices = null;
        (View as LifeBulbView)?.SetClickThrough(false);
    }

    private void GameMouseButtonDown(object sender, IntPtr window)
    {
        var prices = _currencyPrices;
        if (prices == null || !DockingHelper.IsGameWindow(window))
        {
            return;
        }

        Execute.BeginOnUIThread(() =>
        {
            if (ReferenceEquals(_currencyPrices, prices) && prices.GetView() is Window { IsVisible: true } view)
            {
                view.Close();
            }
        });
    }

    internal void AttachSession(GameSession session)
    {
        _session = session;
        session.HideoutOrTownChanged += Session_HideoutOrTownChanged;
        session.DivineCurrencyLineChanged += Session_DivineCurrencyLineChanged;
        session.Mouse.MouseButtonDown += GameMouseButtonDown;
    }

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        UpdateDivineRatioVisibility();
    }

    protected override void ShowView()
    {
        if (CanShowDivineRatio)
        {
            base.ShowView();
        }
    }

    protected override void OnSettingsSaved(object sender, EventArgs e)
    {
        base.OnSettingsSaved(sender, e);
        NotifyOfPropertyChange(nameof(LifeForeground));
        Execute.BeginOnUIThread(() =>
        {
            UpdateDivineRatioVisibility();
            if (CanShowDivineRatio)
            {
                _session.RefreshDivineCurrencyLine();
            }
        });
    }

    protected override async Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close && _session != null)
        {
            _session.HideoutOrTownChanged -= Session_HideoutOrTownChanged;
            _session.DivineCurrencyLineChanged -= Session_DivineCurrencyLineChanged;
            _session.Mouse.MouseButtonDown -= GameMouseButtonDown;
            _session = null;

            if (_currencyPrices is { } prices)
            {
                await prices.TryCloseAsync();
            }
        }

        await base.OnDeactivateAsync(close, cancellationToken);
    }

    /// <summary>
    /// Sets the window position.
    /// </summary>
    /// <param name="windowInformation">The window information.</param>
    protected override void SetWindowPosition(PoeWindowInformation windowInformation)
    {
        var scale = windowInformation.Height / DefaultHeight;
        var height = DefaultBulbHeight * scale;
        var margin = SettingsService.CentredUI ? windowInformation.FlaskBarWidth * 0.8 : 0;

        Execute.OnUIThread(() =>
        {
            View.Height = ApplyAbsoluteScalingY(height);
            View.Width = ApplyAbsoluteScalingX(QuoteWidth * scale);
            View.Left = ApplyScalingX(windowInformation.Position.Left + 10 + margin);
            View.Top = ApplyScalingY(windowInformation.Position.Bottom - height - 10);
        });
    }

    private void Session_HideoutOrTownChanged(object sender, EventArgs e) => UpdateDivineRatioVisibility();

    private void Session_DivineCurrencyLineChanged(object sender, EventArgs e)
    {
        NotifyOfPropertyChange(nameof(DivineRatio));
        NotifyOfPropertyChange(nameof(DivineTrendSamples));
    }

    private void UpdateDivineRatioVisibility()
    {
        if (CanShowDivineRatio &&
            (!SettingsService.HideInBackground || PoeApplicationContext.InForeground || DockingHelper.IsWindowInForeground))
        {
            ShowView();
        }
        else
        {
            HideView();
        }
    }

    #endregion
}
