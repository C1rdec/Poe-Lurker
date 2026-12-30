//-----------------------------------------------------------------------
// <copyright file="ShellView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System.Windows;

/// <summary>
/// Represents the shellview.
/// </summary>
/// <seealso cref="System.Windows.Window" />
/// <seealso cref="System.Windows.Markup.IComponentConnector" />
public partial class ShellView : Window
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ShellView"/> class.
    /// </summary>
    public ShellView()
    {
        InitializeComponent();

        // Let the tray icon load, then keep the shell out of window pickers.
        Loaded += (_, _) => Hide();
    }
}
