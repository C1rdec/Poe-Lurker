using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models.Ninja;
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
            new() { BaseType = "Heavy Belt", Category = "UniqueAccessories" },
            new() { BaseType = "Heavy Belt", Category = "UniqueAccessories" },
            new() { BaseType = "Mirror of Kalandra", Category = "Currency" },
            new() { BaseType = "Omen of Light", Category = "Ritual" },
        ]);

        var blocks = rules.Split("\n\n");
        Assert.Equal(2, blocks.Length);
        Assert.Contains("BaseType == \"Mirror of Kalandra\" \"Omen of Light\"", blocks[0]);
        Assert.DoesNotContain("Rarity", blocks[0]);
        Assert.Contains("BaseType == \"Heavy Belt\"\n    Rarity == Unique", blocks[1]);
        Assert.All(blocks, block =>
        {
            Assert.Contains("SetBackgroundColor 30 0 65 255", block);
            Assert.Contains("PlayAlertSound 15 300", block);
            Assert.Contains("PlayEffect Purple", block);
            Assert.Contains("MinimapIcon 0 Purple Star", block);
        });
        Assert.Equal(string.Empty, FilterText.GetValuableItemRules([]));
    }

    [Fact]
    public void ValuableItemRulesUseCustomSoundWithBuiltInFallback()
    {
        const string soundPath = @"C:\Users\Player\AppData\Roaming\PoeLurker\NinjaFilter.mp3";
        var rules = FilterText.GetValuableItemRules([
            new() { BaseType = "Heavy Belt", Category = "UniqueAccessories" },
            new() { BaseType = "Mirror of Kalandra", Category = "Currency" },
        ], soundPath);

        Assert.All(rules.Split("\n\n"), block =>
        {
            Assert.Contains("PlayAlertSound 15 300", block);
            Assert.Contains($"CustomAlertSoundOptional \"{soundPath}\" 300", block);
        });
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
