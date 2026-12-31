namespace PoeLurker.Core.Tests;

using PoeLurker.Core.Helpers;
using PoeLurker.Patreon.Models;
using Xunit;

public sealed class ItemInspectionAffixesTests
{
    [Fact]
    public void RefreshHighlightsOnlyAddedAffixesAndClearsOldHighlightsOnRepeat()
    {
        ItemInspectionAffix[] previous = [new("20% increased Spell Damage")];
        ItemInspectionAffix[] current =
        [
            new("+5 to Level of all Chaos Spell Skills"),
            new("23(20-25)% increased Spell Damage"),
            new("23(20-25)% increased Spell Damage"),
        ];

        Assert.True(ItemInspectionAffixes.TryRefresh("Rending Staff", previous, "Rending Staff", current, out var refreshed));
        Assert.Equal(new[] { true, false, true }, refreshed.Select(affix => affix.IsNew));
        Assert.True(ItemInspectionAffixes.TryRefresh("Rending Staff", refreshed, "Rending Staff", current, out var repeated));
        Assert.All(repeated, affix => Assert.False(affix.IsNew));
    }

    [Fact]
    public void RefreshKeepsKnownTiersAndHybridGroupsWhenTheNewCopyHasNoAdvancedDetails()
    {
        ItemInspectionAffix[] previous =
        [
            new("20(18-22)% increased Spell Damage", "Prefix", "T3", ModifierIndex: 1, Origin: "Crafted"),
            new("+35 to maximum Mana", ModifierIndex: 1, Origin: "Crafted"),
        ];
        ItemInspectionAffix[] current =
        [
            new("20% increased Spell Damage"),
            new("+35 to maximum Mana"),
            new("+81 to Accuracy Rating"),
        ];

        Assert.True(ItemInspectionAffixes.TryRefresh("Rending Staff", previous, "Rending Staff", current, out var refreshed));
        var groups = ItemInspectionAffixes.GetGroups(refreshed).ToArray();
        Assert.Equal("T3", groups[0].Tier);
        Assert.Equal(["20% increased Spell Damage", "+35 to maximum Mana"], groups[0].Lines.Select(line => line.Text));
        Assert.All(groups[0].Lines, line => Assert.Equal("Crafted", line.Origin));
        Assert.Equal(new ItemInspectionAffix("+81 to Accuracy Rating", IsNew: true), Assert.Single(groups[1].Lines));
        Assert.Equal(2, groups.Length);
    }

    [Theory]
    [InlineData("Other Staff", "20% increased Spell Damage")]
    [InlineData("Rending Staff", "15% increased Attack Speed")]
    public void DifferentBaseOrMissingPreviousAffixDoesNotRefresh(string baseType, string affix)
    {
        Assert.False(ItemInspectionAffixes.TryRefresh(
            "Rending Staff", [new("20% increased Spell Damage")], baseType, [new(affix)], out _));
    }

    [Theory]
    [InlineData(82, Rarity.Rare, "Tempest Call", true)]
    [InlineData(82, Rarity.Rare, "Storm Bane", false)]
    [InlineData(81, Rarity.Rare, "Tempest Call", false)]
    [InlineData(82, Rarity.Magique, "Heavy Rending Staff", false)]
    public void DismissedRareItemRequiresTheSameLevelAndName(
        int level, Rarity rarity, string title, bool matches)
    {
        Assert.Equal(matches, ItemInspectionAffixes.MatchesCraftingItem(
            82, Rarity.Rare, "Tempest Call", level, rarity, title));
    }

    [Theory]
    [InlineData(Rarity.Normal, Rarity.Magique)]
    [InlineData(Rarity.Normal, Rarity.Rare)]
    [InlineData(Rarity.Magique, Rarity.Rare)]
    [InlineData(Rarity.Magique, Rarity.Magique)]
    public void DismissedItemMayGainANameOrRarityWhenCrafting(Rarity previous, Rarity current)
    {
        Assert.True(ItemInspectionAffixes.MatchesCraftingItem(
            82, previous, "Rending Staff", 82, current, "New Name"));
    }

    [Theory]
    [InlineData("20% increased Spell Damage", true)]
    [InlineData("21% increased Spell Damage", false)]
    public void MatchingAnUnnamedCraftingItemAllowsNewAffixesButRequiresExistingRolls(string existing, bool matches)
    {
        Assert.Equal(matches, ItemInspectionAffixes.TryRefresh(
            "Rending Staff", [new("20(18-22)% increased Spell Damage")],
            "Rending Staff", [new(existing), new("+35 to maximum Mana")], out var refreshed, matchRolls: true));
        if (matches)
        {
            Assert.Equal("+35 to maximum Mana", Assert.Single(refreshed, affix => affix.IsNew).Text);
        }
    }

    [Fact]
    public void FindsTheBaseTypeWhenARareHasACustomNameOrAMagicItemGainsASuffix()
    {
        const string rare = "Item Class: Staves\nRarity: Rare\nTempest Call\nRending Staff\n--------";
        const string magic = """
            Item Class: Staves
            Rarity: Magic
            Heavy Rending Staff of the Fox
            --------
            { Prefix Modifier "Heavy" (Tier: 8) }
            30% increased Physical Damage
            { Suffix Modifier "of the Fox" (Tier: 2) }
            +11 to Dexterity
            """;

        Assert.Equal("Rending Staff", ItemInspectionAffixes.GetBaseType(rare, ""));
        Assert.Equal("Rending Staff", ItemInspectionAffixes.GetBaseType(magic, ""));
        Assert.Equal($"Tempest Call{Environment.NewLine}Rending Staff", ItemInspectionAffixes.GetItemTitle(rare, ""));
        Assert.Equal("Heavy Rending Staff of the Fox", ItemInspectionAffixes.GetItemTitle(magic, ""));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsOnlyExplicitModifiersAndUsesAvailableTierInformation(bool detailed)
    {
        const string staff = """
            Item Class: Staves
            Rarity: Rare
            Tempest Call
            Rending Staff
            --------
            Quality: +20% (augmented)
            --------
            Requires: Level 62, 60 Int
            --------
            Sockets: S S
            --------
            Item Level: 82
            --------
            11% increased Spirit (implicit)
            --------
            50% increased Spell Damage (rune)
            +1 to Level of all Spell Skills (rune)
            --------
            Grants Skill: Level 19 Soulrend
            Grants Skill: Level 19 Accelerated Growth
            --------
            { Prefix Modifier "Apocalyptic" (Tier: 1) — Chaos, Caster, Gem }
            +5 to Level of all Chaos Spell Skills
            { Prefix Modifier "Aqua" (Tier: 6) — Mana }
            +136(129-158) to maximum Mana
            { Crafted Prefix Modifier "Incanter's" (Tier: 3) }
            69(67-76)% more Spell Damage
            { Fractured Suffix Modifier "of Blood" (Tier: 1) }
            Trigger Accelerated Growth when you Drench an enemy — Unscalable Value
            { Fractured Suffix Modifier "of the Hearth" (Tier: 1) — Mana }
            19(18-22)% increased Mana Regeneration Rate
            15% increased Light Radius
            { Desecrated Suffix Modifier "of Amanamu" (Tier: 1) — Life, Caster }
            34(25-35)% of Spell Mana Cost Converted to Life Cost
            --------
            Fractured Item

            """;

        ItemInspectionAffix[] expected =
        [
            new("+5 to Level of all Chaos Spell Skills", "Prefix", "T1", ModifierIndex: 1),
            new("+136(129-158) to maximum Mana", Tier: "T6", ModifierIndex: 2),
            new("69(67-76)% more Spell Damage", Tier: "T3", ModifierIndex: 3, Origin: "Crafted"),
            new("Trigger Accelerated Growth when you Drench an enemy — Unscalable Value", "Suffix", "T1", ModifierIndex: 4, Origin: "Fractured"),
            new("19(18-22)% increased Mana Regeneration Rate", Tier: "T1", ModifierIndex: 5, Origin: "Fractured"),
            new("15% increased Light Radius", ModifierIndex: 5, Origin: "Fractured"),
            new("34(25-35)% of Spell Mana Cost Converted to Life Cost", Tier: "T1", ModifierIndex: 6, Origin: "Desecrated"),
        ];
        var clipboardLines = staff.Split('\n').Where(line => detailed || !line.TrimStart().StartsWith('{'));
        string[] parsedModifiers =
        [
            "11% increased Spirit (implicit)",
            "50% increased Spell Damage (rune)",
            "Grants Skill: Level 19 Soulrend",
            ..expected.Select(affix => affix.Text),
        ];
        var affixes = ItemInspectionAffixes.GetAffixes(string.Join('\n', clipboardLines), parsedModifiers);

        Assert.Equal(detailed ? expected : expected.Select(affix => new ItemInspectionAffix(affix.Text)), affixes);
        var groups = ItemInspectionAffixes.GetGroups(affixes).ToArray();
        Assert.Equal(detailed ? 6 : 7, groups.Length);
        Assert.Equal(detailed ? 2 : 1, groups[4].Lines.Count);
    }

    [Theory]
    [InlineData("crafted", "Crafted")]
    [InlineData("desecrated", "Desecrated")]
    [InlineData("fractured", "Fractured")]
    public void UsesModifierMarkersFromBasicCopies(string marker, string origin)
    {
        var line = $"+59 to Spirit ({marker})";

        Assert.Equal(new ItemInspectionAffix("+59 to Spirit", Origin: origin),
            Assert.Single(ItemInspectionAffixes.GetAffixes(line, [line])));
    }
}
