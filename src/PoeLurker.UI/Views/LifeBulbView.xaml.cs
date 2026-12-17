//-----------------------------------------------------------------------
// <copyright file="LifeBulbView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using PoeLurker.Core;

/// <summary>
/// Interaction logic for LifeBulbView.xaml.
/// </summary>
public partial class LifeBulbView : Window
{
    private Window _parent;
    private Window _ratioWindow;

    /// <summary>
    /// Initializes a new instance of the <see cref="LifeBulbView"/> class.
    /// </summary>
    public LifeBulbView()
    {
        InitializeComponent();
        HideFromAltTab();
        Loaded += (_, _) => UpdateRatioWindowVisibility();
        IsVisibleChanged += (_, _) => UpdateRatioWindowVisibility();
        LocationChanged += (_, _) => UpdateRatioWindowBounds();
        SizeChanged += (_, _) => UpdateRatioWindowBounds();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        const uint noActivate = 0x08000000;
        var handle = new WindowInteropHelper(this).Handle;
        var styleIndex = (int)Native.GWL.GWL_EXSTYLE;
        var style = (uint)Native.GetWindowLong(handle, styleIndex).ToInt64();
        Native.SetWindowLong(handle, styleIndex, style | noActivate);

        // Painted pixels in a layered window receive mouse input. Put the ratio and chart
        // in a click-through window so only the settings button receives clicks.
        Overlay.Children.Remove(RatioDisplay);
        _ratioWindow = new Window
        {
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Content = RatioDisplay,
            Focusable = false,
            IsHitTestVisible = false,
            Owner = this,
            ShowActivated = false,
            ShowInTaskbar = false,
            Topmost = true,
            WindowStyle = WindowStyle.None,
        };
        _ratioWindow.SourceInitialized += (sender, _) =>
            Native.MakeWindowClickThrough(new WindowInteropHelper((Window)sender).Handle);
        _ratioWindow.Closed += (_, _) => _ratioWindow = null;
        _ratioWindow.SetBinding(DataContextProperty, new Binding(nameof(DataContext)) { Source = this });
    }

    private void UpdateRatioWindowVisibility()
    {
        if (IsLoaded && IsVisible)
        {
            UpdateRatioWindowBounds();
            _ratioWindow?.Show();
        }
        else
        {
            _ratioWindow?.Hide();
        }
    }

    private void UpdateRatioWindowBounds()
    {
        if (_ratioWindow == null || !IsVisible)
        {
            return;
        }

        // Apply the current bounds explicitly because the game docks this window after it loads.
        _ratioWindow.Left = Left;
        _ratioWindow.Top = Top;
        _ratioWindow.Width = ActualWidth;
        _ratioWindow.Height = ActualHeight;
    }

    private void RatioDisplay_LayoutUpdated(object sender, EventArgs e)
    {
        if (_ratioWindow?.IsVisible != true || !ChaosOrb.IsArrangeValid)
        {
            return;
        }

        // Both windows have the same bounds. Translate within the click-through window
        // to include the Viewbox scale and the current width of the ratio text.
        var orbCorner = ChaosOrb.TranslatePoint(new Point(ChaosOrb.ActualWidth, 0), RatioDisplay);
        var width = OpenDivineRatioSettings.Width;
        var height = OpenDivineRatioSettings.Height;
        SettingsButtonOffset.X = Math.Clamp(orbCorner.X + 5 - width / 2, 0, Math.Max(0, ActualWidth - width));
        SettingsButtonOffset.Y = Math.Clamp(orbCorner.Y - 7 - height / 2, 0, Math.Max(0, ActualHeight - height));
    }

    /// <summary>
    /// Raises the <see cref="E:System.Windows.Window.Closed" /> event.
    /// </summary>
    /// <param name="e">An <see cref="T:System.EventArgs" /> that contains the event data.</param>
    protected override void OnClosed(EventArgs e)
    {
        _parent.Close();
        base.OnClosed(e);
    }

    /// <summary>
    /// Hides the window from alt tab.
    /// </summary>
    private void HideFromAltTab()
    {
        _parent = new Window
        {
            Top = -100,
            Left = -100,
            Width = 1,
            Height = 1,

            WindowStyle = WindowStyle.ToolWindow, // Set window style as ToolWindow to avoid its icon in AltTab
            ShowActivated = false,
            ShowInTaskbar = false,
        };

        _parent.Show();
        Owner = _parent;
        _parent.Hide();
    }
}
