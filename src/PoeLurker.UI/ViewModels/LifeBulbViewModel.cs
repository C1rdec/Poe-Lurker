//-----------------------------------------------------------------------
// <copyright file="LifeBulbViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Services;
using ProcessLurker;

/// <summary>
/// Represents the life bulb viewmodel.
/// </summary>
/// <seealso cref="PoeLurker.UI.ViewModels.BulbViewModelBase" />
public class LifeBulbViewModel : BulbViewModelBase
{
    #region Fields

    private const int QuoteWidth = 248;
    private GameSession _session;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LifeBulbViewModel" /> class.
    /// </summary>
    /// <param name="dockingHelper">The docking helper.</param>
    /// <param name="processLurker">The process lurker.</param>
    /// <param name="clientLurker">The client lurker.</param>
    /// <param name="settingsService">The settings service.</param>
    public LifeBulbViewModel(DockingHelper dockingHelper, ProcessService processLurker, ClientLurker clientLurker, SettingsService settingsService)
        : base(dockingHelper, processLurker, settingsService, clientLurker)
    {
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

    private bool CanShowInHideout => SettingsService.DivineRatioEnabled && _session?.IsInHideout == true;

    #endregion

    #region Methods

    internal void AttachSession(GameSession session)
    {
        _session = session;
        session.HideoutChanged += Session_HideoutChanged;
        session.DivineCurrencyLineChanged += Session_DivineCurrencyLineChanged;
    }

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        UpdateHideoutVisibility();
    }

    protected override void ShowView()
    {
        if (CanShowInHideout)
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
            UpdateHideoutVisibility();
            if (CanShowInHideout)
            {
                _session.RefreshDivineCurrencyLine();
            }
        });
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close && _session != null)
        {
            _session.HideoutChanged -= Session_HideoutChanged;
            _session.DivineCurrencyLineChanged -= Session_DivineCurrencyLineChanged;
            _session = null;
        }

        return base.OnDeactivateAsync(close, cancellationToken);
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

    private void Session_HideoutChanged(object sender, EventArgs e) => UpdateHideoutVisibility();

    private void Session_DivineCurrencyLineChanged(object sender, EventArgs e)
    {
        NotifyOfPropertyChange(nameof(DivineRatio));
        NotifyOfPropertyChange(nameof(DivineTrendSamples));
    }

    private void UpdateHideoutVisibility()
    {
        if (CanShowInHideout &&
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
