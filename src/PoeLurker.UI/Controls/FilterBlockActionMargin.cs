using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace PoeLurker.UI.Controls;

internal sealed class FilterBlockActionMargin : LineNumberMargin
{
    private readonly BindableTextEditor _editor;
    private readonly Button _actionButton;
    private DocumentLine _blockStart;
    private Rect _buttonRow;

    public FilterBlockActionMargin(BindableTextEditor editor)
    {
        _editor = editor;
        ClipToBounds = true;

        _actionButton = new Button
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 13,
            Padding = new Thickness(0),
            Focusable = false,
            Visibility = Visibility.Collapsed,
        };
        _actionButton.SetResourceReference(FrameworkElement.StyleProperty, "BuildOverlay.IconButton");
        _actionButton.SetResourceReference(Control.ForegroundProperty, "BuildOverlay.Brushes.Gold");
        _actionButton.SetResourceReference(Control.BackgroundProperty, "BuildOverlay.Brushes.Inset");
        _actionButton.Click += OnActionClick;
        AddVisualChild(_actionButton);

        var textArea = editor.TextArea;
        textArea.PreviewMouseMove += (_, _) => UpdateHover();
        textArea.MouseLeave += (_, _) => HideButton();
        textArea.TextView.VisualLinesChanged += (_, _) => UpdateHover();
        textArea.TextView.ScrollOffsetChanged += (_, _) =>
        {
            if (_actionButton.IsMouseOver)
            {
                HideButton();
            }
        };
        textArea.TextView.DocumentChanged += (_, _) => HideButton();
        editor.TextChanged += (_, _) => HideButton();
        editor.IsVisibleChanged += (_, _) => HideButton();
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => index == 0
        ? _actionButton
        : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size MeasureOverride(Size availableSize)
    {
        _actionButton.Measure(availableSize);
        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_actionButton.Visibility == Visibility.Visible)
        {
            _actionButton.Arrange(new Rect(0, _buttonRow.Y, finalSize.Width, _buttonRow.Height));
        }

        return base.ArrangeOverride(finalSize);
    }

    private void UpdateHover()
    {
        var textArea = _editor.TextArea;
        var textView = TextView;
        if (textView == null || !textArea.IsMouseOver || _editor.IsReadOnly || !textView.VisualLinesValid)
        {
            HideButton();
            return;
        }

        if (!_actionButton.IsMouseCaptured)
        {
            ShowActionAt(Mouse.GetPosition(textView).Y);
        }
    }

    private void ShowActionAt(double y)
    {
        var textView = TextView;
        if (y < 0 || y >= textView.ActualHeight)
        {
            HideButton();
            return;
        }

        var documentY = y + textView.ScrollOffset.Y;
        var lastContent = _editor.GetLastContentLine();
        var addRowTop = lastContent == null ? 0
            : lastContent.NextLine == null ? textView.DocumentHeight
            : textView.GetVisualTopByDocumentLine(lastContent.NextLine.LineNumber);
        if (documentY >= addRowTop)
        {
            ShowButton(null, Math.Max(0, addRowTop - textView.ScrollOffset.Y), textView.DefaultLineHeight);
            return;
        }

        var visualLine = textView.GetVisualLineFromVisualTop(documentY);
        var blockStart = FindBlockStart(_editor.Document, visualLine?.FirstDocumentLine);
        if (blockStart == null)
        {
            HideButton();
            return;
        }

        // For a partially scrolled block, replace its first visible line number.
        var header = textView.GetVisualLine(blockStart.LineNumber) ?? textView.VisualLines[0];
        ShowButton(blockStart, header.VisualTop - textView.ScrollOffset.Y, header.TextLines[0].Height);
    }

    private void ShowButton(DocumentLine blockStart, double y, double height)
    {
        _blockStart = blockStart;
        var icon = blockStart == null ? "\uE710" : "\uE74D";
        if (!Equals(_actionButton.Content, icon))
        {
            var label = blockStart == null ? "Add Show block" : "Delete block";
            _actionButton.Content = icon;
            _actionButton.ToolTip = label;
            AutomationProperties.SetName(_actionButton, label);
        }

        var row = new Rect(0, y, 0, height);
        if (_buttonRow != row)
        {
            _buttonRow = row;
            InvalidateArrange();
        }

        _actionButton.Visibility = Visibility.Visible;
    }

    private void HideButton()
    {
        _blockStart = null;
        _actionButton.Visibility = Visibility.Collapsed;
    }

    private void OnActionClick(object sender, RoutedEventArgs e)
    {
        var start = _blockStart;
        if (_actionButton.Visibility != Visibility.Visible || _editor.IsReadOnly)
        {
            return;
        }

        HideButton();
        if (start == null)
        {
            _editor.AppendShowBlockAtEnd();
        }
        else if (!start.IsDeleted)
        {
            DeleteBlock(start);
        }
    }

    private void DeleteBlock(DocumentLine start)
    {
        var document = _editor.Document;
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
