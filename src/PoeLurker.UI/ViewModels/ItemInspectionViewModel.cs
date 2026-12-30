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
    private EventHandler<(PoeItem Item, string ClipboardText)> _selectionHandler;
    private bool _onRight;
    private IReadOnlyList<ItemInspectionAffix> _affixes = [];

    public string ItemName { get; private set; }
    public Rarity Rarity { get; private set; }
    public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(_affixes);

    public void Inspect(PoeItem item, string clipboardText, int clickX)
    {
        StopObservingSelection();
        var baseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        EventHandler<(PoeItem Item, string ClipboardText)> selectionHandler = null;
        selectionHandler = (_, capture) => Execute.BeginOnUIThread(() =>
        {
            if (_selectionHandler == selectionHandler)
            {
                RefreshSelection(baseType, capture.Item, capture.ClipboardText);
            }
        });
        _selectionHandler = selectionHandler;
        mouseLurker.InspectionItemSelected += selectionHandler;
        UpdateItem(item, clipboardText, GetAffixes(item, clipboardText));
        if (DockingHelper.WindowInformation is { } bounds)
        {
            _onRight = clickX < bounds.Position.Left + bounds.Width / 2;
            SetWindowPosition(bounds);
        }

        ShowView();
    }

    public void Dismiss()
    {
        StopObservingSelection();
        HideView();
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close)
        {
            StopObservingSelection();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }

    protected override void ShowView()
    {
        if (_selectionHandler != null && DockingHelper.CanShowOverlay)
        {
            base.ShowView();
        }
    }

    private void StopObservingSelection()
    {
        mouseLurker.InspectionItemSelected -= _selectionHandler;
        _selectionHandler = null;
    }

    private void RefreshSelection(string previousBaseType, PoeItem item, string clipboardText)
    {
        var baseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        if (!ItemInspectionAffixes.TryRefresh(previousBaseType, _affixes, baseType, GetAffixes(item, clipboardText), out var refreshed))
        {
            Dismiss();
            return;
        }

        UpdateItem(item, clipboardText, refreshed);
    }

    private void UpdateItem(PoeItem item, string clipboardText, IReadOnlyList<ItemInspectionAffix> affixes)
    {
        ItemName = ItemInspectionAffixes.GetItemTitle(clipboardText, item.Name ?? item.BaseType);
        Rarity = item.Rarity;
        _affixes = affixes;

        NotifyOfPropertyChange(nameof(ItemName));
        NotifyOfPropertyChange(nameof(Rarity));
        NotifyOfPropertyChange(nameof(AffixGroups));
    }

    private static IReadOnlyList<ItemInspectionAffix> GetAffixes(PoeItem item, string clipboardText) =>
        ItemInspectionAffixes.GetAffixes(clipboardText, item.Affixes?.Select(affix => affix.ActualValue) ?? []);

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        if (!DockingHelper.CanShowOverlay)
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
