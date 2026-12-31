namespace PoeLurker.SessionTest;

using System.Windows;
using System.Windows.Controls;
using PoeLurker.Core.Helpers;
using PoeLurker.UI.Services;

public partial class SessionTestWindow : Window
{
    private readonly ItemInspectionSession _session = new();
    private InspectionSnapshot _displayed;
    private int _sampleNumber;

    public SessionTestWindow()
    {
        InitializeComponent();
        _session.Changed += Refresh;
        Refresh();
    }

    protected override void OnClosed(EventArgs e)
    {
        _session.Changed -= Refresh;
        _session.LeaveAsync().GetAwaiter().GetResult();
        base.OnClosed(e);
    }

    private void InviteChanged(object sender, TextChangedEventArgs e) => UpdateJoinButton();

    private void JoinSession(object sender, RoutedEventArgs e) => _session.Join(Invite.Text);

    private async void LeaveSession(object sender, RoutedEventArgs e) => await _session.LeaveAsync();

    private void SendSample(object sender, RoutedEventArgs e)
    {
        var number = ++_sampleNumber;
        var name = $"Session Test Ring {number}";
        var modifier = $"+{20 + number % 40} to maximum Life";
        var clipboard = $"Item Class: Rings\nRarity: Rare\n{name}\nIron Ring\n--------\nItem Level: 60\n--------\n{modifier}";
        var game = _session.Snapshot?.Item?.Game ?? "poe2";
        _session.Submit(new SharedInspectionItem(
            1, game, "clipboard-1", "Iron Ring", 60, "Rare", clipboard, $"{name}\nIron Ring",
            [new ItemInspectionAffix(modifier, "Prefix")]), "replace");
    }

    private void Refresh()
    {
        var current = _session.Snapshot;
        Status.Text = _session.Status is { } status
            ? current == null ? status : $"{status} · Revision {current.Revision}"
            : _session.Configured ? "Disconnected" : "The session service is not configured.";
        Feedback.Text = _session.Feedback;
        SendButton.IsEnabled = _session.CanWrite;
        LeaveButton.IsEnabled = _session.InSession;
        UpdateJoinButton();

        if (ReferenceEquals(current, _displayed))
        {
            return;
        }

        _displayed = current;
        ItemTitle.Text = current?.Item?.Title;
        Snapshot.Text = current?.Item?.ClipboardText;
        Craft.Text = current?.CraftResult is { } result ? $"{result.Action}: {result.Summary}" : null;
    }

    private void UpdateJoinButton()
    {
        if (JoinButton != null)
        {
            JoinButton.IsEnabled = _session.Configured && !string.IsNullOrWhiteSpace(Invite.Text);
        }
    }
}
