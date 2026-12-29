namespace PoeLurker.UI.Views;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;

public abstract class GameCenteredWindow : Window
{
    private const double GameWidthFraction = .62;
    private const double GameHeightFraction = .71;

    public Native.Rect? GameBounds { get; set; }

    public IntPtr GameWindowHandle { get; set; }

    protected void AnimateEntranceOnLoad(
        FrameworkElement panel, double verticalOffset, double initialOpacity, int slideMilliseconds, int fadeMilliseconds)
    {
        Loaded += AnimateEntrance;

        void AnimateEntrance(object sender, RoutedEventArgs e)
        {
            Loaded -= AnimateEntrance;
            if (!SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            var offset = new TranslateTransform();
            panel.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(verticalOffset, 0, TimeSpan.FromMilliseconds(slideMilliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            });
            panel.BeginAnimation(OpacityProperty, new DoubleAnimation(initialOpacity, 1, TimeSpan.FromMilliseconds(fadeMilliseconds))
            {
                FillBehavior = FillBehavior.Stop,
            });
        }
    }

    internal static Dictionary<string, object> CreateSettings(DockingHelper docking)
    {
        var settings = new Dictionary<string, object> { [nameof(GameWindowHandle)] = docking.GameWindowHandle };
        if (docking.TryGetWindowBounds(out var bounds))
        {
            settings[nameof(WindowStartupLocation)] = WindowStartupLocation.Manual;
            settings[nameof(GameBounds)] = bounds;
        }

        return settings;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        if (!ShowInTaskbar)
        {
            const uint toolWindow = 0x00000080;
            var styleIndex = (int)Native.GWL.GWL_EXSTYLE;
            var style = (uint)Native.GetWindowLong(handle, styleIndex).ToInt64();
            Native.SetWindowLong(handle, styleIndex, style | toolWindow);
        }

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

        // A very small game window can hit the overlay's minimum size.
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
