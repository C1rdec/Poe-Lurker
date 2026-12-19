using System.Text.RegularExpressions;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace PoeLurker.UI.Controls;

internal sealed class ItemFilterSyntaxColorizer : DocumentColorizingTransformer
{
    private static readonly Regex Tokens = new(
        "(?<comment>#.*)|(?<quoted>\"[^\"]*\"?)|(?<statement>(?<=^\\s*)[A-Za-z]+\\b)"
        + @"|(?<operator>==|!=|<=|>=|[=<>])|(?<value>\b(?:Normal|Magic|Rare|Unique|True|False|\d+)\b)",
        RegexOptions.Compiled);

    private static readonly Brush Red = CreateBrush(0xFF, 0x5C, 0x5C);
    private static readonly Brush Green = CreateBrush(0x7E, 0xD9, 0x78);
    private static readonly Brush Orange = CreateBrush(0xFF, 0xA1, 0x45);
    private static readonly Brush Blue = CreateBrush(0x8F, 0xD5, 0xFF);
    private static readonly Brush Purple = CreateBrush(0xD5, 0xA0, 0xFF);
    private static readonly Brush Gray = CreateBrush(0x92, 0x92, 0x92);

    protected override void ColorizeLine(DocumentLine line)
    {
        var text = CurrentContext.Document.GetText(line);
        foreach (Match token in Tokens.Matches(text))
        {
            var color = GetColor(token);
            ChangeLinePart(line.Offset + token.Index, line.Offset + token.Index + token.Length,
                element => element.TextRunProperties.SetForegroundBrush(color));
        }
    }

    private static Brush GetColor(Match token)
    {
        if (token.Groups["statement"].Success)
        {
            return token.Value switch
            {
                "Hide" => Red,
                "Show" or "Minimal" => Green,
                _ => Orange,
            };
        }

        if (token.Groups["comment"].Success)
        {
            return Gray;
        }

        if (token.Groups["quoted"].Success)
        {
            return Blue;
        }

        return token.Groups["operator"].Success ? Red : Purple;
    }

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
