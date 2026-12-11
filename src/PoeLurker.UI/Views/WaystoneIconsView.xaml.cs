namespace PoeLurker.UI.Views;

using System.Windows.Controls;
using System.Windows.Threading;

public partial class WaystoneIconsView : UserControl
{
    public WaystoneIconsView()
    {
        InitializeComponent();
    }

    private void FocusModifierSearch(object sender, EventArgs e)
    {
        if (AvailableModifiers.Tag is TextBox search)
        {
            Dispatcher.InvokeAsync(() =>
            {
                search.Focus();
                search.SelectAll();
            }, DispatcherPriority.Input);
        }
    }
}
