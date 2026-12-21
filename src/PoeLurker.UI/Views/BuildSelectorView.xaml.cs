//-----------------------------------------------------------------------
// <copyright file="BuildSelectorView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PoeLurker.UI.ViewModels;

/// <summary>
/// Interaction logic for BuildSelectorView.xaml.
/// </summary>
public partial class BuildSelectorView : UserControl
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BuildSelectorView"/> class.
    /// </summary>
    public BuildSelectorView()
    {
        InitializeComponent();
        ToggleImportPanel.Click += OnToggleImportPanelClick;
        IsVisibleChanged += OnIsVisibleChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal void FocusSearch(bool activateWindow = false)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!SearchBox.IsVisible || Window.GetWindow(this) is not BuildView { IsBuildFlyoutOpen: true, IsAnyDialogOpen: false } window)
            {
                return;
            }

            if (window.IsActive || (activateWindow && window.Activate()))
            {
                SearchBox.Focus();
            }
        }, DispatcherPriority.Input);
    }

    private void OnToggleImportPanelClick(object sender, RoutedEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (ImportUrl.IsVisible && Window.GetWindow(this) is BuildView { IsActive: true, IsBuildFlyoutOpen: true, IsAnyDialogOpen: false })
            {
                ImportUrl.Focus();
            }
        }, DispatcherPriority.Input);
    }

    private void OnBuildTitleToolTipOpening(object sender, ToolTipEventArgs e)
    {
        var title = (TextBlock)sender;
        var typeface = new Typeface(title.FontFamily, title.FontStyle, title.FontWeight, title.FontStretch);
        var text = new FormattedText(title.Text, title.Language.GetSpecificCulture(), title.FlowDirection,
            typeface, title.FontSize, title.Foreground, null, TextOptions.GetTextFormattingMode(title),
            VisualTreeHelper.GetDpi(title).PixelsPerDip);

        e.Handled = text.Width <= title.ActualWidth - title.Padding.Left - title.Padding.Right;
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            FocusSearch();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is BuildSelectorViewModel viewModel)
        {
            viewModel.BuildsReloaded -= ViewModel_BuildsReloaded;
        }
    }

    private void ViewModel_BuildsReloaded(object sender, EventArgs e)
    {
        PositionBuildList();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is BuildSelectorViewModel viewModel)
        {
            viewModel.BuildsReloaded -= ViewModel_BuildsReloaded;
            viewModel.BuildsReloaded += ViewModel_BuildsReloaded;
        }

        PositionBuildList();
        FocusSearch(activateWindow: true);
    }

    private void PositionBuildList()
    {
        Dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() =>
            {
                if (DataContext is not BuildSelectorViewModel viewModel)
                {
                    return;
                }

                var scrollViewer = GetScrollViewer();
                if (viewModel.IsSearching)
                {
                    scrollViewer?.ScrollToTop();
                    return;
                }

                var selected = viewModel.Builds.FirstOrDefault(b => b.Selected);
                var index = selected == null ? -1 : viewModel.Builds.IndexOf(selected);
                var panel = FindChild<VirtualizingStackPanel>(Builds);
                if (index < 0 || scrollViewer == null || panel == null)
                {
                    return;
                }

                panel.BringIndexIntoViewPublic(index);
                Dispatcher.BeginInvoke(
                    DispatcherPriority.Loaded,
                    new Action(() =>
                    {
                        if (Builds.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement container || !container.IsDescendantOf(scrollViewer))
                        {
                            return;
                        }

                        var top = container.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
                        var offset = scrollViewer.VerticalOffset + top - ((scrollViewer.ViewportHeight - container.ActualHeight) / 2);
                        scrollViewer.ScrollToVerticalOffset(Math.Max(0, offset));
                    }));
            }));
    }

    private ScrollViewer GetScrollViewer()
    {
        return Builds.Template?.FindName("PART_ScrollViewer", Builds) as ScrollViewer;
    }

    private static T FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                return match;
            }

            var result = FindChild<T>(child);
            if (result != null)
            {
                return result;
            }
        }

        return null;
    }

    private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scrollViewer)
        {
            return;
        }

        if (scrollViewer.ScrollableHeight - scrollViewer.VerticalOffset <= 50 && DataContext is BuildSelectorViewModel viewModel)
        {
            viewModel.LoadMore();
        }
    }

    private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (GetScrollViewer() is not ScrollViewer scrollViewer)
        {
            return;
        }

        scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta);
        e.Handled = true;
    }
}
