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
    private bool _isStreamerMode;

    public string ItemName { get; private set; }
    public Rarity Rarity { get; private set; }
    public bool HasItem => ItemName != null;
    public bool IsObserving => _selectionHandler != null;

    public bool IsStreamerMode
    {
        get => _isStreamerMode;
        internal set
        {
            if (Set(ref _isStreamerMode, value))
            {
                RefreshSessionActions();
            }
        }
    }

    public IEnumerable<ItemInspectionAffixGroup> AffixGroups => ItemInspectionAffixes.GetGroups(_affixes);
    public string SessionStatus => _session?.Status ?? _session?.Feedback;
    public bool IsSessionConnecting => _session?.Status is "Connecting…" or "Reconnecting…";
    public bool ShowSessionProgress => IsSessionConnecting || _session?.IsCreating == true;
    public string SessionFeedback => _session?.Status != null ? _session.Feedback ?? _clipboardNotice : null;
    public bool HasSession => _session?.InSession == true;
    public bool ShowSessionMenu => IsStreamerMode || HasSession;
    public bool CanJoinSession => IsStreamerMode && _session?.CanJoin == true;
    public bool ShowShareSession => IsStreamerMode && _session?.CanShare == true && !HasSession;
    public bool CanShareSession => IsStreamerMode && _session?.CanCreate == true;
    public bool CanCopyJoinCode => HasSession;

    internal string LastSuccessfulJoinCode => _session?.LastSuccessfulJoinCode;

    public Task JoinSession(string code) => CanJoinSession ? _windowService.JoinAsync(code) : Task.CompletedTask;
    public void LeaveSession() => _session?.Leave();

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
