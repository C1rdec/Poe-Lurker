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
    /// <summary>The dependency property for the unassigned shortcut button label.</summary>
    public static readonly DependencyProperty SetShortcutLabelProperty =
        DependencyProperty.Register(nameof(SetShortcutLabel), typeof(string), typeof(HotkeyView), new PropertyMetadata("Set shortcut"));

    /// <summary>
    /// Initializes a new instance of the <see cref="HotkeyView"/> class.
    /// </summary>
    public HotkeyView()
    {
        InitializeComponent();
    }

    /// <summary>Gets or sets the label shown when no shortcut is assigned.</summary>
    public string SetShortcutLabel
    {
        get => (string)GetValue(SetShortcutLabelProperty);
        set => SetValue(SetShortcutLabelProperty, value);
    }
}
