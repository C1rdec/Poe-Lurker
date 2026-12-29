namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PoeLurker.Core.Models;

public partial class FactionWarMapView : GameCenteredWindow
{
    private FrameworkElement _highlightedCaptureRow;

    public FactionWarMapView() => InitializeComponent();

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

    private void AnimateEntrance(object sender, RoutedEventArgs e)
    {
        Loaded -= AnimateEntrance;
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var offset = new TranslateTransform();
        MapPanel.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
        MapPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(.7, 1, TimeSpan.FromMilliseconds(90))
        {
            FillBehavior = FillBehavior.Stop,
        });
    }
}
