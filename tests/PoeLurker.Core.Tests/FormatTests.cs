using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Events;
using PoeLurker.Patreon.Models;
using System.Text.Json;
using Xunit;

namespace PoeLurker.Core.Tests;

public class FormatTests
{
    [Theory]
    [InlineData("@Seller Hi, I would like to buy your Orb of Chance", true)]
    [InlineData("@Seller Bonjour, je souhaiterais t'acheter ton objet", true)]
    [InlineData("@Seller Thanks!", false)]
    [InlineData(null, false)]
    public void RecognizesTradeWhispers(string whisper, bool expected)
        => Assert.Equal(expected, TradeEventHelper.IsTradeMessage(whisper));

    [Theory]
    [InlineData("Standard")]
    [InlineData(null)]
    public void TestBuyWhisperParsesAsAnIncomingTrade(string league)
    {
        var message = TradeEventHelper.CreateTestBuyWhisper(league);
        var trade = TradeEvent.TryParse($"2025/02/23 12:56:55 402482437 cff94598 [INFO Client 20384] @From ExampleCharacter: {message}");

        Assert.NotNull(trade);
        Assert.Equal("ExampleCharacter", trade.PlayerName);
        Assert.Equal("Orb of Chance", trade.ItemName);
        Assert.Equal(1, trade.Price.NumberOfCurrencies);
        Assert.Equal(CurrencyType.Chaos, trade.Price.CurrencyType);
        Assert.Equal(league, trade.LeagueName);
    }

    [Fact]
    public void PreservesBaseFilterAndPutsCustomRulesFirst()
    {
        const string baseFilter = "# VERSION: v0.9.1\r\nHide\r\n";
        Assert.Equal(baseFilter, FilterText.Compose("   ", baseFilter));
        Assert.Equal("Show\n\n" + baseFilter, FilterText.Compose("Show\r\n", baseFilter));
        Assert.Equal("v0.9.1", FilterText.GetVersion(baseFilter));
        Assert.Null(FilterText.GetVersion("Hide"));
    }

    [Fact]
    public void HighlightsValuableItemsWithoutHighlightingOrdinaryUniqueBases()
    {
        var rules = FilterText.GetValuableItemRules([
            new("UniqueAccessories", "Heavy Belt", "Heavy Belt", 12, 50),
            new("UniqueAccessories", "Heavy Belt", "Heavy Belt", 12, 50),
            new("Currency", "Mirror of Kalandra", "Mirror of Kalandra", 12, 50),
            new("Ritual", "Omen of Light", "Omen of Light", 12, 50),
        ], completePrices: true);

        var blocks = rules.Split("\n\n");
        Assert.Equal(2, blocks.Length);
        Assert.Contains("BaseType == \"Mirror of Kalandra\" \"Omen of Light\"", blocks[0]);
        Assert.DoesNotContain("Rarity", blocks[0]);
        Assert.Contains("BaseType == \"Heavy Belt\"\n    Rarity == Unique", blocks[1]);
        Assert.All(blocks, block =>
        {
            Assert.Contains(FilterText.ExceptionalPresentation, block);
        });
        Assert.Equal(string.Empty, FilterText.GetValuableItemRules([], completePrices: true));
    }

    [Fact]
    public void NeverSinkExceptionalRulesExcludeMixedValueUniqueDiamonds()
    {
        FilterEconomyItem[] items =
        [
            new("UniqueJewels", "Pale Sovereign's Demand", "Diamond", 17, 10000),
            new("UniqueJewels", "Heart of the Well", "Diamond", 0.55, 10000),
            new("UniqueJewels", "Expensive Unique", "Ruby", 12, 50),
            new("Currency", "Mirror of Kalandra", "Mirror of Kalandra", 30, 50),
        ];
        var rules = FilterText.GetValuableItemRules(items, completePrices: true);
        Assert.DoesNotContain("BaseType == \"Diamond\"", rules);
        Assert.Contains("BaseType == \"Ruby\"\n    Rarity == Unique", rules);
        Assert.Contains("BaseType == \"Mirror of Kalandra\"", rules);
        Assert.DoesNotContain("Ruby", FilterText.GetValuableItemRules(items, completePrices: false));
    }

    [Fact]
    public void LowValueUniqueRuleHidesBasesWhenAllPricesAreStrictlyBelowThreshold()
    {
        FilterEconomyItem[] items =
        [
            new("UniqueWeapons", "Cheap", "Shortbow", 0.01, 50),
            new("UniqueWeapons", "Cheap", "Shortbow", 0.02, 50, "Variant"),
            new("UniqueWeapons", "At threshold", "Crude Bow", 0.05, 50),
            new("UniqueAccessories", "Shared one", "Heavy Belt", 0.01, 50),
            new("UniqueAccessories", "Shared two", "Heavy Belt", 0.02, 50),
            new("UniqueJewels", "Mixed variants", "Diamond", 0.01, 50),
            new("UniqueJewels", "Mixed variants", "Diamond", 1, 50, "Variant"),
            new("UniqueAccessories", "Mixed one", "Gold Ring", 0.01, 50),
            new("UniqueAccessories", "Mixed two", "Gold Ring", 1, 50),
            new("Currency", "Orb of Chance", "Orb of Chance", 0.01, 50),
            new("UniqueArmours", "Cheap armour", "Silk Robe", 0.03, 50),
        ];

        var rule = FilterText.GetLowValueUniqueRule(items, 100, 5);

        Assert.Equal("# Unique - 3 base types below 5 Exalted Orbs (poe2.ninja)\nHide\n    Rarity == Unique\n    BaseType == \"Heavy Belt\" \"Shortbow\" \"Silk Robe\"", rule);
        Assert.Empty(FilterText.GetLowValueUniqueRule(items, 100, 1));
    }

    [Fact]
    public void ExceptionalHighlightLeavesRegularTabletsToTabletFilter()
    {
        var rules = FilterText.GetValuableItemRules([
            new("PrecursorTablets", "Overseer Tablet", "Overseer Tablet", 12, 50, "Normal"),
            new("PrecursorTablets", "Unknown Tablet", "Unknown Tablet", 12, 50),
            new("UniqueTablets", "Unique Overseer", "Overseer Tablet", 12, 50),
        ], completePrices: true);

        Assert.Contains("BaseType == \"Overseer Tablet\"\n    Rarity == Unique", rules);
        Assert.DoesNotContain("Unknown Tablet", rules);
        Assert.DoesNotContain("Rarity == Normal", rules);
    }

    [Fact]
    public void TabletTiersUseInclusiveCutoffsAndCombineCompatibleRarities()
    {
        var rules = FilterText.GetTabletRules([
            new("PrecursorTablets", "Abyss Tablet", "Abyss Tablet", 1, 50, "Normal"),
            new("PrecursorTablets", "Abyss Tablet", "Abyss Tablet", .1, 50, "Magic"),
            new("PrecursorTablets", "Abyss Tablet", "Abyss Tablet", .99, 50, "Rare"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", .1, 50, "Normal"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", .1, 50, "Magic"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", .1, 50, "Rare"),
            new("PrecursorTablets", "Temple Tablet", "Temple Tablet", .05, 50, "Normal"),
            new("PrecursorTablets", "Temple Tablet", "Temple Tablet", .049, 50, "Magic"),
            new("PrecursorTablets", "Temple Tablet", "Temple Tablet", .099, 50, "Rare"),
            new("PrecursorTablets", "Overseer Tablet", "Overseer Tablet", 20, 50),
            new("UniqueTablets", "Unique Expedition", "Expedition Tablet", 20, 50),
        ], exaltedRate: 100, chaosRate: 20);

        Assert.Collection(rules.Split("\n\n"),
            block =>
            {
                Assert.Contains("BaseType == \"Abyss Tablet\"\n    Rarity == Normal", block);
                Assert.Contains("MinimapIcon 0 Red Star", block);
            },
            block =>
            {
                Assert.Contains("BaseType == \"Abyss Tablet\" \"Ritual Tablet\"\n    Rarity < Unique", block);
                Assert.Contains("MinimapIcon 0 Red Hexagon", block);
            },
            block =>
            {
                Assert.Contains("BaseType == \"Temple Tablet\"\n    Rarity < Unique\n    Rarity != Magic", block);
                Assert.Contains("MinimapIcon 1 Yellow Hexagon", block);
            });
    }

    [Fact]
    public void TabletTierRuleLeavesUniqueOfTheSameBaseToUniqueFiltering()
    {
        FilterEconomyItem[] items =
        [
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", 1, 50, "Normal"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", 1, 50, "Magic"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", 1, 50, "Rare"),
            new("UniqueTablets", "Unique Ritual", "Ritual Tablet", .01, 50),
        ];

        var tabletRules = FilterText.GetTabletRules(items, exaltedRate: 100, chaosRate: 20);
        var uniqueRule = FilterText.GetLowValueUniqueRule(items, exaltedRate: 100, minimumExaltedValue: 5);

        Assert.StartsWith("# Tablets - S tier\nShow\n    BaseType == \"Ritual Tablet\"\n    Rarity < Unique\n", tabletRules);
        Assert.Single(tabletRules.Split("\n\n"));
        Assert.Contains("Hide\n    Rarity == Unique\n    BaseType == \"Ritual Tablet\"", uniqueRule);
    }

    [Fact]
    public void TabletRulesShareBlocksAcrossOverlappingRarityGroups()
    {
        var rules = FilterText.GetTabletRules([
            new("PrecursorTablets", "Abyss Tablet", "Abyss Tablet", 1, 50, "Normal"),
            new("PrecursorTablets", "Breach Tablet", "Breach Tablet", 1, 50, "Magic"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", 1, 50, "Normal"),
            new("PrecursorTablets", "Ritual Tablet", "Ritual Tablet", 1, 50, "Magic"),
        ], exaltedRate: 100, chaosRate: 0);

        Assert.Collection(rules.Split("\n\n"),
            block => Assert.Contains("BaseType == \"Abyss Tablet\" \"Ritual Tablet\"\n    Rarity == Normal", block),
            block => Assert.Contains("BaseType == \"Breach Tablet\" \"Ritual Tablet\"\n    Rarity == Magic", block));
    }

    [Fact]
    public void ValuableItemRulesUseCustomSoundWithBuiltInFallback()
    {
        const string soundPath = @"C:\Users\Player\AppData\Roaming\PoeLurker\NinjaFilter.mp3";
        var rules = FilterText.GetValuableItemRules([
            new("UniqueAccessories", "Heavy Belt", "Heavy Belt", 12, 50),
            new("Currency", "Mirror of Kalandra", "Mirror of Kalandra", 12, 50),
        ], completePrices: true, soundPath);

        Assert.All(rules.Split("\n\n"), block =>
        {
            Assert.Contains("PlayAlertSound 6 300", block);
            Assert.Contains($"CustomAlertSoundOptional \"{soundPath}\" 300", block);
        });
    }

    [Fact]
    public void NeverSinkCompositionRetainsWeaponProgressionAndEconomyOverrides()
    {
        (string Name, int? RequiredLevel)[] weapons =
        [
            ("Crude Bow", 1),
            ("Shortbow", 10),
            ("Expert Bow", 65),
        ];
        const string baseFilter = "# VERSION: 1.0.1a\nHide";
        const string customRule = "Show\n    BaseType == \"Scroll of Wisdom\"";
        var weaponRules = FilterText.GetWeaponRule(weapons);
        var economyRules = FilterText.GetValuableItemRules(
            [new("Currency", "Mirror of Kalandra", "Mirror of Kalandra", 30, 50)], completePrices: true);
        var result = FilterText.Compose(customRule, FilterText.Compose(economyRules, FilterText.Compose(weaponRules, baseFilter)));

        Assert.StartsWith(customRule + "\n\n" + economyRules, result);
        Assert.Contains("Hide\n    BaseType == \"Crude Bow\"\n    Rarity < Unique\n    AreaLevel >= 12\n    AreaLevel < 65", result);
        Assert.Contains("AreaLevel < 65\n    BaseType == \"Crude Bow\" \"Shortbow\"", result);
        Assert.Contains("# End Game\nShow\n    Rarity < Unique\n    BaseType == \"Expert Bow\"\n    SetFontSize 45\n    SetBorderColor 255 105 247 255\n    Continue", result);
        Assert.EndsWith(baseFilter, result);
    }

    [Fact]
    public void WeaponProgressionCanKeepEarlierBasesVisible()
    {
        var rules = FilterText.GetWeaponRule(
            [("Ashen Staff", 1), ("Pyrophyte Staff", 20), ("Infernal Staff", 65)], hideOutdatedBases: false);

        Assert.DoesNotContain("Hide\n", rules);
        Assert.Contains("AreaLevel < 65\n    BaseType == \"Ashen Staff\" \"Pyrophyte Staff\"", rules);
        Assert.Contains("# End Game\nShow\n    Rarity < Unique\n    BaseType == \"Infernal Staff\"", rules);
    }

    [Fact]
    public void ValuableItemHighlightDefaultsOffAndPersistsPerPlayer()
    {
        var player = JsonSerializer.Deserialize<Player>("{\"Name\":\"Resuma\"}");
        Assert.False(player.HighlightValuableItems);
        player.HighlightValuableItems = true;
        Assert.True(JsonSerializer.Deserialize<Player>(JsonSerializer.Serialize(player)).HighlightValuableItems);
        Assert.False(new Player().HighlightValuableItems);
    }

    [Fact]
    public void RecognizesEncodedBuildAndRejectsInvalidCode()
    {
        var service = new PathOfBuildingService();
        const string xml = "<PathOfBuilding><Build /></PathOfBuilding>";
        Assert.True(PathOfBuildingService.IsValid(service.Encode(xml)));
        Assert.False(PathOfBuildingService.IsValid("not a build"));
        Assert.False(PathOfBuildingService.IsValid(service.Encode("<PathOfBuilding>")));
    }

    [Theory]
    [InlineData("Shadow", "Assassin", "Shadow1")]
    [InlineData("Shadow", "Infiltrator", "Shadow2")]
    [InlineData("Duelist", "Master at Arms", "Duelist1")]
    [InlineData("Duelist", "Knight", "Duelist2")]
    public void ImportsAndExportsPoe2AscendancyBuilds(string className, string ascendancy, string internalId)
    {
        var service = new PathOfBuildingService();
        var xml = $"""
            <PathOfBuilding2><Build className="{className}" ascendClassName="{ascendancy}" /></PathOfBuilding2>
            """;

        var build = service.Decode(xml);

        Assert.True(build.IsPoe2);
        Assert.Equal(className, build.Class);
        Assert.Equal(ascendancy, build.Ascendancy);
        using var plannerBuild = JsonDocument.Parse(service.ConvertToOfficialBuild(build.Value));
        Assert.Equal(internalId, plannerBuild.RootElement.GetProperty("ascendancy").GetString());
    }

    [Fact]
    public void DistinguishesPoe1AssassinBuilds()
    {
        var service = new PathOfBuildingService();
        const string xml = """
            <PathOfBuilding><Build className="Shadow" ascendClassName="Assassin" /></PathOfBuilding>
            """;

        Assert.False(service.Decode(xml).IsPoe2);
    }

    [Fact]
    public void ReadsPrimaryWeaponsFromActiveItemSet()
    {
        const string xml = """
            <PathOfBuilding2>
                <Build />
                <Items activeItemSet="3">
                    <Item id="1">Rarity: RARE
            Vengeance Hunger
            Ornate Knife</Item>
                    <Item id="2">Rarity: RARE
            Pandemonium Skewer
            Ritual Dagger</Item>
                    <Item id="3">Rarity: NORMAL
            Slim Mace</Item>
                    <ItemSet id="1"><Slot name="Weapon 1" itemId="3" /></ItemSet>
                    <ItemSet id="3">
                        <Slot name="Weapon 2" itemId="2" />
                        <Slot name="Weapon 1 Swap" itemId="3" />
                        <Slot name="Weapon 1" itemId="1" />
                    </ItemSet>
                </Items>
            </PathOfBuilding2>
            """;

        var build = new PathOfBuildingService().Decode(xml);

        Assert.Equal(new[] { ("Ornate Knife", false), ("Ritual Dagger", false) }, build.EquippedWeapons);
    }

    [Theory]
    [InlineData("57", "154", "119", "Dex Int")]
    [InlineData("100", "75", "15", "Str Dex")]
    [InlineData("100", "74", "15", "Str")]
    [InlineData("75", "90", "100", "Int Dex")]
    [InlineData("75", "75", "100", "Int Str")]
    [InlineData("29", "74", "100", "Int")]
    [InlineData("90", "72", "invalid", "")]
    public void DetectsHybridBuildsFromExportedAttributeTotals(string str, string dex, string intelligence, string expected)
    {
        var service = new PathOfBuildingService();
        var xml = $"""
            <PathOfBuilding2>
                <Build>
                    <PlayerStat stat="Str" value="{str}" />
                    <PlayerStat stat="Dex" value="{dex}" />
                    <PlayerStat stat="Int" value="{intelligence}" />
                </Build>
            </PathOfBuilding2>
            """;

        var build = service.Decode(service.Encode(xml));

        var expectedAttributes = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(expectedAttributes, build.PreferredAttributes);
        Assert.Equal(expectedAttributes.FirstOrDefault(), build.DominantAttribute);
    }

    [Fact]
    public void LeavesDominantAttributeUnsetWithoutExportedTotals()
    {
        var service = new PathOfBuildingService();
        const string xml = """
            <PathOfBuilding2>
                <Build />
                <Tree>
                    <Spec nodes="1">
                        <Overrides><AttributeOverride strNodes="1" /></Overrides>
                    </Spec>
                </Tree>
            </PathOfBuilding2>
            """;

        var build = service.Decode(service.Encode(xml));

        Assert.Empty(build.PreferredAttributes);
        Assert.Null(build.DominantAttribute);
    }

    [Fact]
    public void PlannerExportPreservesUnicodeAndOmitsDisabledSections()
    {
        var service = new PathOfBuildingService();
        const string xml = "<PathOfBuilding><Build /><Notes>Équipement</Notes><Items /><Tree /><Skills /></PathOfBuilding>";
        var json = service.ConvertToOfficialBuild(service.Encode(xml), "Fixture", false, false, false);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("Fixture", root.GetProperty("name").GetString());
        Assert.Equal("Équipement", root.GetProperty("description").GetString());
        Assert.False(root.TryGetProperty("inventory_slots", out _));
        Assert.False(root.TryGetProperty("passives", out _));
        Assert.False(root.TryGetProperty("skills", out _));
    }
}
