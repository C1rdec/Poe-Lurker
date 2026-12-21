//-----------------------------------------------------------------------
// <copyright file="PlayerView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

/// <summary>
/// Interaction logic for PlayerView.xaml.
/// </summary>
public partial class PlayerView : UserControl
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerView"/> class.
    /// </summary>
    public PlayerView()
    {
        InitializeComponent();
    }

    public static CustomPopupPlacementCallback CenteredPopupPlacement { get; } = (popupSize, targetSize, offset) =>
    {
        var x = (targetSize.Width - popupSize.Width) / 2;
        return
        [
            new CustomPopupPlacement(new Point(x, targetSize.Height), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(x, -popupSize.Height), PopupPrimaryAxis.Horizontal),
        ];
    };
}
