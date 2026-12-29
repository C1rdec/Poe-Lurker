using System.Globalization;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models.Ninja;
using Xunit;

namespace PoeLurker.Core.Tests;

public class CurrencyPriceTests
{
    [Theory]
    [InlineData(1, 0.25, "1", CurrencyPrice.ChaosIcon)]
    [InlineData(0.99999, 0.25, "4", CurrencyPrice.ExaltedIcon)]
    [InlineData(0.25, 0.25, "1", CurrencyPrice.ExaltedIcon)]
    [InlineData(38.09, 0.25, "38.1", CurrencyPrice.ChaosIcon)]
    [InlineData(0.62, 0.1, "6.2", CurrencyPrice.ExaltedIcon)]
    [InlineData(0.001, 0.25, "<0.1", CurrencyPrice.ExaltedIcon)]
    public void ValueSelectsUnitBeforeRoundingAndUsesDecimalPoint(double chaosPrice, double exaltedPrice, string value, string icon)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-CA");
            var prices = CurrencyPrice.FromOverview(new Poe2ExchangeOverview
            {
                Core = new() { Primary = "chaos" },
                Lines =
                [
                    new() { Id = "chance", PrimaryValue = chaosPrice },
                    new() { Id = "exalted", PrimaryValue = exaltedPrice },
                ],
            });

            var chance = Assert.Single(prices, row => row.Name == "Orb of Chance");
            Assert.Equal(value, chance.Value);
            Assert.Equal(icon, chance.UnitIcon);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void RowsSortByUnroundedChaosValueAndChaosDisplaysInExalted()
    {
        var prices = CurrencyPrice.FromOverview(new Poe2ExchangeOverview
        {
            Core = new() { Primary = "divine" },
            Lines =
            [
                new() { Id = "chaos", PrimaryValue = .1 },
                new() { Id = "exalted", PrimaryValue = .02 },
                new() { Id = "annul", PrimaryValue = .0501 },
                new() { Id = "chance", PrimaryValue = .0502 },
                new() { Id = "perfect-jewellers-orb", PrimaryValue = .4 },
                new() { Id = "fracturing-orb", PrimaryValue = 4 },
            ],
        });

        Assert.Equal(new[] { "Fracturing Orb", "Divine Orb", "Perfect Jeweller's Orb", "Chaos Orb", "Orb of Chance", "Orb of Annulment", "Orb of Alchemy" },
            prices.Select(row => row.Name));
        Assert.Equal("Fracturing", prices[0].Icon);
        Assert.Equal("40", prices[0].Value);
        Assert.Equal("PerfectJeweller", prices[2].Icon);
        Assert.Equal("4", prices[2].Value);
        Assert.Equal("5", prices[3].Value);
        Assert.Equal(CurrencyPrice.ExaltedIcon, prices[3].UnitIcon);
        Assert.Equal(prices[4].Value, prices[5].Value);
        Assert.Equal("Unavailable", prices[^1].Value);
    }

    [Fact]
    public void TrendPreservesPoeNinjaSamplesAndHighestVolumePair()
    {
        var prices = CurrencyPrice.FromOverview(new Poe2ExchangeOverview
        {
            Core = new() { Primary = "divine" },
            Lines =
            [
                new() { Id = "chaos", PrimaryValue = .1, MaxVolumeCurrency = "divine", SparkLine = History(25) },
                new() { Id = "exalted", PrimaryValue = .025 },
                new() { Id = "annul", PrimaryValue = .4617, MaxVolumeCurrency = "divine", SparkLine = History(26.05f) },
                new() { Id = "chance", PrimaryValue = .05, MaxVolumeCurrency = "chaos", SparkLine = History(10) },
                new() { Id = "fracturing-orb", PrimaryValue = 4, MaxVolumeCurrency = "divine", SparkLine = History(59.82f) },
                new() { Id = "alch", PrimaryValue = .01, MaxVolumeCurrency = "chaos", SparkLine = new() { Data = [0, 1, null, 3, 4, 5, 6] } },
            ],
        }).ToDictionary(row => row.Name);

        Assert.Equal(25, prices["Chaos Orb"].Trend.PercentChange);
        Assert.Null(prices["Divine Orb"].Trend);
        var annul = prices["Orb of Annulment"].Trend;
        Assert.Equal("Divine Orb", annul.QuoteName);
        Assert.Equal(26.05, annul.PercentChange, 2);
        Assert.Equal(new double[] { 1, 2, 4, 6, 8, 10, 26.05f }, annul.Samples);
        var chance = prices["Orb of Chance"];
        Assert.Equal(CurrencyPrice.ExaltedIcon, chance.UnitIcon);
        Assert.Equal("Chaos Orb", chance.Trend.QuoteName);
        Assert.Equal(10, chance.Trend.PercentChange);
        Assert.Equal("Divine Orb", prices["Fracturing Orb"].Trend.QuoteName);
        Assert.Equal(59.82, prices["Fracturing Orb"].Trend.PercentChange, 2);
        Assert.Null(prices["Orb of Alchemy"].Trend);
    }

    [Fact]
    public void MissingCurrentExchangeRatesLeaveThePriceUnavailable()
    {
        var market = new Poe2ExchangeOverview
        {
            Core = new() { Primary = "divine" },
            Lines = [new() { Id = "chance", PrimaryValue = .05, MaxVolumeCurrency = "exalted", SparkLine = History(10) }],
        };

        var prices = CurrencyPrice.FromOverview(market).ToDictionary(row => row.Name);
        Assert.Equal("Unavailable", prices["Orb of Chance"].Value);
        Assert.Null(prices["Orb of Chance"].UnitIcon);
        Assert.Equal("Exalted Orb", prices["Orb of Chance"].Trend.QuoteName);

        prices = CurrencyPrice.FromOverview(market with { Lines = [.. market.Lines, new() { Id = "chaos", PrimaryValue = .1 }] })
            .ToDictionary(row => row.Name);
        Assert.Equal("Unavailable", prices["Orb of Chance"].Value);
        Assert.Null(prices["Orb of Chance"].UnitIcon);
        Assert.Equal("Unavailable", prices["Chaos Orb"].Value);
        Assert.Null(prices["Chaos Orb"].UnitIcon);
    }

    private static SparkLine History(float change) => new() { Data = [1, 2, 4, 6, 8, 10, change], TotalChange = change };
}
