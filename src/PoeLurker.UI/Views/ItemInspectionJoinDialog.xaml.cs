namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Input;

public partial class ItemInspectionJoinDialog : Window
{
    public ItemInspectionJoinDialog()
    {
        InitializeComponent();
    }

    internal string JoinCode => Invite.Text;

    private void DragHeader(object sender, MouseButtonEventArgs e) => DragMove();

    private void CancelDialog(object sender, RoutedEventArgs e) => DialogResult = false;

    private void AcceptInvite(object sender, RoutedEventArgs e) => DialogResult = true;
}
