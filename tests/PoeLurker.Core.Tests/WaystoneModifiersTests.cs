namespace PoeLurker.Core.Tests;

using System.Text.Json;
using PoeLurker.Core.Models;
using Xunit;

public sealed class WaystoneModifiersTests
{
    [Theory]
    [InlineData("Monsters have 35% increased Stun Threshold", "ailment-stun-threshold")]
    [InlineData("Monsters have 62(60–69)% increased Stun Threshold", "ailment-stun-threshold")]
    [InlineData("Monsters have 50% increased Ailment Threshold", "ailment-stun-threshold")]
    [InlineData("−8(-10—-8)% maximum Player Resistances", "player-maximum-resistances")]
    [InlineData("Monsters inflict 1 Grasping Vines on Hit (desecrated)", "of-grasping")]
    public void MatchesModifierFamiliesAcrossRolls(string stat, string expected)
        => Assert.Equal(expected, Assert.Single(WaystoneModifiers.Detect([stat], null)).Id);

    [Fact]
    public void CompoundAffixProducesOneMatchAndKeepsBuiltInsOutOfThePicker()
    {
        var matches = WaystoneModifiers.Detect(
        [
            "Monsters have 35% increased Ailment Threshold",
            "Monsters have 35% increased Stun Threshold",
            "Monsters deal 15% of Damage as Extra Fire",
            "Monsters have 200% increased Critical Hit Chance",
            "Players are periodically Cursed with Temporal Chains",
        ], null);

        Assert.Equal("ailment-stun-threshold", Assert.Single(matches).Id);
    }

    [Fact]
    public void OverrunDoesNotMatchItsSecondaryAbyssStatAsAnotherAffix()
    {
        var matches = WaystoneModifiers.Detect(
        [
            "3 additional Rare Monsters are spawned from Abysses",
            "Area contains 14 additional Abysses",
            "Area is overrun by the Abyssal",
        ], null);

        Assert.Equal("overrun-by-abyssal", Assert.Single(matches).Id);
    }

    [Fact]
    public void FindsUnionByItsAdvancedModifierHeader()
        => Assert.Equal("of-union", Assert.Single(WaystoneModifiers.Detect(
            [], "--------\r\n{ Suffix Modifier \"of Union\" }\r\n--------")).Id);

    [Fact]
    public void EachCharacterRetainsItsOwnAssociationsThroughSerialization()
    {
        var players = new Player[]
        {
            new() { Name = "First", WaystoneIcons = new() { ["ailment-stun-threshold"] = "shield", ["additional-projectiles"] = "target" } },
            new() { Name = "Second", WaystoneIcons = new() { ["ailment-stun-threshold"] = "cold" } },
        };
        var restored = JsonSerializer.Deserialize<Player[]>(JsonSerializer.Serialize(players));

        Assert.Equal("shield", restored[0].WaystoneIcons["ailment-stun-threshold"]);
        Assert.Equal("target", restored[0].WaystoneIcons["additional-projectiles"]);
        Assert.Equal("cold", Assert.Single(restored[1].WaystoneIcons).Value);
        Assert.Empty(JsonSerializer.Deserialize<Player>("{}").WaystoneIcons);
    }
}
