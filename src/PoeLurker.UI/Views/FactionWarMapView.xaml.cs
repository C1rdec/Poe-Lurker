namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Input;
using PoeLurker.Core.Models;

public partial class FactionWarMapView : GameCenteredWindow
{
    private FrameworkElement _highlightedCaptureRow;

    public FactionWarMapView()
    {
        InitializeComponent();
        WindowEntranceAnimation.PlayOnLoad(this, MapPanel, verticalOffset: 8, initialOpacity: .7, slideMilliseconds: 160, fadeMilliseconds: 90);
    }

    private void HighlightCapture(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FactionWarCastle castle } row)
        {
            _highlightedCaptureRow = row;
            CastleMap.CaptureHighlightIndex = castle.Index;
        }
    }

    private void ClearCaptureRowHighlight(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, _highlightedCaptureRow))
        {
            ClearCaptureHighlight(sender, e);
        }
    }

    private void ClearCaptureHighlight(object sender, RoutedEventArgs e)
    {
        _highlightedCaptureRow = null;
        CastleMap.CaptureHighlightIndex = null;
    }

    internal void FocusMap()
    {
        if (IsVisible && (IsActive || Activate()))
        {
            Keyboard.Focus(CastleMap);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Keyboard.Focus(CastleMap);
    }
}
