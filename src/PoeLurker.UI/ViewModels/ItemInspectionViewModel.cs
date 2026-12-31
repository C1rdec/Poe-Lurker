namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Views;
using ProcessLurker;

public sealed class ItemInspectionViewModel(
    DockingHelper dockingHelper,
    ProcessService processService,
    SettingsService settingsService,
    MouseLurker mouseLurker,
    ItemInspectionContent inspection = null) : PoeOverlayBase(dockingHelper, processService, settingsService)
{
    private const double PanelMargin = 24;
    private bool _onRight;
    private bool _showRequested;

    public ItemInspectionContent Inspection { get; } = inspection ?? new();

    internal bool IsVisible => View?.IsVisible == true;

    internal bool IsOnRight => _onRight;

    internal bool IsUsingSessionControls => View is ItemInspectionView window && window.IsUsingSessionControls;

    public void Inspect(PoeItem item, string clipboardText, int clickX)
    {
        Inspection.Inspect(mouseLurker, item, clipboardText, Dismiss);
        if (DockingHelper.WindowInformation is { } bounds)
        {
            _onRight = clickX < bounds.Position.Left + bounds.Width / 2;
            SetWindowPosition(bounds);
        }

        _showRequested = true;
        ShowView();
    }

    internal void Open(bool onRight = false)
    {
        _onRight = onRight;
        SetWindowPosition(DockingHelper.WindowInformation);

        if (Inspection.HasItem)
        {
            Inspection.Observe(mouseLurker, Dismiss);
        }

        _showRequested = true;
        ShowView();
    }

    public void Dismiss()
    {
        _showRequested = false;
        Inspection.StopObserving();
        HideView();
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close)
        {
            Inspection.StopObserving();
            Inspection.DetachSession();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }

    protected override void ShowView()
    {
        if (_showRequested && CanShowOverlay)
        {
            base.ShowView();
        }
    }

    private bool CanShowOverlay => (SettingsService.AffixLensEnabled || Inspection.HasSession) && !SettingsService.AffixLensStreamerMode
        && DockingHelper.CanShowOverlay;

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        if (!CanShowOverlay)
        {
            HideView();
        }
    }

    protected override void SetWindowPosition(PoeWindowInformation bounds)
    {
        if (bounds == null)
        {
            return;
        }

        Execute.OnUIThread(() =>
        {
            if (View == null)
            {
                return;
            }

            var halfWidth = ApplyScalingX(bounds.Width / 2);
            View.Left = ApplyScalingX(bounds.Position.Left) + (_onRight ? halfWidth : 0) + PanelMargin;
            View.Top = ApplyScalingY(bounds.Position.Top) + PanelMargin;
            View.Width = Math.Max(1, halfWidth - 2 * PanelMargin);
            View.Height = Math.Max(1, ApplyScalingY(bounds.Height) - 2 * PanelMargin);
        });
    }
}
