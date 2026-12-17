//-----------------------------------------------------------------------
// <copyright file="ManaBulbView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using PoeLurker.Core;

/// <summary>
/// Interaction logic for ManaBulbView.xaml.
/// </summary>
public partial class ManaBulbView : Window
{
    private Window _parent;
    private Window _statusTextWindow;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManaBulbView"/> class.
    /// </summary>
    public ManaBulbView()
    {
        InitializeComponent();
        HideFromAltTab();
        Loaded += (_, _) => UpdateStatusTextWindow();
        LocationChanged += (_, _) => UpdateStatusTextBounds();
        SizeChanged += (_, _) => UpdateStatusTextBounds();
    }

    private void AttributeStatus_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        => UpdateStatusTextWindow();

    private void UpdateStatusTextWindow()
    {
        if (!IsLoaded || !AttributeStatus.IsVisible)
        {
            _statusTextWindow?.Hide();
            return;
        }

        if (_statusTextWindow == null)
        {
            // WPF hit-test visibility does not pass mouse input through painted pixels of a layered window.
            var text = new ContentControl
            {
                ContentTemplate = AttributeStatus.ContentTemplate,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Tag = "Passive",
            };
            text.SetBinding(ContentControl.ContentProperty, new Binding(nameof(DataContext)) { Source = this });

            _statusTextWindow = new Window
            {
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Content = text,
                Focusable = false,
                IsHitTestVisible = false,
                Owner = this,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
                WindowStyle = WindowStyle.None,
            };
            _statusTextWindow.SourceInitialized += (sender, _) =>
                Native.MakeWindowClickThrough(new WindowInteropHelper((Window)sender).Handle);
            _statusTextWindow.Closed += (_, _) => _statusTextWindow = null;
        }

        UpdateStatusTextBounds();
        _statusTextWindow.Show();
    }

    private void UpdateStatusTextBounds()
    {
        if (_statusTextWindow == null || !AttributeStatus.IsVisible)
        {
            return;
        }

        // Apply the current bounds explicitly because the game docks this window after it loads.
        _statusTextWindow.Left = Left;
        _statusTextWindow.Top = Top;
        _statusTextWindow.Width = ActualWidth;
        _statusTextWindow.Height = ActualHeight;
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
