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
using ICSharpCode.AvalonEdit.Rendering;
using PoeLurker.Core.Services;

namespace PoeLurker.UI.Controls;

public class BindableTextEditor : TextEditor
{
    private const string DefaultBlockCondition = "BaseType";
    private const string DefaultBlockValue = "Divine Orb";
    private const string FilterValuePattern = @"(?:""(?<value>[^""]*)""|(?<value>[^#!<=>\s""]+))";
    private static readonly Regex FilterStatementFields = new(
        @"^\s*(?<left>\w+)(?:(?:\s*(?<separator>==|!=|<=|>=|[=<>])\s*|(?<separator>\s+))" + FilterValuePattern
        + @"(?:\s+" + FilterValuePattern + ")*)?",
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

    public static readonly DependencyProperty AddBlockCardProperty = DependencyProperty.Register(
        nameof(AddBlockCard), typeof(FrameworkElement), typeof(BindableTextEditor));

    public static readonly DependencyProperty AddBlockHoverAnchorProperty = DependencyProperty.Register(
        nameof(AddBlockHoverAnchor), typeof(FrameworkElement), typeof(BindableTextEditor));

    public static readonly DependencyProperty IsAddBlockAvailableProperty = DependencyProperty.Register(
        nameof(IsAddBlockAvailable), typeof(bool), typeof(BindableTextEditor));

    public static readonly DependencyProperty IsAddBlockChoosingProperty = DependencyProperty.Register(
        nameof(IsAddBlockChoosing), typeof(bool), typeof(BindableTextEditor));

    private CompletionWindow _completionWindow;
    private FilterBlockActionMargin _blockActionMargin;
    private (Point Point, int Offset, int Length, ITextSourceVersion Version)? _fieldClick;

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
        TextArea.TextView.LineTransformers.Add(new ItemFilterSyntaxColorizer());
        TextArea.TextView.ElementGenerators.Add(new ColorSwatchGenerator());
        TextArea.TextEntered += OnTextEntered;
        TextArea.PreviewMouseLeftButtonDown += OnFieldMouseDown;
        TextArea.PreviewMouseMove += OnFieldMouseMove;
        TextArea.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnFieldMouseUp), true);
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

    public FrameworkElement AddBlockCard
    {
        get => (FrameworkElement)GetValue(AddBlockCardProperty);
        set => SetValue(AddBlockCardProperty, value);
    }

    public FrameworkElement AddBlockHoverAnchor
    {
        get => (FrameworkElement)GetValue(AddBlockHoverAnchorProperty);
        set => SetValue(AddBlockHoverAnchorProperty, value);
    }

    public bool IsAddBlockAvailable
    {
        get => (bool)GetValue(IsAddBlockAvailableProperty);
        internal set => SetValue(IsAddBlockAvailableProperty, value);
    }

    public bool IsAddBlockChoosing
    {
        get => (bool)GetValue(IsAddBlockChoosingProperty);
        internal set => SetValue(IsAddBlockChoosingProperty, value);
    }

    internal void ChooseBlockType()
    {
        if (IsAddBlockAvailable && !IsReadOnly)
        {
            IsAddBlockChoosing = true;
            Dispatcher.BeginInvoke(() =>
            {
                if (IsAddBlockChoosing && AddBlockCard?.IsVisible == true)
                {
                    AddBlockCard.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                }

                _blockActionMargin?.CompleteKeyboardAdd();
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    internal void RefreshBlockAction() => _blockActionMargin?.UpdateHover();

    private bool ChooseBlockFromKeyboard()
    {
        if (IsReadOnly || _blockActionMargin?.TextView == null || AddBlockCard == null)
        {
            return false;
        }

        _blockActionMargin.ShowAddFromKeyboard();
        ChooseBlockType();
        return true;
    }

    private bool IsCaretAtFilterEnd()
        => SelectionLength == 0 && CaretOffset >= (GetLastContentLine()?.EndOffset ?? 0);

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

    internal void AppendBlockAtEnd(bool show)
    {
        if (IsReadOnly || !IsAddBlockAvailable)
        {
            return;
        }

        var lastContent = GetLastContentLine();
        var offset = lastContent?.EndOffset ?? 0;
        var newLine = TextUtilities.GetNewLineFromDocument(Document, lastContent?.LineNumber ?? 1);
        var prefix = lastContent != null ? newLine + newLine : string.Empty;
        var indent = new string(' ', Options.IndentationSize);
        var header = prefix + (show ? "Show" : "Hide") + newLine + indent;
        var block = header + $"{DefaultBlockCondition} == \"{DefaultBlockValue}\"";
        if (show)
        {
            block += newLine + indent + "SetFontSize 45" + newLine
                + indent + $"SetBorderColor {FilterText.DefaultShowBorderColor}";
        }

        Document.Replace(offset, Document.TextLength - offset, block);
        TextArea.Focus();
        Keyboard.Focus(TextArea);
        Select(offset + header.Length, DefaultBlockCondition.Length);
        TextArea.Caret.BringCaretToView();

        _blockActionMargin?.EnsureAddBlockSpace();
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

    private void OnFieldMouseDown(object sender, MouseButtonEventArgs e)
    {
        _fieldClick = null;
        if (e.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None || IsReadOnly || Document == null)
        {
            return;
        }

        var textView = TextArea.TextView;
        if (e.OriginalSource is Visual source && PresentationSource.FromVisual(source) != PresentationSource.FromVisual(textView))
        {
            return;
        }

        var point = e.GetPosition(textView);
        if (!new Rect(textView.RenderSize).Contains(point) || !textView.VisualLinesValid)
        {
            return;
        }

        var position = textView.GetPositionFloor(point + textView.ScrollOffset);
        if (position.HasValue
            && textView.GetVisualLine(position.Value.Line)?.Elements.OfType<InlineObjectElement>()
                .Any(element => element.Element.IsMouseOver) != true
            && GetFilterFieldAt(position.Value) is { } field)
        {
            _fieldClick = (point, field.Offset, field.Length, Document.Version);
        }
    }

    private void OnFieldMouseMove(object sender, MouseEventArgs e)
    {
        if (_fieldClick is { } click)
        {
            var delta = e.GetPosition(TextArea.TextView) - click.Point;
            if (Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance)
            {
                _fieldClick = null;
            }
        }
    }

    private void OnFieldMouseUp(object sender, MouseButtonEventArgs e)
    {
        var click = _fieldClick;
        _fieldClick = null;
        if (click is { } pending && Keyboard.Modifiers == ModifierKeys.None
            && ReferenceEquals(Document?.Version, pending.Version))
        {
            Select(pending.Offset, pending.Length);
        }
    }

    private (int Offset, int Length)? GetFilterFieldAt(TextViewPosition position)
    {
        var line = Document.GetLineByNumber(position.Line);
        var text = Document.GetText(line);
        var fields = FilterStatementFields.Match(text);
        if (!fields.Success)
        {
            return null;
        }

        var column = position.Column - 1;
        var left = fields.Groups["left"];
        if (column >= left.Index && column < left.Index + left.Length)
        {
            return (line.Offset + left.Index, left.Length);
        }

        foreach (var value in GetRightOperands(text, fields))
        {
            var quoted = value.Index > 0 && text[value.Index - 1] == '"';
            var start = value.Index - (quoted ? 1 : 0);
            var end = value.Index + value.Length + (quoted ? 1 : 0);
            if (column >= start && column < end)
            {
                return (line.Offset + value.Index, value.Length);
            }
        }

        return null;
    }

    private static IEnumerable<Capture> GetRightOperands(string text, Match fields)
    {
        var color = ColorSwatchGenerator.GetColorOperand(text);
        return color.Success ? new[] { color } : fields.Groups["value"].Captures.Cast<Capture>();
    }

    internal static void SelectFirstRightOperand(TextArea textArea, int statementOffset)
    {
        var document = textArea.Document;
        var line = document.GetLineByOffset(statementOffset);
        var text = document.GetText(line);
        var value = GetRightOperands(text, FilterStatementFields.Match(text)).FirstOrDefault();
        if (value != null)
        {
            var start = line.Offset + value.Index;
            var end = start + value.Length;
            textArea.Selection = Selection.Create(textArea, start, end);
            textArea.Caret.Offset = end;
            textArea.Caret.BringCaretToView();
        }
    }

    private bool SelectNextFilterField()
    {
        if (Document == null || TextArea.Selection.IsMultiline)
        {
            return false;
        }

        var line = Document.GetLineByOffset(CaretOffset);
        var text = Document.GetText(line);
        var fields = FilterStatementFields.Match(text);
        if (!fields.Success)
        {
            return IsCaretAtFilterEnd() && ChooseBlockFromKeyboard();
        }

        var left = fields.Groups["left"];
        var leftSelected = SelectionStart == line.Offset + left.Index && SelectionLength == left.Length;
        var separator = fields.Groups["separator"];
        var values = GetRightOperands(text, fields).ToList();
        var column = (SelectionLength > 0 ? SelectionStart + SelectionLength : CaretOffset) - line.Offset;
        if (values.Count == 0)
        {
            if (!leftSelected)
            {
                return IsCaretAtFilterEnd() && ChooseBlockFromKeyboard();
            }
        }
        else
        {
            if (leftSelected || column <= separator.Index)
            {
                var value = values[0];
                Select(line.Offset + value.Index, value.Length);
                TextArea.Caret.BringCaretToView();
                return true;
            }

            if (column < separator.Index + separator.Length)
            {
                return false;
            }

            var nextValue = values.FirstOrDefault(value => value.Index > column);
            if (nextValue != null)
            {
                Select(line.Offset + nextValue.Index, nextValue.Length);
                TextArea.Caret.BringCaretToView();
                return true;
            }
        }

        for (var next = line.NextLine; next != null; next = next.NextLine)
        {
            var nextFields = FilterStatementFields.Match(Document.GetText(next));
            if (nextFields.Success)
            {
                var nextLeft = nextFields.Groups["left"];
                Select(next.Offset + nextLeft.Index, nextLeft.Length);
                TextArea.Caret.BringCaretToView();
                return true;
            }
        }

        var finalFieldSelected = leftSelected || values.Any(value => SelectionStart == line.Offset + value.Index && SelectionLength == value.Length);
        var atLastValue = SelectionLength == 0 && values.Count > 0 && column >= values[^1].Index + values[^1].Length;
        if (finalFieldSelected || atLastValue || IsCaretAtFilterEnd())
        {
            return ChooseBlockFromKeyboard() || finalFieldSelected;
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
