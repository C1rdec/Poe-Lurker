//-----------------------------------------------------------------------
// <copyright file="LifeBulbView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Windows;
using System.Windows.Interop;
using PoeLurker.Core;

/// <summary>
/// Interaction logic for LifeBulbView.xaml.
/// </summary>
public partial class LifeBulbView : Window
{
    private Window _parent;

    /// <summary>
    /// Initializes a new instance of the <see cref="LifeBulbView"/> class.
    /// </summary>
    public LifeBulbView()
    {
        InitializeComponent();
        HideFromAltTab();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        const uint noActivate = 0x08000000;
        var handle = new WindowInteropHelper(this).Handle;
        var styleIndex = (int)Native.GWL.GWL_EXSTYLE;
        var style = (uint)Native.GetWindowLong(handle, styleIndex).ToInt64();
        Native.SetWindowLong(handle, styleIndex, style | noActivate);
    }

    internal void SetClickThrough(bool clickThrough)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            Native.SetWindowClickThrough(handle, clickThrough);
        }
    }

    private void RatioDisplay_LayoutUpdated(object sender, EventArgs e)
    {
        if (!IsVisible || !ChaosOrb.IsArrangeValid)
        {
            return;
        }

        // Include the Viewbox scale and current width of the ratio text.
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
