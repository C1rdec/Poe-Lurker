//-----------------------------------------------------------------------
// <copyright file="BuildView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MahApps.Metro.Controls;
using PoeLurker.UI.ViewModels;

/// <summary>
/// Interaction logic for BuildView.xaml.
/// </summary>
public partial class BuildView : MetroWindow
{
    #region Fields

    private Window _parent;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildView"/> class.
    /// </summary>
    public BuildView()
    {
        InitializeComponent();
        HideFromAltTab();
    }

    #endregion

    internal bool IsBuildFlyoutOpen => BuildFlyout.IsOpen;

    #region Methods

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
    /// Handles the KeyDown event of the Window control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.Windows.Input.KeyEventArgs"/> instance containing the event data.</param>
    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.System)
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && PlannerSettingsPanel.IsVisible)
        {
            PlannerSettingsButton.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !IsAnyDialogOpen && BuildContent.Content is BuildSelectorView && DataContext is BuildViewModel viewModel)
        {
            viewModel.DismissBuildSelector();
            e.Handled = true;
        }
    }

    private void BuildFlyout_IsOpenChanged(object sender, RoutedEventArgs e)
    {
        if (sender is Flyout { IsOpen: true } && BuildContent.Content is BuildSelectorView selector)
        {
            Activate();
            selector.FocusSearch();
        }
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

    /// <summary>
    /// Handles the PreviewMouseWheel event of the ScrollViewer control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.Windows.Input.MouseWheelEventArgs"/> instance containing the event data.</param>
    private void ScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        var scrollViewer = (ScrollViewer)sender;
        scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    /// <summary>
    /// Dismisses the planner settings when the user presses outside the panel and its toggle.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The mouse event data.</param>
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (PlannerSettingsPanel.IsVisible && !PlannerSettingsButton.IsMouseOver && !PlannerSettingsPanel.IsMouseOver)
        {
            PlannerSettingsButton.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        }
    }

    #endregion
}
