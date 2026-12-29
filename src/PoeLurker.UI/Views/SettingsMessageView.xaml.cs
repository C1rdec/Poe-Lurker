namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

public partial class SettingsMessageView : UserControl
{
    private TextBox _messageEditor;

    public SettingsMessageView() => InitializeComponent();

    private void RememberMessageEditor(object sender, KeyboardFocusChangedEventArgs e)
    {
        _messageEditor = (TextBox)sender;
    }

    private void InsertToken(object sender, RoutedEventArgs e)
    {
        var token = (string)((Button)sender).CommandParameter;
        var editor = _messageEditor ?? BusyEditor;
        var start = _messageEditor == null ? editor.Text.Length : editor.SelectionStart;

        if (_messageEditor == null)
        {
            editor.Select(start, 0);
        }

        editor.SelectedText = token;
        editor.Select(start + token.Length, 0);
        editor.Focus();
    }
}
