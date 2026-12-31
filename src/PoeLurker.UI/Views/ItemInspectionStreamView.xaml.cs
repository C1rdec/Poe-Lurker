namespace PoeLurker.UI.Views;

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MahApps.Metro.Controls;
using PoeLurker.Core;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.ViewModels;

public partial class ItemInspectionStreamView : MetroWindow
{
    private const int WmNonClientLeftButtonDown = 0x00A1;
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private SettingsService _settings;
    private bool _restoringPosition;
    private StreamWindowResize _resize;
    private HwndSource _resizeOutline;

    public ItemInspectionStreamView()
    {
        InitializeComponent();
        WindowEntranceAnimation.PlayOnShow(this, Card);
    }

    internal void RestorePlacement(SettingsService settings, bool resetPosition)
    {
        _settings = settings;
        if (settings.ItemInspectionWindowBounds is not { } bounds)
        {
            return;
        }

        if (double.IsFinite(bounds.Width) && bounds.Width >= MinWidth)
        {
            Width = bounds.Width;
        }

        if (double.IsFinite(bounds.Height) && bounds.Height >= MinHeight)
        {
            Height = bounds.Height;
        }

        if (!resetPosition && double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.Left;
            Top = bounds.Top;
            _restoringPosition = true;
        }
    }

    internal void ShowAtDefaultPosition()
    {
        FinishResize(commit: false);
        WindowState = WindowState.Normal;
        CenterOnPrimaryScreen();
        Activate();
        SavePlacement();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(HandleResizeMessage);
            if (_restoringPosition && !IsDragAreaOnScreen(source.Handle))
            {
                CenterOnPrimaryScreen();
            }
        }
    }

    private void CenterOnPrimaryScreen()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
        Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
    }

    private bool IsDragAreaOnScreen(IntPtr handle)
    {
        var bounds = new Native.Rect();
        if (!Native.GetWindowRect(handle, ref bounds))
        {
            return false;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var dragArea = new Native.Rect
        {
            Left = bounds.Left + (int)Math.Ceiling(6 * dpi.DpiScaleX),
            Top = bounds.Top + (int)Math.Ceiling(6 * dpi.DpiScaleY),
            Right = bounds.Right - (int)Math.Ceiling(100 * dpi.DpiScaleX),
            Bottom = bounds.Top + (int)Math.Ceiling(36 * dpi.DpiScaleY),
        };
        return MonitorFromRect(ref dragArea, 0) != IntPtr.Zero;
    }

    private void SavePlacement()
    {
        var bounds = RestoreBounds;
        if (_settings == null || bounds.IsEmpty)
        {
            return;
        }

        try
        {
            _settings.ItemInspectionWindowBounds = new(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not save the Affix Lens window placement.");
        }
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (WindowState == WindowState.Normal)
        {
            DragMove();
            SavePlacement();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (_resize != null)
        {
            FinishResize(commit: false);
            e.Handled = true;
        }
        else if (DataContext is ItemInspectionStreamViewModel viewModel)
        {
            viewModel.Inspection.Clear();
            e.Handled = true;
        }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_resize != null)
        {
            UpdateResizeOutline(PointToScreen(e.GetPosition(this)));
            e.Handled = true;
        }
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (_resize != null)
        {
            FinishResize(commit: true, PointToScreen(e.GetPosition(this)));
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        FinishResize(commit: false);
    }

    protected override void OnClosed(EventArgs e)
    {
        FinishResize(commit: false);
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SavePlacement();
        base.OnClosing(e);
    }

    private IntPtr HandleResizeMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmNonClientLeftButtonDown || WindowState != WindowState.Normal || _resize != null ||
            !StreamWindowResize.TryGetEdges(wParam.ToInt32(), out var edges))
        {
            return IntPtr.Zero;
        }

        var bounds = new Native.Rect();
        if (!Native.GetWindowRect(handle, ref bounds) || !CaptureMouse())
        {
            return IntPtr.Zero;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var minimumSize = new Size(Math.Ceiling(MinWidth * dpi.DpiScaleX), Math.Ceiling(MinHeight * dpi.DpiScaleY));
        var start = new Point(unchecked((short)lParam.ToInt64()), unchecked((short)(lParam.ToInt64() >> 16)));
        _resize = new StreamWindowResize(bounds, start, minimumSize, edges);
        _resizeOutline = new HwndSource(new HwndSourceParameters("Affix Lens resize outline")
        {
            Width = 1,
            Height = 1,
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP
            ExtendedWindowStyle = 0x080000A0, // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
            UsesPerPixelOpacity = true,
        })
        {
            RootVisual = new Border
            {
                BorderBrush = Brushes.LightSteelBlue,
                BorderThickness = new Thickness(2),
                IsHitTestVisible = false,
            },
        };

        Cursor = _resize.Cursor;
        UpdateResizeOutline(start);
        handled = true;
        return IntPtr.Zero;
    }

    private void UpdateResizeOutline(Point cursor) =>
        StreamWindowResize.SetBounds(_resizeOutline.Handle, _resize.GetBounds(cursor), showOutline: true);

    private void FinishResize(bool commit, Point cursor = default)
    {
        if (_resize is not { } resize)
        {
            return;
        }

        _resize = null;
        if (commit)
        {
            StreamWindowResize.SetBounds(new WindowInteropHelper(this).Handle, resize.GetBounds(cursor), showOutline: false);
            SavePlacement();
        }

        _resizeOutline?.Dispose();
        _resizeOutline = null;
        ClearValue(CursorProperty);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Native.Rect rect, uint flags);
}
