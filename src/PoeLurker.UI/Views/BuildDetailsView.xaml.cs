//-----------------------------------------------------------------------
// <copyright file="BuildDetailsView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views
{
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Input;
    using System.Windows.Navigation;
    using System.Windows.Threading;
    using MahApps.Metro.Controls;
    using MahApps.Metro.Controls.Dialogs;
    using PoeLurker.Core.Extensions;

    /// <summary>
    /// Interaction logic for BuildDetailsView.xaml.
    /// </summary>
    public partial class BuildDetailsView : UserControl
    {
        private ComboBoxItem _highlightedWeaponItem;

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildDetailsView"/> class.
        /// </summary>
        public BuildDetailsView()
        {
            InitializeComponent();
        }

        private void FocusItemClassSearch(object sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(() => ItemClassSearchBox.Focus(), DispatcherPriority.Input);
        }

        private void FocusWeaponSearch(object sender, EventArgs e)
        {
            ResetWeaponKeyboardHighlight();
            if (WeaponSearchBox.Visibility == System.Windows.Visibility.Visible)
            {
                Dispatcher.InvokeAsync(() => WeaponSearchBox.Focus(), DispatcherPriority.Input);
            }
        }

        private void OnWeaponSelectorKeyDown(object sender, KeyEventArgs e)
        {
            if (!WeaponClassSelector.IsDropDownOpen && e.Key is Key.Enter or Key.Space)
            {
                e.Handled = true;
                WeaponClassSelector.SetCurrentValue(ComboBox.IsDropDownOpenProperty, true);
            }
        }

        private void OnWeaponSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Up or Key.Down or Key.Escape))
            {
                return;
            }

            e.Handled = true;
            if (e.Key == Key.Escape)
            {
                WeaponClassSelector.SetCurrentValue(ComboBox.IsDropDownOpenProperty, false);
                return;
            }

            var itemCount = WeaponClassSelector.Items.Count;
            if (itemCount == 0)
            {
                return;
            }

            var generator = WeaponClassSelector.ItemContainerGenerator;
            var highlightedIndex = _highlightedWeaponItem == null ? -1 : generator.IndexFromContainer(_highlightedWeaponItem);
            if (e.Key == Key.Enter)
            {
                WeaponClassSelector.SetCurrentValue(ComboBox.SelectedIndexProperty, Math.Max(highlightedIndex, 0));
                WeaponClassSelector.SetCurrentValue(ComboBox.IsDropDownOpenProperty, false);
                return;
            }

            var nextIndex = e.Key == Key.Down
                ? Math.Min(highlightedIndex + 1, itemCount - 1)
                : highlightedIndex < 0 ? itemCount - 1 : Math.Max(highlightedIndex - 1, 0);
            ResetWeaponKeyboardHighlight();
            WeaponClassSelector.UpdateLayout();
            if (generator.ContainerFromIndex(nextIndex) is ComboBoxItem item)
            {
                _highlightedWeaponItem = item;
                item.Tag = true;
                item.BringIntoView();
            }
        }

        private void OnWeaponSearchTextChanged(object sender, TextChangedEventArgs e) => ResetWeaponKeyboardHighlight();

        private void OnWeaponDropDownClosed(object sender, EventArgs e) => ResetWeaponKeyboardHighlight();

        private void ResetWeaponKeyboardHighlight()
        {
            if (_highlightedWeaponItem != null)
            {
                _highlightedWeaponItem.ClearValue(TagProperty);
                _highlightedWeaponItem = null;
            }
        }

        private async void OnClearAdditionalFilterClick(object sender, RoutedEventArgs e)
        {
            if (AdditionalFilterEditor.Document.TextLength == 0 || Window.GetWindow(this) is not MetroWindow window)
            {
                return;
            }

            var result = await window.ShowMessageAsync("Clear additional filter?",
                "Remove all custom rules from the editor?", MessageDialogStyle.AffirmativeAndNegative,
                new MetroDialogSettings
                {
                    AffirmativeButtonText = "Clear",
                    NegativeButtonText = "Cancel",
                    DefaultButtonFocus = MessageDialogResult.Negative,
                });

            if (result == MessageDialogResult.Affirmative)
            {
                AdditionalFilterEditor.ClearContent();
            }
        }

        private void OnFilterEmptyStateInteractionEnded(object sender, System.Windows.RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(AdditionalFilterEditor.RefreshBlockAction, DispatcherPriority.Input);
        }

        private void OnChooseFilterBlockClick(object sender, System.Windows.RoutedEventArgs e)
            => AdditionalFilterEditor.ChooseBlockType();

        private void OnAddHideFilterBlockClick(object sender, System.Windows.RoutedEventArgs e)
            => AdditionalFilterEditor.AppendBlockAtEnd(show: false);

        private void OnAddShowFilterBlockClick(object sender, System.Windows.RoutedEventArgs e)
            => AdditionalFilterEditor.AppendBlockAtEnd(show: true);

        private void OnFilterDocumentationNavigate(object sender, RequestNavigateEventArgs e)
        {
            ProcessExtensions.OpenUrl(e.Uri.AbsoluteUri);
            e.Handled = true;
        }

    }
}
