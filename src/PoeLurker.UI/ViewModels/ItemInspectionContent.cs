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
    private ItemInspectionWindowService _windowService;
    private SharedInspectionItem _item;
    private string _soloBaseType;
    private string _clipboardNotice;
    private int _clipboardNoticeVersion;

    public string ItemName { get; private set; }
    public Rarity Rarity { get; private set; }
    public bool HasItem => ItemName != null;

    public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(_affixes);
    public string SessionStatus => _session?.Status ?? _session?.Feedback;
    public bool IsSessionConnecting => _session?.Status is "Connecting…" or "Reconnecting…";
    public bool ShowSessionProgress => IsSessionConnecting || _session?.IsCreating == true;
    public string SessionFeedback => _session?.Status != null ? _session.Feedback ?? _clipboardNotice : null;
    public bool HasSession => _session?.InSession == true;
    public bool ShowSessionMenu => _session?.SessionsAvailable == true || HasSession;
    public bool CanJoinSession => _session?.CanJoin == true;
    public bool ShowShareSession => _session?.CanShare == true && !HasSession;
    public bool CanShareSession => _session?.CanCreate == true;
    public bool CanCopyJoinCode => HasSession;

    internal string LastSuccessfulJoinCode => _session?.LastSuccessfulJoinCode;

    internal Task JoinSession(string code, bool fromOverlay) =>
        CanJoinSession ? _windowService.JoinAsync(code, fromOverlay) : Task.CompletedTask;
    public Task LeaveSession() => _session?.LeaveAsync() ?? Task.CompletedTask;

    public async Task ShareSession()
    {
        if (_session is not { } session || !CanShareSession)
        {
            return;
        }

        var code = await session.ShareAsync(_item);
        if (code != null && session == _session && code == session.JoinCode)
        {
            CopyJoinCode();
        }
    }

    public void CopyJoinCode()
    {
        if (_session?.JoinCode is not { } code)
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(code);
            _ = ShowClipboardNoticeAsync("Join code copied");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _ = ShowClipboardNoticeAsync("Could not copy join code");
        }
    }

    private async Task ShowClipboardNoticeAsync(string message)
    {
        var version = ++_clipboardNoticeVersion;
        Set(ref _clipboardNotice, message, nameof(SessionFeedback));
        await Task.Delay(TimeSpan.FromSeconds(4));
        if (version == _clipboardNoticeVersion)
        {
            Set(ref _clipboardNotice, null, nameof(SessionFeedback));
        }
    }

    internal void AttachSession(ItemInspectionSession session, ItemInspectionWindowService windowService)
    {
        _session = session;
        _windowService = windowService;
        _session.Changed += OnSessionChanged;
        OnSessionChanged();
    }

    internal void DetachSession()
    {
        if (_session != null)
        {
            _session.Changed -= OnSessionChanged;
            _session = null;
            _windowService = null;
            _clipboardNotice = null;
        }
    }

    public void Inspect(MouseLurker mouse, PoeItem item, string clipboardText, System.Action onSelectionEnded = null)
    {
        _soloBaseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        Observe(mouse, onSelectionEnded);
        UpdateItem(item, clipboardText, GetAffixes(item, clipboardText));
    }

    internal void Observe(MouseLurker mouse, System.Action onSelectionEnded)
    {
        StopObserving();
        EventHandler<MouseLurker.InspectionSelectionEventArgs> selectionHandler = null;
        selectionHandler = (_, capture) => Execute.OnUIThread(() =>
        {
            if (_selectionHandler != selectionHandler)
            {
                return;
            }

            if (TryRefresh(capture.Item, capture.ClipboardText))
            {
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

    internal bool TryRefreshDismissedItem(PoeItem item, string clipboardText) =>
        _item != null && ItemInspectionAffixes.MatchesCraftingItem(
            _item.ItemLevel, Rarity, _item.Title,
            item.ItemLevel, item.Rarity, ItemInspectionAffixes.GetItemTitle(clipboardText, item.Name ?? item.BaseType))
        && TryRefresh(item, clipboardText, matchRolls: Rarity is not (Rarity.Rare or Rarity.Unique));

    private bool TryRefresh(PoeItem item, string clipboardText, bool matchRolls = false)
    {
        var baseType = HasSession ? _item?.BaseType : _soloBaseType;
        var currentBaseType = ItemInspectionAffixes.GetBaseType(clipboardText, item.BaseType);
        if (!ItemInspectionAffixes.TryRefresh(
            baseType, _affixes, currentBaseType, GetAffixes(item, clipboardText), out var refreshed, matchRolls))
        {
            return false;
        }

        UpdateItem(item, clipboardText, refreshed);
        return true;
    }

    public void Clear()
    {
        StopObserving();
        _item = null;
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
        var displayItem = _session.DisplayItem;
        if (_session.Snapshot != null && !ReferenceEquals(_item, displayItem)
            && !ItemInspectionSession.SameCapturedItem(_item, displayItem))
        {
            _item = displayItem;
            var rarity = Enum.TryParse<Rarity>(_item?.Rarity, out var parsed) ? parsed : Rarity.Unknown;
            SetItem(_item?.Title, rarity, _item?.Affixes ?? []);
        }

        if (!HasSession)
        {
            _soloBaseType = _item?.BaseType;
            _clipboardNotice = null;
        }

        NotifyOfPropertyChange(nameof(SessionStatus));
        NotifyOfPropertyChange(nameof(IsSessionConnecting));
        NotifyOfPropertyChange(nameof(ShowSessionProgress));
        NotifyOfPropertyChange(nameof(SessionFeedback));
        NotifyOfPropertyChange(nameof(HasSession));
        RefreshSessionActions();
        NotifyOfPropertyChange(nameof(CanCopyJoinCode));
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
    }

    internal void RefreshSessionActions()
    {
        NotifyOfPropertyChange(nameof(ShowSessionMenu));
        NotifyOfPropertyChange(nameof(CanJoinSession));
        NotifyOfPropertyChange(nameof(ShowShareSession));
        NotifyOfPropertyChange(nameof(CanShareSession));
    }

    private static IReadOnlyList<ItemInspectionAffix> GetAffixes(PoeItem item, string clipboardText) =>
        ItemInspectionAffixes.GetAffixes(clipboardText, item.Affixes?.Select(affix => affix.ActualValue) ?? []);
}
