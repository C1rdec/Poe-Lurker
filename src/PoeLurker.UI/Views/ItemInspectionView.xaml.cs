namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Interop;
using PoeLurker.Core;

public partial class ItemInspectionView : Window
{
    private const double ItemNameRatio = 1.25;
    private const double MinimumItemNameFontSize = 38;

    public ItemInspectionView()
    {
        InitializeComponent();
    }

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

    private void AffixAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        AffixRows.FontSize = Math.Clamp(Math.Min(e.NewSize.Width * 0.068, ActualHeight * 0.1), 26, 64);
        UpdateItemNameSize();
    }

    private void AffixSizeChanged(object sender, SizeChangedEventArgs e) => UpdateItemNameSize();

    private void UpdateItemNameSize()
    {
        var scale = AffixRows.ActualWidth > 0 && AffixRows.ActualHeight > 0
            ? Math.Min(1, Math.Min(AffixScale.ActualWidth / AffixRows.ActualWidth, AffixScale.ActualHeight / AffixRows.ActualHeight))
            : 0;
        // Match the rendered affix size after the Viewbox fits the full list.
        ItemName.FontSize = Math.Max(MinimumItemNameFontSize, Math.Round(AffixRows.FontSize * scale * ItemNameRatio));
    }
}
