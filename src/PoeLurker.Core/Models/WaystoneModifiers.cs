namespace PoeLurker.Core.Models;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record WaystoneModifier(string Id, string Label, params string[] StatPatterns)
{
    public string Description => Id == "of-union"
        ? "Requires Advanced Item Description in Path of Exile."
        : string.Join(Environment.NewLine, StatPatterns);
}

public static class WaystoneModifiers
{
    // The Waystone catalog uses one entry per modifier family. The built-in damage,
    // critical and curse warnings are handled by the existing Waystone overlay.
    public static IReadOnlyList<WaystoneModifier> Available { get; } = new WaystoneModifier[]
    {
        new("additional-abysses", "Additional Abysses", "Area contains # additional Abysses"),
        new("additional-projectiles", "Additional Projectiles", "Monsters fire # additional Projectiles"),
        new("additional-rare-modifiers", "Additional Rare Monster Modifiers", "Rare Monsters have # additional Modifiers"),
        new("abyss-boss", "Abyssal Boss", "Abysses lead to an Abyssal Boss"),
        new("abyss-depths", "Abyssal Depths", "Abysses lead to an Abyssal Depths"),
        new("abyss-experience", "Abyssal Monster Experience", "Abyssal Monsters grant #% increased Experience"),
        new("abyss-closed-pits", "Abyssal Monster Rewards per Closed Pit", "Abyssal Monsters have increased Difficulty and Reward for each closed Pit"),
        new("abyssal-modifiers", "Additional Abyssal Modifiers", "Natural Rare Monsters in Area have # extra Abyssal Modifiers"),
        new("abyss-pit-rewards", "Abyss Pit Rewards", "Abyss Pits in Area always have Rewards"),
        new("abyss-pit-rarity", "Abyss Pit and Crack Monster Rarity", "Abyss Pits have #% chance to spawn all Monsters as at least Magic", "Abyss Cracks have #% chance to spawn all Monsters as at least Rare"),
        new("abyss-spawns", "Additional Monsters from Abysses", "Abysses spawn #% increased Monsters"),
        new("ailment-stun-threshold", "Ailment & Stun Threshold", "Monsters have #% increased Ailment Threshold", "Monsters have #% increased Stun Threshold"),
        new("armour-break", "Armour Break", "Monsters Break Armour equal to #% of Physical Damage dealt"),
        new("bleeding-on-hit", "Bleeding on Hit", "Monsters have #% chance to inflict Bleeding on Hit"),
        new("chilled-ground", "Chilled Ground", "Area has patches of Chilled Ground"),
        new("less-cooldown-recovery", "Reduced Cooldown Recovery", "Players have #% less Cooldown Recovery Rate"),
        new("elemental-ailment-application", "Elemental Ailment Application", "Monster have #% increased Elemental Ailment Application", "Monsters have #% increased Elemental Ailment Application"),
        new("elemental-penetration", "Elemental Penetration", "Monster Damage Penetrates #% Elemental Resistances"),
        new("extra-energy-shield", "Extra Energy Shield", "Monsters gain #% of maximum Life as Extra maximum Energy Shield"),
        new("ignited-ground", "Ignited Ground", "Area has patches of Ignited Ground"),
        new("incubator-queens", "Incubator Queens", "Area contains # additional Incubator Queens"),
        new("mana-siphoning-ground", "Mana Siphoning Ground", "Area has patches of Mana Siphoning Ground"),
        new("monster-accuracy", "Monster Accuracy", "Monsters have #% increased Accuracy Rating"),
        new("monster-area-of-effect", "Monster Area of Effect", "Monsters have #% increased Area of Effect"),
        new("monster-armour", "Monster Armour", "Monsters are Armoured"),
        new("monster-elemental-resistances", "Monster Elemental Resistances", "#% Monster Elemental Resistances"),
        new("monster-evasion", "Monster Evasion", "Monsters are Evasive"),
        new("monster-life", "Monster Life", "#% more Monster Life"),
        new("monster-speed", "Monster Speed", "Monsters have #% increased Attack, Cast and Movement Speed"),
        new("of-consumption", "Of Consumption", "Natural Rare Monsters in Area Eat the Souls of slain Monsters in their Presence", "Players steal the Eaten Souls of Slain Rare Monsters in Area"),
        new("of-cycling", "Of Cycling", "Players and their Minions deal no damage for # out of every # seconds"),
        new("of-deceleration", "Of Deceleration", "Players have #% less Movement and Skill Speed for each time they've used a Skill Recently"),
        new("of-grasping", "Of Grasping", "Monsters inflict # Grasping Vines on Hit"),
        new("of-retribution", "Of Retribution", "Players are Marked for Death for # seconds", "Players are Marked for Death for # seconds after killing a Rare or Unique monster"),
        new("of-union", "Of Union"),
        new("overrun-by-abyssal", "Overrun by the Abyssal", "Area is overrun by the Abyssal", "# additional Rare Monsters are spawned from Abysses"),
        new("player-maximum-resistances", "Reduced Maximum Player Resistances", "-#% maximum Player Resistances"),
        new("poison-on-hit", "Poison on Hit", "Monsters have #% chance to Poison on Hit"),
        new("less-flask-charges", "Reduced Flask Charges", "Players gain #% reduced Flask Charges"),
        new("less-life-and-es-recovery", "Reduced Life and Energy Shield Recovery", "Players have #% less Recovery Rate of Life and Energy Shield"),
        new("shocked-ground", "Shocked Ground", "Area has patches of Shocked Ground"),
        new("stun-buildup", "Stun Buildup", "Monsters have #% increased Stun Buildup"),
    }.OrderBy(modifier => modifier.Label, StringComparer.OrdinalIgnoreCase).ToArray();

    private static readonly Regex RollPattern = new(
        @"\d+(?:\.\d+)?\(\s*[+\-−]?\d+(?:\.\d+)?\s*[–—-]\s*[+\-−]?\d+(?:\.\d+)?\s*\)|\d+(?:\.\d+)?",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ModifierMarker = new(
        @"\s+\((?:implicit|crafted|desecrated|corrupted|fractured|enchant)\)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex UnionHeader = new(
        @"^\s*\{[^\r\n]*\bSuffix Modifier ""of Union""",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static IReadOnlyList<WaystoneModifier> Detect(IEnumerable<string> statLines, string clipboardText)
    {
        var lines = statLines.Select(Normalize).ToArray();
        var unique = lines.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasOverrun = unique.Contains("Area is overrun by the Abyssal")
            || unique.Contains("# additional Rare Monsters are spawned from Abysses");
        if (hasOverrun && lines.Count(line => line.Equals("Area contains # additional Abysses", StringComparison.OrdinalIgnoreCase)) < 2)
        {
            unique.Remove("Area contains # additional Abysses");
        }

        var hasUnion = clipboardText != null && UnionHeader.IsMatch(clipboardText);
        return Available.Where(modifier => modifier.Id == "of-union"
            ? hasUnion
            : modifier.StatPatterns.Any(unique.Contains)).ToArray();
    }

    private static string Normalize(string line)
    {
        var text = ModifierMarker.Replace(line.Trim(), string.Empty);
        return RollPattern.Replace(text, "#").Replace("+#", "#", StringComparison.Ordinal).Replace('−', '-');
    }
}
