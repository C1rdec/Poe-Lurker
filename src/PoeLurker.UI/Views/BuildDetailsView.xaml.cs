//-----------------------------------------------------------------------
// <copyright file="BuildDetailsView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views
{
    using System.Windows.Controls;

    /// <summary>
    /// Interaction logic for BuildDetailsView.xaml.
    /// </summary>
    public partial class BuildDetailsView : UserControl
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BuildDetailsView"/> class.
        /// </summary>
        public BuildDetailsView()
        {
            InitializeComponent();
        }

        private void OnAddShowBlockClick(object sender, System.Windows.RoutedEventArgs e)
        {
            AdditionalFilterEditor.AppendShowBlock();
        }

        private void OnClearAdditionalFilterClick(object sender, System.Windows.RoutedEventArgs e)
        {
            AdditionalFilterEditor.ClearContent();
        }

    }
}
