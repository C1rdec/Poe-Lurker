namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Patreon.Models;

public sealed class ItemInspectionContent : PropertyChangedBase
{
    private MouseLurker _mouse;
    private EventHandler<MouseLurker.InspectionSelectionEventArgs> _selectionHandler;
    private IReadOnlyList<ItemInspectionAffix> _affixes = [];

    public string ItemName { get; private set; }
    public Rarity Rarity { get; private set; }
    public bool HasItem => ItemName != null;
    public bool IsObserving => _selectionHandler != null;
    public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(_affixes);

    public void Inspect(MouseLurker mouse, PoeItem item, string clipboardText, System.Action onSelectionEnded = null)
    {
        StopObserving();
        var baseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        EventHandler<MouseLurker.InspectionSelectionEventArgs> selectionHandler = null;
        selectionHandler = (_, capture) => Execute.OnUIThread(() =>
        {
            if (_selectionHandler != selectionHandler)
            {
                return;
            }

            var currentBaseType = ItemInspectionAffixes.GetBaseType(capture.ClipboardText, capture.Item.BaseType);
            var current = GetAffixes(capture.Item, capture.ClipboardText);
            if (ItemInspectionAffixes.TryRefresh(baseType, _affixes, currentBaseType, current, out var refreshed))
            {
                UpdateItem(capture.Item, capture.ClipboardText, refreshed);
                capture.Handled = true;
            }
            else if (onSelectionEnded != null)
            {
                StopObserving();
                onSelectionEnded();
            }
        });

        _mouse = mouse;
        _selectionHandler = selectionHandler;
        _mouse.InspectionItemSelected += selectionHandler;
        UpdateItem(item, clipboardText, GetAffixes(item, clipboardText));
    }

    public void StopObserving()
    {
        if (_mouse != null)
        {
            _mouse.InspectionItemSelected -= _selectionHandler;
            _mouse = null;
            _selectionHandler = null;
        }
    }

    public void Clear()
    {
        StopObserving();
        SetItem(null, Rarity.Unknown, []);
    }

    private void UpdateItem(PoeItem item, string clipboardText, IReadOnlyList<ItemInspectionAffix> affixes) =>
        SetItem(ItemInspectionAffixes.GetItemTitle(clipboardText, item.Name ?? item.BaseType), item.Rarity, affixes);

    private void SetItem(string name, Rarity rarity, IReadOnlyList<ItemInspectionAffix> affixes)
    {
        ItemName = name;
        Rarity = rarity;
        _affixes = affixes;
        NotifyOfPropertyChange(nameof(ItemName));
        NotifyOfPropertyChange(nameof(Rarity));
        NotifyOfPropertyChange(nameof(AffixGroups));
        NotifyOfPropertyChange(nameof(HasItem));
    }

    private static IReadOnlyList<ItemInspectionAffix> GetAffixes(PoeItem item, string clipboardText) =>
        ItemInspectionAffixes.GetAffixes(clipboardText, item.Affixes?.Select(affix => affix.ActualValue) ?? []);
}
