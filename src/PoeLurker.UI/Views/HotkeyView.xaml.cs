//-----------------------------------------------------------------------
// <copyright file="HotkeyView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Controls;

/// <summary>
/// Interaction logic for HotkeyView.xaml.
/// </summary>
public partial class HotkeyView : UserControl
{
    /// <summary>The dependency property for the compact settings layout.</summary>
    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(HotkeyView));

    /// <summary>
    /// Initializes a new instance of the <see cref="HotkeyView"/> class.
    /// </summary>
    public HotkeyView()
    {
        InitializeComponent();
    }

    /// <summary>Gets or sets whether the editor is displayed inside a settings card.</summary>
    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }
}
