namespace PoeLurker.UI.Controls;

using System.Windows;
using System.Windows.Controls;
using PoeLurker.UI.ViewModels;
using PoeLurker.UI.Views;

public partial class ItemInspectionCard : UserControl
{
    public ItemInspectionCard()
    {
        InitializeComponent();
    }

    internal bool IsUsingSessionControls => SessionButton.IsMouseOver || SessionButton.ContextMenu.IsOpen;

    private void OpenSessionMenu(object sender, RoutedEventArgs e)
    {
        SessionButton.ContextMenu.PlacementTarget = SessionButton;
        SessionButton.ContextMenu.IsOpen = true;
    }

    private void RefreshSessionMenu(object sender, RoutedEventArgs e)
    {
        (DataContext as ItemInspectionContent)?.RefreshSessionActions();
    }

    private async void ShowJoinSessionDialog(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ItemInspectionContent { CanJoinSession: true } inspection)
        {
            return;
        }

        var dialog = new ItemInspectionJoinDialog(inspection.LastSuccessfulJoinCode);
        var inspectorWindow = Window.GetWindow(this);
        if (inspectorWindow is ItemInspectionStreamView desktopWindow)
        {
            dialog.Owner = desktopWindow;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        if (dialog.ShowDialog() == true)
        {
            await inspection.JoinSession(dialog.JoinCode, fromOverlay: inspectorWindow is ItemInspectionView { IsLoaded: true });
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        var size = sizeInfo.NewSize;
        // The title takes space from the affix list. Derive both font sizes from the card bounds
        // so fitting the list cannot change the title height and trigger another fit.
        ItemName.FontSize = Math.Clamp(Math.Round(Math.Min(size.Width * 0.055, size.Height * 0.09)), 26, 64);
        AffixRows.FontSize = Math.Clamp(Math.Round(Math.Min(size.Width * 0.068, size.Height * 0.1)), 26, 64);
    }
}
