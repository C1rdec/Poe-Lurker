//-----------------------------------------------------------------------
// <copyright file="HideoutViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Views;
using ProcessLurker;

/// <summary>
/// Represents the Hideout overlay.
/// </summary>
/// <seealso cref="PoeLurker.UI.ViewModels.PoeOverlayBase" />
public class HideoutViewModel : PoeOverlayBase
{
    #region Fields

    private static readonly int DefaultSize = 60;
    private readonly PoeKeyboardHelper _keyboardHelper;
    private bool _isVisible;
    private bool _KingsmarchVisible;
    private bool _joiningHideout;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HideoutViewModel" /> class.
    /// </summary>
    /// <param name="windowManager">The window manager.</param>
    /// <param name="dockingHelper">The docking helper.</param>
    /// <param name="processLurker">The process lurker.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="keyboardHelper">The keyboard helper.</param>
    /// <param name="clientLurker">The client lurker.</param>
    public HideoutViewModel(
        DockingHelper dockingHelper, 
        ProcessService processLurker, 
        SettingsService settingsService, 
        PoeKeyboardHelper keyboardHelper)
        : base(dockingHelper, processLurker, settingsService)
    {
        _keyboardHelper = keyboardHelper;
        IsVisible = true;
        KingsmarchVisible = SettingsService.KingsmarchEnabled;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets a value indicating whether this instance is visible.
    /// </summary>
    public bool IsVisible
    {
        get
        {
            return _isVisible;
        }

        private set
        {
            _isVisible = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets a value indicating whether this instance is visible.
    /// </summary>
    public bool KingsmarchVisible
    {
        get
        {
            return _KingsmarchVisible && !PoeApplicationContext.Poe2;
        }

        private set
        {
            _KingsmarchVisible = value;
            NotifyOfPropertyChange();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Joins the Guild hideout.
    /// </summary>
    public async Task JoinKingsmarch()
    {
        await _keyboardHelper.JoinKingsmarch();
    }

    /// <summary>
    /// Joins the hideout.
    /// </summary>
    public async Task JoinHideout()
    {
        if (_joiningHideout)
        {
            return;
        }

        _joiningHideout = true;
        var view = View as HideoutView;
        try
        {
            view?.SetClickThrough(true);
            await _keyboardHelper.JoinHideout();
            await Task.Delay(500);
        }
        finally
        {
            _joiningHideout = false;
            view?.SetClickThrough(false);
        }
    }

    /// <summary>
    /// Sets the window position.
    /// </summary>
    /// <param name="windowInformation">The window information.</param>
    protected override void SetWindowPosition(PoeWindowInformation windowInformation)
    {
        var value = DefaultSize * windowInformation.Height / 1080;
        var margin = SettingsService.CentredUI ? windowInformation.FlaskBarWidth * 0.8 : 0;
        Execute.OnUIThread(() =>
        {
            View.Height = ApplyAbsoluteScalingY(value);
            View.Width = ApplyAbsoluteScalingX(value);
            View.Left = ApplyScalingX(windowInformation.Position.Left + margin);
            View.Top = ApplyScalingY(windowInformation.Position.Bottom - value);
        });
    }

    /// <summary>
    /// On activate.
    /// </summary>
    protected override Task OnActivatedAsync(CancellationToken token)
    {
        SettingsService.OnSave += SettingsService_OnSave;

        return base.OnActivatedAsync(token);
    }

    /// <summary>
    /// On Deactivate.
    /// </summary>
    /// <param name="close">If closing.</param>
    protected override Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        SettingsService.OnSave -= SettingsService_OnSave;

        return base.OnDeactivateAsync(close, token);
    }

    private void SettingsService_OnSave(object sender, EventArgs e)
    {
        KingsmarchVisible = SettingsService.KingsmarchEnabled;
    }

    #endregion
}
