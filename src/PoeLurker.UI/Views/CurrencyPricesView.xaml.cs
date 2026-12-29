namespace PoeLurker.UI.Views;

using System.Windows;

public partial class CurrencyPricesView : GameCenteredWindow
{
    public CurrencyPricesView()
    {
        InitializeComponent();
        AnimateEntranceOnLoad(PricesPanel, verticalOffset: 22, initialOpacity: .42, slideMilliseconds: 270, fadeMilliseconds: 210);
    }

    private void ClosePricesClicked(object sender, RoutedEventArgs e) => Close();
}
