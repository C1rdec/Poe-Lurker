//-----------------------------------------------------------------------
// <copyright file="ManaBulbView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Windows;
using System.Windows.Interop;
using PoeLurker.Core;

/// <summary>
/// Interaction logic for ManaBulbView.xaml.
/// </summary>
public partial class ManaBulbView : Window
{
    private Window _parent;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManaBulbView"/> class.
    /// </summary>
    public ManaBulbView()
    {
        InitializeComponent();
        HideFromAltTab();
    }

    internal void SetClickThrough(bool clickThrough)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            Native.SetWindowClickThrough(handle, clickThrough);
        }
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
            ShowInTaskbar = false,
        };

        _parent.Show();
        Owner = _parent;
        _parent.Hide();
    }
}
