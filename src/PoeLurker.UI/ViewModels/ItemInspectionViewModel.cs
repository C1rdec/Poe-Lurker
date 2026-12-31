namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using ProcessLurker;

public sealed class ItemInspectionViewModel(
    DockingHelper dockingHelper,
    ProcessService processService,
    SettingsService settingsService,
    MouseLurker mouseLurker) : PoeOverlayBase(dockingHelper, processService, settingsService)
{
    private const double PanelMargin = 24;
    private bool _onRight;

    public ItemInspectionContent Inspection { get; } = new();

    internal bool IsVisible => View?.IsVisible == true;

    internal bool IsUsingSessionControls => View is PoeLurker.UI.Views.ItemInspectionView window && window.IsUsingSessionControls;

    public void Inspect(PoeItem item, string clipboardText, int clickX)
    {
        Inspection.Inspect(mouseLurker, item, clipboardText, HideView);
        if (DockingHelper.WindowInformation is { } bounds)
        {
            _onRight = clickX < bounds.Position.Left + bounds.Width / 2;
            SetWindowPosition(bounds);
        }

        ShowView();
    }

    public void Dismiss()
    {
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
        if (Inspection.IsObserving && CanShowOverlay)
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
