using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using PoeLurker.Core.Services;

namespace PoeLurker.UI.Controls;

public class BindableTextEditor : TextEditor
{
    private const string DefaultBlockCondition = "BaseType";
    private const string DefaultBlockValue = "Divine Orb";
    private static readonly Regex FilterStatementFields = new(
        @"^\s*(?<left>\w+)(?:\s*(?<separator>==|!=|<=|>=|[=<>])\s*|(?<separator>\s+))(?:""(?<value>[^""]*)""|(?<value>[^#!<=>\s""]+))",
        RegexOptions.Compiled);

    public static readonly DependencyProperty BoundTextProperty = DependencyProperty.Register(
        nameof(BoundText),
        typeof(string),
        typeof(BindableTextEditor),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundTextChanged));

    public static readonly DependencyProperty CompletionProviderProperty = DependencyProperty.Register(
        nameof(CompletionProvider),
        typeof(ICompletionProvider),
        typeof(BindableTextEditor),
        new PropertyMetadata(null));

    private CompletionWindow _completionWindow;
    private FilterBlockActionMargin _blockActionMargin;

    static BindableTextEditor()
    {
        ShowLineNumbersProperty.OverrideMetadata(typeof(BindableTextEditor),
            new FrameworkPropertyMetadata(false, OnShowLineNumbersChanged));
    }

    public BindableTextEditor()
    {
        Options.ConvertTabsToSpaces = true;
        Options.IndentationSize = 4;
        Options.AllowScrollBelowDocument = true;
        TextArea.TextView.ElementGenerators.Add(new ColorSwatchGenerator());
        TextArea.TextEntered += OnTextEntered;
        PreviewKeyDown += OnPreviewKeyDown;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    private static void OnShowLineNumbersChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        var editor = (BindableTextEditor)sender;
        var margins = editor.TextArea.LeftMargins;
        for (var index = 0; index < margins.Count; index++)
        {
            if (margins[index] is LineNumberMargin)
            {
                editor._blockActionMargin ??= new FilterBlockActionMargin(editor);
                editor._blockActionMargin.SetBinding(Control.ForegroundProperty,
                    new Binding(nameof(LineNumbersForeground)) { Source = editor });
                margins[index] = editor._blockActionMargin;
                break;
            }
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(() =>
            {
                TextArea.Focus();
                Keyboard.Focus(TextArea);
                CaretOffset = Document.TextLength;
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    public string BoundText
    {
        get => (string)GetValue(BoundTextProperty);
        set => SetValue(BoundTextProperty, value);
    }

    public ICompletionProvider CompletionProvider
    {
        get => (ICompletionProvider)GetValue(CompletionProviderProperty);
        set => SetValue(CompletionProviderProperty, value);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (BoundText != Text)
        {
            SetCurrentValue(BoundTextProperty, Text);
        }
    }

    private static void OnBoundTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var editor = (BindableTextEditor)d;
        var newText = e.NewValue as string ?? string.Empty;
        if (editor.Text != newText)
        {
            editor.Text = newText;
        }
    }

    public void ClearContent()
    {
        if (Document.TextLength == 0)
        {
            return;
        }

        Document.UndoStack.StartUndoGroup();
        try
        {
            Document.Remove(0, Document.TextLength);
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
        }

        TextArea.Focus();
        Keyboard.Focus(TextArea);
    }

    internal void AppendShowBlockAtEnd()
    {
        var lastContent = GetLastContentLine();
        var offset = lastContent?.EndOffset ?? 0;
        var newLine = TextUtilities.GetNewLineFromDocument(Document, lastContent?.LineNumber ?? 1);
        var prefix = lastContent != null ? newLine + newLine : string.Empty;
        var indent = new string(' ', Options.IndentationSize);
        var header = prefix + "Show" + newLine + indent;
        var block = header + $"{DefaultBlockCondition} == \"{DefaultBlockValue}\"" + newLine
            + indent + "SetFontSize 45" + newLine
            + indent + $"SetBorderColor {FilterText.DefaultShowBorderColor}";
        Document.Replace(offset, Document.TextLength - offset, block);
        TextArea.Focus();
        Keyboard.Focus(TextArea);
        Select(offset + header.Length, DefaultBlockCondition.Length);
        TextArea.Caret.BringCaretToView();
    }

    internal DocumentLine GetLastContentLine()
    {
        var line = Document.GetLineByNumber(Document.LineCount);
        while (line != null && string.IsNullOrWhiteSpace(Document.GetText(line)))
        {
            line = line.PreviousLine;
        }

        return line;
    }

    private static bool IsBlockRoot(string text)
        => GetFilterStatement(text) is "Show" or "Hide" or "Minimal";

    internal static string GetFilterStatement(string text)
    {
        var comment = text.IndexOf('#');
        return (comment >= 0 ? text[..comment] : text).Trim();
    }

    private void OnTextEntered(object sender, TextCompositionEventArgs e)
    {
        if (e.Text == "\n" || e.Text == "\r\n" || e.Text == "\r")
        {
            var current = Document.GetLineByOffset(CaretOffset);
            var previous = current.PreviousLine;
            if (previous != null && IsBlockRoot(Document.GetText(previous.Offset, previous.Length)))
            {
                var indent = new string(' ', Options.IndentationSize);
                Document.Insert(CaretOffset, indent);
            }

            return;
        }

        if (e.Text.Length == 0 || !(char.IsLetterOrDigit(e.Text[0]) || e.Text[0] == '"' || e.Text[0] == ' '))
        {
            return;
        }

        ShowCompletion(false);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && _completionWindow == null && SelectNextFilterField())
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            ShowCompletion(true);
        }
    }

    private bool SelectNextFilterField()
    {
        if (Document == null || TextArea.Selection.IsMultiline)
        {
            return false;
        }

        var line = Document.GetLineByOffset(CaretOffset);
        var fields = FilterStatementFields.Match(Document.GetText(line));
        if (!fields.Success)
        {
            return false;
        }

        var separator = fields.Groups["separator"];
        var column = CaretOffset - line.Offset;
        if (column <= separator.Index)
        {
            var value = fields.Groups["value"];
            Select(line.Offset + value.Index, value.Length);
            return true;
        }

        if (column < separator.Index + separator.Length)
        {
            return false;
        }

        for (var next = line.NextLine; next != null; next = next.NextLine)
        {
            var left = FilterStatementFields.Match(Document.GetText(next)).Groups["left"];
            if (left.Length > 0)
            {
                Select(next.Offset + left.Index, left.Length);
                TextArea.Caret.BringCaretToView();
                return true;
            }
        }

        return false;
    }

    private static void ApplyCompletionTheme(CompletionWindow window)
    {
        var background = new SolidColorBrush(Color.FromRgb(0x2e, 0x26, 0x14));
        var foreground = Brushes.White;
        var accent = new SolidColorBrush(Color.FromRgb(0xaf, 0x84, 0x04));
        var hover = new SolidColorBrush(Color.FromRgb(0x4a, 0x3c, 0x1c));

        window.Background = background;
        window.Foreground = foreground;
        window.BorderBrush = accent;
        window.BorderThickness = new Thickness(0);
        window.Padding = new Thickness(0);
        window.CompletionList.BorderThickness = new Thickness(0);
        window.CompletionList.Padding = new Thickness(0);
        window.CompletionList.Background = background;
        window.CompletionList.Foreground = foreground;

        var listBox = window.CompletionList.ListBox;
        listBox.Background = background;
        listBox.Foreground = foreground;
        listBox.BorderThickness = new Thickness(0);
        listBox.Margin = new Thickness(0);
        listBox.Padding = new Thickness(0);

        var itemStyle = new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, foreground));
        itemStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, hover));
        var selectedTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selectedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, accent));
        selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        itemStyle.Triggers.Add(hoverTrigger);
        itemStyle.Triggers.Add(selectedTrigger);
        itemStyle.Setters.Add(new Setter(Control.TemplateProperty, CreateItemTemplate()));
        listBox.ItemContainerStyle = itemStyle;

        window.Loaded += (_, _) => PaintBackgrounds(window, background, window.CompletionList.ListBox);
    }

    private static void PaintBackgrounds(DependencyObject root, Brush background, ListBox listBox)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ListBoxItem or System.Windows.Controls.Primitives.ScrollBar)
            {
                continue;
            }

            switch (child)
            {
                case Border border when border.Background != null:
                    border.Background = background;
                    break;
                case Panel panel when panel.Background != null:
                    panel.Background = background;
                    break;
                case ScrollViewer scrollViewer:
                    scrollViewer.Background = background;
                    break;
            }

            PaintBackgrounds(child, background, listBox);
        }
    }

    private static ControlTemplate CreateItemTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(2));
        border.AppendChild(presenter);
        return new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border };
    }

    private void ShowCompletion(bool forced)
    {
        var provider = CompletionProvider;
        if (provider == null || _completionWindow != null)
        {
            return;
        }

        var line = Document.GetLineByOffset(CaretOffset);
        var textBeforeCaret = Document.GetText(line.Offset, CaretOffset - line.Offset);
        var items = provider.GetCompletions(textBeforeCaret, forced, out var prefixLength);
        if (items.Count == 0)
        {
            return;
        }

        var window = new CompletionWindow(TextArea)
        {
            StartOffset = CaretOffset - prefixLength,
            CloseWhenCaretAtBeginning = prefixLength > 0,
        };

        foreach (var item in items)
        {
            window.CompletionList.CompletionData.Add(item);
        }

        _completionWindow = window;
        ApplyCompletionTheme(window);

        window.Closed += (_, _) => _completionWindow = null;
        window.Show();
        if (prefixLength > 0)
        {
            window.CompletionList.SelectItem(Document.GetText(CaretOffset - prefixLength, prefixLength));
        }
    }
}
