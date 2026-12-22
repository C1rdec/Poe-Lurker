using System.Text.Json;
using PoeLurker.Core.Services;
using Xunit;

namespace PoeLurker.Core.Tests;

public class FilterEconomyCacheTests
{
    [Fact]
    public async Task LastPublishedLeagueCanBeRecoveredOfflineWithoutReplacingNewerData()
    {
        var directory = Directory.CreateTempSubdirectory("PoeLurkerEconomyTests-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var cache = new FilterEconomyCache(directory.FullName);
            var now = DateTimeOffset.UtcNow;
            var current = Snapshot("Challenge", now);
            var older = Snapshot("Challenge", now.AddHours(-1));

            Assert.True(await cache.SaveAsync(JsonSerializer.Serialize(current), current, token));
            Assert.False(await cache.SaveAsync(JsonSerializer.Serialize(older), older, token));
            Assert.False(await cache.SaveAsync(JsonSerializer.Serialize(current with { CoveredCategories = ["Currency"] }),
                current with { CoveredCategories = ["Currency"] }, token));

            var recovered = await cache.ReadAsync(null, token);
            Assert.Equal("Challenge", recovered.League);
            Assert.Equal(current.UpdatedAtUtc, recovered.UpdatedAtUtc);
            Assert.NotNull(await cache.ReadAsync("Challenge", token));
            Assert.Null(await cache.ReadAsync("Other", token));

            // Upgrade from a prior build that saved only the league-specific file.
            File.Delete(Path.Combine(directory.FullName, "filter-economy-current.json"));
            Assert.Equal("Challenge", (await cache.ReadAsync(null, token)).League);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void SnapshotIsUsableOnlyForItsLeagueAndFreshPrices()
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = Snapshot("Challenge", now);

        Assert.True(snapshot.IsUsable("challenge", now));
        Assert.False(snapshot.IsUsable("Other", now));
        Assert.False(snapshot.IsUsable("Challenge", now.AddHours(25)));
        Assert.False(snapshot.IsUsable("Challenge", now.AddMinutes(-1)));
    }

    [Fact]
    public void SnapshotWithNoValidPricesIsRejected()
    {
        var snapshot = Snapshot("Challenge", DateTimeOffset.UtcNow) with
        {
            Items = [new("Currency", "Orb", "Orb", 0, null)],
        };
        Assert.Throws<JsonException>(() => FilterEconomySnapshot.Parse(JsonSerializer.Serialize(snapshot)));
    }

    private static FilterEconomySnapshot Snapshot(string league, DateTimeOffset now) => new(
        2, league, now, new() { ["exalted"] = 100 }, ["Currency", "UniqueWeapons"],
        [new("Currency", "Exalted Orb", "Exalted Orb", 0.01, 100)]);
}
