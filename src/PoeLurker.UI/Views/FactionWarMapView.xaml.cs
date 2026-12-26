namespace PoeLurker.UI.Views;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PoeLurker.Core;
using PoeLurker.Core.Models;

public partial class FactionWarMapView : Window
{
    private const double GameWidthFraction = .62;
    private const double GameHeightFraction = .71;
    private FrameworkElement _highlightedCaptureRow;

    public FactionWarMapView() => InitializeComponent();

    public Native.Rect? GameBounds { get; set; }

    public IntPtr GameWindowHandle { get; set; }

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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (GameBounds is not { } bounds)
        {
            return;
        }

        var gameWidth = bounds.Right - bounds.Left;
        var gameHeight = bounds.Bottom - bounds.Top;
        if (gameWidth <= 0 || gameHeight <= 0)
        {
            return;
        }

        var width = (int)Math.Round(gameWidth * GameWidthFraction);
        var height = (int)Math.Round(gameHeight * GameHeightFraction);
        var left = bounds.Left + (gameWidth - width) / 2;
        var top = bounds.Top + (gameHeight - height) / 2;
        var handle = new WindowInteropHelper(this).Handle;
        const uint keepZOrder = 0x0004;
        const uint noActivate = 0x0010;
        const uint noResize = 0x0001;
        Native.Rect placed = default;
        // The game bounds and window placement use the same Win32 screen coordinates.
        if (!SetWindowPos(handle, IntPtr.Zero, left, top, width, height, keepZOrder | noActivate)
            || !Native.GetWindowRect(handle, ref placed))
        {
            return;
        }

        // A very small game window can hit the map's minimum size.
        var centeredLeft = bounds.Left + (gameWidth - (placed.Right - placed.Left)) / 2;
        var centeredTop = bounds.Top + (gameHeight - (placed.Bottom - placed.Top)) / 2;
        if (centeredLeft != placed.Left || centeredTop != placed.Top)
        {
            SetWindowPos(handle, IntPtr.Zero, centeredLeft, centeredTop, 0, 0, noResize | keepZOrder | noActivate);
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        // Allow focus to settle before distinguishing a return to the game from another app taking focus.
        Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible && !IsActive && GameWindowHandle != IntPtr.Zero && Native.GetForegroundWindow() == GameWindowHandle)
            {
                Close();
            }
        }, DispatcherPriority.Input);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
