using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using PoeLurker.UI.Services;

namespace PoeLurker.UI.Controls;

public class ItemFilterCompletionProvider : ICompletionProvider
{
    private static readonly Regex ConditionRegex = new(@"^\s*(?<key>Class|BaseType)\b(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex WordRegex = new(@"^\s*(?<word>[A-Za-z]*)$", RegexOptions.Compiled);
    private static readonly Regex BlockRegex = new(@"^(?<word>[A-Za-z]*)$", RegexOptions.Compiled);

    private static readonly string[] Blocks = { "Show", "Hide", "Minimal", "Continue", "Import" };

    private static readonly string[] Conditions =
    {
        "AlternateQuality", "AlwaysShow", "AnyEnchantment", "ArchnemesisMod", "AreaLevel", "BaseArmour",
        "BaseDefencePercentile", "BaseEnergyShield", "BaseEvasion", "BaseType", "BaseWard", "BlightedMap",
        "Class", "Corrupted", "CorruptedMods", "DropLevel", "ElderItem", "ElderMap", "EnchantmentPassiveNode",
        "EnchantmentPassiveNum", "Exceptional", "Fated", "Foulborn", "FracturedItem", "GemLevel",
        "HasCruciblePassiveTree", "HasEaterOfWorldsImplicit", "HasEnchantment", "HasExplicitMod", "HasImplicitMod",
        "HasInfluence", "HasSearingExarchImplicit", "HasVaalUniqueMod", "Height", "Identified", "Imbued",
        "IsVaalUnique", "ItemLevel", "LinkedSockets", "MapTier", "MemoryStrands", "MirageMap", "Mirrored",
        "Quality", "Rarity", "Replica", "Scourged", "ShapedMap", "ShaperItem", "SocketGroup", "Sockets",
        "StackSize", "SynthesisedItem", "TransfiguredGem", "TwiceCorrupted", "UberBlightedMap",
        "UnidentifiedItemTier", "Vestigial", "WaystoneTier", "Width", "ZanaMemory",
    };

    private static readonly HashSet<string> ColorActions = new() { "SetTextColor", "SetBorderColor", "SetBackgroundColor" };

    private static readonly string[] Actions =
    {
        "CustomAlertSound", "CustomAlertSoundOptional", "DisableDropSound", "DisableDropSoundIfAlertSound",
        "EnableDropSound", "EnableDropSoundIfAlertSound", "MinimapIcon", "PlayAlertSound", "PlayAlertSoundPositional",
        "PlayEffect", "SetBackgroundColor", "SetBorderColor", "SetFontSize", "SetTextColor",
    };

    public IReadOnlyList<ICompletionData> GetCompletions(string textBeforeCaret, bool forced, out int prefixLength)
    {
        prefixLength = 0;
        var condition = ConditionRegex.Match(textBeforeCaret);
        if (condition.Success)
        {
            return GetValues(condition, forced, out prefixLength);
        }

        var block = BlockRegex.Match(textBeforeCaret);
        if (block.Success)
        {
            if (block.Groups["word"].Length == 0 && !forced)
            {
                return Array.Empty<ICompletionData>();
            }

            prefixLength = block.Groups["word"].Length;
            return Blocks.Select(b => (ICompletionData)new FilterCompletionData(b, b, null, 2)).ToList();
        }

        var word = WordRegex.Match(textBeforeCaret);
        if (!word.Success || (word.Groups["word"].Length == 0 && !forced))
        {
            return Array.Empty<ICompletionData>();
        }

        prefixLength = word.Groups["word"].Length;
        return Conditions.Select(k => (ICompletionData)new FilterCompletionData(k, k + " ", null, 1, "Condition", isStatement: true))
            .Concat(Actions.Select(k => (ICompletionData)new FilterCompletionData(k, ColorActions.Contains(k) ? k + " 255 105 180" : k + " ", null, 0, "Action", isStatement: true)))
            .ToList();
    }

    private static IReadOnlyList<ICompletionData> GetValues(Match condition, bool forced, out int prefixLength)
    {
        var rest = condition.Groups["rest"].Value;
        var insideQuote = rest.Count(c => c == '"') % 2 == 1;
        string prefix;

        if (insideQuote)
        {
            prefix = rest[(rest.LastIndexOf('"') + 1)..];
        }
        else
        {
            var lastSeparator = rest.LastIndexOfAny(new[] { ' ', '\t', '=', '<', '>', '!' });
            prefix = lastSeparator < 0 ? rest : rest[(lastSeparator + 1)..];
            if (prefix.Length == 0 && !forced)
            {
                prefixLength = 0;
                return Array.Empty<ICompletionData>();
            }
        }

        prefixLength = prefix.Length;
        var closingQuote = insideQuote ? "\"" : null;
        FilterCompletionData CompleteValue(string name)
            => new(name, insideQuote ? name : $"\"{name}\"", closingQuote, 0);

        var catalog = ItemDataLoader.Default.Current;
        return string.Equals(condition.Groups["key"].Value, "Class", StringComparison.OrdinalIgnoreCase)
            ? catalog.ItemClasses.Select(name => (ICompletionData)CompleteValue(name)).ToList()
            : catalog.All.Select(item => (ICompletionData)CompleteValue(item.Name)).ToList();
    }

    private class FilterCompletionData : ICompletionData
    {
        private readonly string _insertText;
        private readonly string _closing;
        private readonly bool _isStatement;

        public FilterCompletionData(string text, string insertText, string closing, double priority,
            string description = null, bool isStatement = false)
        {
            Text = text;
            _insertText = insertText;
            _closing = closing;
            _isStatement = isStatement;
            Priority = priority;
            Description = description;
        }

        public string Text { get; }

        public object Content => new System.Windows.Controls.TextBlock
        {
            Text = Text,
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new System.Windows.Thickness(4, 2, 4, 2),
        };

        public object Description { get; }

        public ImageSource Image => null;

        public double Priority { get; }

        public void Complete(TextArea textArea, ISegment segment, EventArgs insertionRequestEventArgs)
        {
            var document = textArea.Document;
            var insert = _insertText;
            if (_closing != null && (segment.EndOffset >= document.TextLength || document.GetCharAt(segment.EndOffset) != '"'))
            {
                insert += _closing;
            }

            var length = segment.Length;
            if (insert.EndsWith(' ') && segment.EndOffset < document.TextLength)
            {
                var next = document.GetCharAt(segment.EndOffset);
                if (next is ' ' or '\t')
                {
                    insert = insert[..^1] + next;
                    length++;
                }
            }

            var offset = segment.Offset;
            document.Replace(offset, length, insert);
            if (_isStatement && insertionRequestEventArgs is KeyEventArgs { Key: Key.Tab or Key.Enter })
            {
                BindableTextEditor.SelectFirstRightOperand(textArea, offset);
            }
        }
    }
}
