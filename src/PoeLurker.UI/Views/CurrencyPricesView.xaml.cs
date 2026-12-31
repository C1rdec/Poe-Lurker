namespace PoeLurker.UI.Views;

using System.Windows;

public partial class CurrencyPricesView : GameCenteredWindow
{
    public CurrencyPricesView()
    {
        InitializeComponent();
        WindowEntranceAnimation.PlayOnLoad(this, PricesPanel);
    }

    private void ClosePricesClicked(object sender, RoutedEventArgs e) => Close();
}
