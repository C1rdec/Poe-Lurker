namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Input;

public partial class ItemInspectionJoinDialog : Window
{
    private readonly string _lastSuccessfulJoinCode;

    public ItemInspectionJoinDialog()
        : this(null)
    {
    }

    internal ItemInspectionJoinDialog(string lastSuccessfulJoinCode)
    {
        InitializeComponent();
        _lastSuccessfulJoinCode = lastSuccessfulJoinCode;
        RejoinSection.Visibility = string.IsNullOrEmpty(lastSuccessfulJoinCode) ? Visibility.Collapsed : Visibility.Visible;
        Invite.TextChanged += (_, _) => JoinButton.IsEnabled = !string.IsNullOrWhiteSpace(Invite.Text);
    }

    internal string JoinCode { get; private set; }

    private void DragHeader(object sender, MouseButtonEventArgs e) => DragMove();

    private void RejoinLastSession(object sender, RoutedEventArgs e)
    {
        JoinCode = _lastSuccessfulJoinCode;
        DialogResult = true;
    }

    private void AcceptInvite(object sender, RoutedEventArgs e)
    {
        JoinCode = Invite.Text;
        DialogResult = true;
    }
}
