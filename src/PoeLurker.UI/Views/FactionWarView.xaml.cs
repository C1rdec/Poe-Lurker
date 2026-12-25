namespace PoeLurker.UI.Views;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PoeLurker.Core;

public partial class FactionWarView : Window
{
    private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(150),
    };
    private readonly ToolTip _holderToolTip;
    private Window _factionTarget;

    public FactionWarView()
    {
        InitializeComponent();
        _holderToolTip = (ToolTip)WeaponCastleHighlight.ToolTip;
        _holderToolTip.PlacementTarget = WeaponCastleHighlight;
        _holderToolTip.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(_holderToolTip) is HwndSource source)
            {
                Native.MakeWindowClickThrough(source.Handle);
            }
        };

        // Poll the cursor because this overlay passes mouse input through to the game.
        _hoverTimer.Tick += (_, _) => UpdateHolderToolTip();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _hoverTimer.Start();
            }
            else
            {
                _hoverTimer.Stop();
                _holderToolTip.IsOpen = false;
            }
            UpdateFactionTarget();
        };
        Loaded += (_, _) => CreateFactionTarget();
        LocationChanged += (_, _) => UpdateFactionTarget();
        FactionTiles.LayoutUpdated += (_, _) => UpdateFactionTarget();
        Closed += (_, _) => _factionTarget = null;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        SetOverlayWindowStyle(this);
        Native.MakeWindowClickThrough(new WindowInteropHelper(this).Handle);
    }

    private static void SetOverlayWindowStyle(Window window)
    {
        const uint noActivate = 0x08000000;
        const uint toolWindow = 0x00000080;
        var handle = new WindowInteropHelper(window).Handle;
        var styleIndex = (int)Native.GWL.GWL_EXSTYLE;
        var style = (uint)Native.GetWindowLong(handle, styleIndex).ToInt64();
        Native.SetWindowLong(handle, styleIndex, style | noActivate | toolWindow);
    }

    private void CreateFactionTarget()
    {
        if (_factionTarget != null)
        {
            return;
        }

        // The standings own the only pixels that receive clicks. The full overlay stays click-through.
        var content = new ContentControl
        {
            ContentTemplate = (DataTemplate)Resources["FactionMapHitTarget"],
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        content.SetBinding(ContentControl.ContentProperty, new Binding(nameof(DataContext)) { Source = this });
        _factionTarget = new Window
        {
            Owner = this,
            Content = content,
            AllowsTransparency = true,
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Topmost = true,
        };
        _factionTarget.SourceInitialized += (_, _) => SetOverlayWindowStyle(_factionTarget);
        UpdateFactionTarget();
    }

    private void UpdateFactionTarget()
    {
        if (_factionTarget == null)
        {
            return;
        }

        if (!IsVisible || !FactionTiles.IsArrangeValid || FactionTiles.ActualWidth <= 0 || FactionTiles.ActualHeight <= 0)
        {
            _factionTarget.Hide();
            return;
        }

        var start = FactionTiles.TranslatePoint(new Point(), this);
        var end = FactionTiles.TranslatePoint(new Point(FactionTiles.ActualWidth, FactionTiles.ActualHeight), this);
        var target = _factionTarget;
        target.Left = Left + start.X;
        target.Top = Top + start.Y;
        target.Width = end.X - start.X;
        target.Height = end.Y - start.Y;
        if (!target.IsVisible)
        {
            target.Show();
        }
    }

    private void UpdateHolderToolTip()
    {
        var highlight = WeaponCastleHighlight;
        var show = highlight.IsVisible && _holderToolTip.Content is string { Length: > 0 }
            && GetCursorPos(out var cursor)
            && new Rect(highlight.RenderSize).Contains(highlight.PointFromScreen(new Point(cursor.X, cursor.Y)));

        if (_holderToolTip.IsOpen != show)
        {
            _holderToolTip.IsOpen = show;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out System.Drawing.Point point);
}
