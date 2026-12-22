using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ColorPicker;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace PoeLurker.UI.Controls;

public class ColorSwatchGenerator : VisualLineElementGenerator
{
    private static readonly Regex ColorRegex = new(
        @"^\s*Set(?:Text|Border|Background)Color\s+(?<value>(?<r>\d{1,3})\s+(?<g>\d{1,3})\s+(?<b>\d{1,3})(?<a>\s+\d{1,3})?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static Group GetColorOperand(string text) => ColorRegex.Match(text).Groups["value"];

    public override int GetFirstInterestedOffset(int startOffset)
    {
        var line = CurrentContext.VisualLine.FirstDocumentLine;
        var match = ColorRegex.Match(CurrentContext.Document.GetText(line));
        if (!match.Success)
        {
            return -1;
        }

        var offset = line.Offset + match.Groups["r"].Index;
        return offset >= startOffset ? offset : -1;
    }

    public override VisualLineElement ConstructElement(int offset)
    {
        var document = CurrentContext.Document;
        var line = document.GetLineByOffset(offset);
        var match = ColorRegex.Match(document.GetText(line));
        if (!match.Success)
        {
            return null;
        }

        var textView = CurrentContext.TextView;
        var lineHeight = textView.DefaultLineHeight;
        var swatchSize = Math.Min(14, lineHeight * 0.8);
        var picker = new PortableColorPicker
        {
            Width = swatchSize,
            Height = swatchSize,
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            IsTabStop = false,
            ShowAlpha = false,
            ShowFractionalPart = false,
            SelectedColor = Color.FromRgb(ToByte(match.Groups["r"].Value), ToByte(match.Groups["g"].Value), ToByte(match.Groups["b"].Value)),
        };
        // Center the swatch within the normal text line so it does not increase line height.
        TextBlock.SetBaselineOffset(picker, textView.DefaultBaseline - (lineHeight - swatchSize) / 2);
        KeyboardNavigation.SetTabNavigation(picker, KeyboardNavigationMode.None);

        if (Application.Current.TryFindResource("DefaultColorPickerStyle") is Style style)
        {
            picker.Style = style;
        }

        var lineOffset = line.Offset;
        var committedColor = picker.SelectedColor;

        void CommitColor()
        {
            if (picker.SelectedColor != committedColor)
            {
                committedColor = picker.SelectedColor;
                ApplyColor(document, lineOffset, committedColor);
            }
        }

        // Replacing the document text rebuilds the inline swatch and closes its popup.
        // Keep the picker alive while the user drags, and commit on release.
        picker.ColorChanged += (_, _) =>
        {
            if (Mouse.LeftButton == MouseButtonState.Released)
            {
                CommitColor();
            }
        };

        if (picker.FindName("popup") is Popup { Child: UIElement popupContent })
        {
            // The popup's mouse events also bubble to the editor, which would
            // otherwise capture the mouse for text selection and close the popup.
            popupContent.MouseDown += (_, e) => e.Handled = true;
            popupContent.AddHandler(UIElement.MouseLeftButtonUpEvent,
                new MouseButtonEventHandler((_, e) =>
                {
                    e.Handled = true;
                    CommitColor();
                }), true);
        }

        return new InlineObjectElement(0, picker);
    }

    private static void ApplyColor(TextDocument document, int lineOffset, Color color)
    {
        if (lineOffset > document.TextLength)
        {
            return;
        }

        var line = document.GetLineByOffset(lineOffset);
        var match = ColorRegex.Match(document.GetText(line));
        if (!match.Success)
        {
            return;
        }

        var start = line.Offset + match.Groups["r"].Index;
        var end = line.Offset + match.Groups["b"].Index + match.Groups["b"].Length;
        var current = document.GetText(start, end - start);
        var replacement = $"{color.R} {color.G} {color.B}";
        if (current != replacement)
        {
            document.Replace(start, end - start, replacement);
        }
    }

    private static byte ToByte(string value) => (byte)Math.Min(255, int.Parse(value));
}
