using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;

namespace PoeLurker.UI.Controls;

internal sealed class FilterBlockDeleteMargin : Canvas
{
    private readonly BindableTextEditor _editor;
    private readonly Button _deleteButton;
    private DocumentLine _blockStart;

    public FilterBlockDeleteMargin(BindableTextEditor editor)
    {
        _editor = editor;
        Width = 24;
        Background = Brushes.Transparent;
        ClipToBounds = true;

        _deleteButton = new Button
        {
            Content = "\uE74D",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 13,
            Width = Width,
            Height = 20,
            Padding = new Thickness(0),
            Focusable = false,
            ToolTip = "Delete block",
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(_deleteButton, "Delete block");
        _deleteButton.SetResourceReference(StyleProperty, "BuildOverlay.IconButton");
        _deleteButton.SetResourceReference(Control.ForegroundProperty, "BuildOverlay.Brushes.Gold");
        _deleteButton.Click += DeleteBlock;
        Children.Add(_deleteButton);

        var textArea = editor.TextArea;
        textArea.PreviewMouseMove += (_, _) => UpdateHover();
        textArea.MouseLeave += (_, _) => HideButton();
        textArea.TextView.VisualLinesChanged += (_, _) => UpdateHover();
        textArea.TextView.ScrollOffsetChanged += (_, _) =>
        {
            if (IsMouseOver)
            {
                HideButton();
            }
        };
        textArea.TextView.DocumentChanged += (_, _) => HideButton();
        editor.TextChanged += (_, _) => HideButton();
        editor.IsVisibleChanged += (_, _) => HideButton();
    }

    private void UpdateHover()
    {
        var textArea = _editor.TextArea;
        var textView = textArea.TextView;
        if (!textArea.IsMouseOver || _editor.IsReadOnly || !textView.VisualLinesValid)
        {
            HideButton();
            return;
        }

        // Keep the current target while the pointer moves through the gutter to the button.
        if (IsMouseOver)
        {
            return;
        }

        var y = Mouse.GetPosition(textView).Y;
        var visualLine = y >= 0 && y < textView.ActualHeight
            ? textView.GetVisualLineFromVisualTop(y + textView.ScrollOffset.Y)
            : null;
        _blockStart = FindBlockStart(_editor.Document, visualLine?.FirstDocumentLine);
        if (_blockStart == null)
        {
            HideButton();
            return;
        }

        var top = textView.GetVisualTopByDocumentLine(_blockStart.LineNumber) - textView.ScrollOffset.Y;
        top += (textView.DefaultLineHeight - _deleteButton.Height) / 2;
        SetTop(_deleteButton, Math.Max(0, top));
        _deleteButton.Visibility = Visibility.Visible;
    }

    private void HideButton()
    {
        _blockStart = null;
        _deleteButton.Visibility = Visibility.Collapsed;
    }

    private void DeleteBlock(object sender, RoutedEventArgs e)
    {
        var start = _blockStart;
        var document = _editor.Document;
        if (start == null || start.IsDeleted || _editor.IsReadOnly)
        {
            return;
        }

        var lastContent = start;
        for (var line = start.NextLine; line != null; line = line.NextLine)
        {
            var statement = BindableTextEditor.GetFilterStatement(document.GetText(line));
            if (IsBoundary(statement))
            {
                break;
            }

            if (statement.Length > 0)
            {
                lastContent = line;
            }
        }

        // Leave comments between blocks in place, including comments introducing the next rule.
        var nextLine = lastContent.NextLine;
        while (nextLine != null && string.IsNullOrWhiteSpace(document.GetText(nextLine)))
        {
            nextLine = nextLine.NextLine;
        }

        var end = nextLine?.Offset ?? document.TextLength;
        HideButton();
        document.Remove(start.Offset, end - start.Offset);
        _editor.TextArea.Focus();
    }

    private static DocumentLine FindBlockStart(TextDocument document, DocumentLine hoveredLine)
    {
        for (var line = hoveredLine; line != null; line = line.PreviousLine)
        {
            var statement = BindableTextEditor.GetFilterStatement(document.GetText(line));
            if (IsBoundary(statement))
            {
                return statement is "Show" or "Hide" ? line : null;
            }
        }

        return null;
    }

    private static bool IsBoundary(string statement) => statement is "Show" or "Hide" or "Minimal" or "Import"
        || (statement.Length > "Import".Length && statement.StartsWith("Import", StringComparison.Ordinal)
            && char.IsWhiteSpace(statement["Import".Length]));
}
