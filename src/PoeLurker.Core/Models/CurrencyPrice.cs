namespace PoeLurker.Core.Models;

using System.Globalization;
using PoeLurker.Patreon.Models.Ninja;

public sealed record CurrencyPriceTrend(string QuoteName, IReadOnlyList<double> Samples, double PercentChange);

public sealed record CurrencyPrice(string Name, string Icon, string Value, string UnitIcon, CurrencyPriceTrend Trend)
{
    public const string DivineIcon = "Divine";
    public const string ChaosIcon = "Chaos";
    public const string ExaltedIcon = "Exalted";

    private const string Chaos = "chaos";
    private const string Exalted = "exalted";

    private static readonly (string Id, string Name, string Icon)[] Currencies =
    [
        ("divine", "Divine Orb", DivineIcon),
        (Chaos, "Chaos Orb", ChaosIcon),
        ("annul", "Orb of Annulment", "Annulment"),
        ("perfect-jewellers-orb", "Perfect Jeweller's Orb", "PerfectJeweller"),
        ("chance", "Orb of Chance", "Chance"),
        ("fracturing-orb", "Fracturing Orb", "Fracturing"),
        ("alch", "Orb of Alchemy", "Alchemy"),
    ];

    public static IReadOnlyList<CurrencyPrice> FromOverview(Poe2ExchangeOverview overview)
    {
        var lines = (overview.Lines ?? []).ToLookup(line => line.Id);
        var chaosValue = GetPrimaryValue(Chaos);
        var exaltedValue = GetPrimaryValue(Exalted);
        return Currencies.Select(currency =>
        {
            var id = overview.Items?.FirstOrDefault(item => item.Name == currency.Name)?.Id ?? currency.Id;
            var primaryValue = GetPrimaryValue(id);
            // Chaos has an exact price in its own unit, even without other exchange rates.
            var chaosPrice = id == Chaos ? 1 : primaryValue / chaosValue;
            var useChaos = id != Chaos && chaosPrice >= 1;
            var value = useChaos ? chaosPrice : primaryValue / exaltedValue;
            var available = IsPositive(chaosPrice) && IsPositive(value);
            var row = new CurrencyPrice(currency.Name, currency.Icon,
                available ? FormatValue(value) : "Unavailable",
                available ? useChaos ? ChaosIcon : ExaltedIcon : null,
                GetTrend(lines[id].FirstOrDefault(), overview.Items));
            return (SortValue: available ? chaosPrice : 0, Row: row);
        }).OrderByDescending(entry => entry.SortValue).Select(entry => entry.Row).ToArray();

        double GetPrimaryValue(string id)
        {
            if (overview.Core?.Primary == id)
            {
                return 1;
            }

            if (overview.Core?.Rates?.TryGetValue(id, out var rate) == true && IsPositive(rate))
            {
                return 1 / rate;
            }

            return lines[id].FirstOrDefault()?.PrimaryValue ?? double.NaN;
        }
    }

    private static string FormatValue(double value)
    {
        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        return rounded == 0 ? "<0.1" : rounded.ToString("0.#", CultureInfo.InvariantCulture);
    }

    private static CurrencyPriceTrend GetTrend(Poe2ExchangeLine line, IReadOnlyList<Poe2ExchangeItem> items)
    {
        if (string.IsNullOrWhiteSpace(line?.MaxVolumeCurrency) || line.SparkLine is not { } sparkline ||
            !float.IsFinite(sparkline.TotalChange) || sparkline.Data?.ToArray() is not { Length: 7 } samples ||
            samples.Any(sample => sample is not { } value || !float.IsFinite(value) || value < -100))
        {
            return null;
        }

        var quote = line.MaxVolumeCurrency;
        var quoteName = items?.FirstOrDefault(item => item.Id == quote)?.Name
            ?? Currencies.FirstOrDefault(currency => currency.Id == quote).Name
            ?? (quote == Exalted ? "Exalted Orb" : quote);
        return new CurrencyPriceTrend(quoteName, samples.Select(sample => (double)sample.Value).ToArray(), sparkline.TotalChange);
    }

    private static bool IsPositive(double value) => double.IsFinite(value) && value > 0;
}
