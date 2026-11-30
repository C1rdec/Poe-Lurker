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
