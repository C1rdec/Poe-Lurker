namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.Services;

public sealed class ItemInspectionContent : PropertyChangedBase
{
    private MouseLurker _mouse;
    private EventHandler<MouseLurker.InspectionSelectionEventArgs> _selectionHandler;
    private IReadOnlyList<ItemInspectionAffix> _affixes = [];
    private ItemInspectionSession _session;
    private InspectionSnapshot _shown;
    private SharedInspectionItem _item;
    private string _soloBaseType;

    public string ItemName { get; private set; }
    public Rarity Rarity { get; private set; }
    public bool HasItem => ItemName != null;
    public bool IsObserving => _selectionHandler != null;
    public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(_affixes);
    public string SessionStatus => _session?.Status;
    public string SessionFeedback => _session?.Feedback;
    public bool HasSession => _session?.InSession == true;
    public bool CanShareSession => HasItem && _session?.CanCreate == true;
    public bool CanCopyJoinCode => HasSession;
    public bool CanCopyInvite => HasSession;

    public Task ShareSession() => _session.ShareAsync(_item);
    public void LeaveSession() => _session?.Leave();

    public void CopyJoinCode() => CopySessionText(_session?.JoinCode);

    public void CopyInvite() => CopySessionText(_session?.Invite);

    private static void CopySessionText(string text)
    {
        if (text != null)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                // The clipboard is busy. The menu action can be retried.
            }
        }
    }

    internal void AttachSession(ItemInspectionSession session)
    {
        _session = session;
        _session.Changed += OnSessionChanged;
        OnSessionChanged();
    }

    internal void DetachSession()
    {
        if (_session != null)
        {
            _session.Changed -= OnSessionChanged;
            _session = null;
        }
    }

    public void Inspect(MouseLurker mouse, PoeItem item, string clipboardText, System.Action onSelectionEnded = null)
    {
        StopObserving();
        _soloBaseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        EventHandler<MouseLurker.InspectionSelectionEventArgs> selectionHandler = null;
        selectionHandler = (_, capture) => Execute.OnUIThread(() =>
        {
            if (_selectionHandler != selectionHandler)
            {
                return;
            }

            var currentBaseType = ItemInspectionAffixes.GetBaseType(capture.ClipboardText, capture.Item.BaseType);
            var current = GetAffixes(capture.Item, capture.ClipboardText);
            var baseType = HasSession ? _item?.BaseType : _soloBaseType;
            if (baseType != null && ItemInspectionAffixes.TryRefresh(baseType, _affixes, currentBaseType, current, out var refreshed))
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
        _item = null;
        _shown = null;
        SetItem(null, Rarity.Unknown, []);
    }

    private void UpdateItem(PoeItem item, string clipboardText, IReadOnlyList<ItemInspectionAffix> affixes)
    {
        var title = ItemInspectionAffixes.GetItemTitle(clipboardText, item.Name ?? item.BaseType);
        var shared = new SharedInspectionItem(1, PoeApplicationContext.Poe2 ? "poe2" : "poe1", "clipboard-1",
            ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType), item.ItemLevel, item.Rarity.ToString(),
            clipboardText, title, affixes);
        if (HasSession)
        {
            _session.Submit(shared, "replace");
            return;
        }

        _item = shared;
        SetItem(title, item.Rarity, affixes);
    }

    private void OnSessionChanged()
    {
        if (_session.Snapshot is { } snapshot && snapshot != _shown)
        {
            _shown = snapshot;
            _item = snapshot.Item;
            Enum.TryParse<Rarity>(_item.Rarity, out var rarity);
            SetItem(_item.Title, rarity, _item.Affixes);
        }

        if (!HasSession)
        {
            _shown = null;
            _soloBaseType = _item?.BaseType;
        }

        NotifyOfPropertyChange(nameof(SessionStatus));
        NotifyOfPropertyChange(nameof(SessionFeedback));
        NotifyOfPropertyChange(nameof(HasSession));
        NotifyOfPropertyChange(nameof(CanShareSession));
        NotifyOfPropertyChange(nameof(CanCopyJoinCode));
        NotifyOfPropertyChange(nameof(CanCopyInvite));
    }

    private void SetItem(string name, Rarity rarity, IReadOnlyList<ItemInspectionAffix> affixes)
    {
        ItemName = name;
        Rarity = rarity;
        _affixes = affixes;
        NotifyOfPropertyChange(nameof(ItemName));
        NotifyOfPropertyChange(nameof(Rarity));
        NotifyOfPropertyChange(nameof(AffixGroups));
        NotifyOfPropertyChange(nameof(HasItem));
        NotifyOfPropertyChange(nameof(CanShareSession));
    }

    private static IReadOnlyList<ItemInspectionAffix> GetAffixes(PoeItem item, string clipboardText) =>
        ItemInspectionAffixes.GetAffixes(clipboardText, item.Affixes?.Select(affix => affix.ActualValue) ?? []);
}
