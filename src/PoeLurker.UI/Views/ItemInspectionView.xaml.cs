namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Interop;
using PoeLurker.Core;

public partial class ItemInspectionView : Window
{
    public ItemInspectionView()
    {
        InitializeComponent();
        WindowEntranceAnimation.PlayOnLoad(this, Card, startHidden: true);
    }

    internal bool IsUsingSessionControls => Card.IsUsingSessionControls;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        const uint noActivate = 0x08000000;
        const uint toolWindow = 0x00000080;
        var handle = new WindowInteropHelper(this).Handle;
        var styleIndex = (int)Native.GWL.GWL_EXSTYLE;
        var style = (uint)Native.GetWindowLong(handle, styleIndex).ToInt64();
        Native.SetWindowLong(handle, styleIndex, style | noActivate | toolWindow);
    }
}
