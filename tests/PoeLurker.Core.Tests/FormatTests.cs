using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;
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

    [Theory]
    [InlineData("PathOfBuilding2", "1,2,3,4,5", "1,8,9", "2, 3, 3", "4", "Dex Str Int")]
    [InlineData("PathOfBuilding2", "1,2,3", "1", "2", "3", "Str Dex Int")]
    [InlineData("PathOfBuilding2", "4,5", "1", "2", "3", null)]
    [InlineData("PathOfBuilding", "1,2,3", "1", "2,3", "", null)]
    public void CountsAllocatedTravelNodeChoices(string root, string nodes, string str, string dex, string intelligence, string expected)
    {
        var service = new PathOfBuildingService();
        var xml = $"""
            <{root}>
                <Build />
                <Tree activeSpec="1">
                    <Spec nodes="{nodes}">
                        <Overrides>
                            <AttributeOverride strNodes="{str}" dexNodes="{dex}" intNodes="{intelligence}" />
                        </Overrides>
                    </Spec>
                </Tree>
            </{root}>
            """;

        var build = service.Decode(service.Encode(xml));

        var expectedAttributes = expected?.Split(' ') ?? [];
        Assert.Equal(expectedAttributes, build.SelectedSkillTree.TravelAttributes);
        Assert.Equal(expectedAttributes.FirstOrDefault(), build.SelectedSkillTree.DominantTravelAttribute);
    }

    [Fact]
    public void KeepsTravelChoiceInferenceSeparateForEachPassiveTree()
    {
        var service = new PathOfBuildingService();
        const string xml = """
            <PathOfBuilding2>
                <Build />
                <Tree activeSpec="1">
                    <Spec title="Leveling" nodes="1,2">
                        <Overrides><AttributeOverride intNodes="1,2" /></Overrides>
                    </Spec>
                    <Spec title="Endgame" nodes="1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25">
                        <Overrides><AttributeOverride dexNodes="1,2,3,4,5,6" /></Overrides>
                    </Spec>
                    <Spec title="Legacy" nodes="1,2" />
                </Tree>
            </PathOfBuilding2>
            """;

        var build = service.Decode(xml);

        Assert.Equal("Dex", build.SelectedSkillTree.DominantTravelAttribute);
        build.SelectedSkillTree = build.SkillTrees.Single(tree => tree.Title == "Leveling");
        Assert.Equal("Int", build.SelectedSkillTree.DominantTravelAttribute);
        Assert.Null(build.SkillTrees.Single(tree => tree.Title == "Legacy").DominantTravelAttribute);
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
