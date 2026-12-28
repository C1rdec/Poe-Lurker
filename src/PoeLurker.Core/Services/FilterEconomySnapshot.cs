namespace PoeLurker.Core.Services;

using System.Text.Json;

public sealed record FilterEconomyItem(string Category, string Name, string BaseType, double DivineValue, int? ListingCount, string Variant = null);
public sealed record FilterEconomySnapshot(int SchemaVersion, string League, DateTimeOffset UpdatedAtUtc,
    Dictionary<string, double> DivineRates, string[] CoveredCategories, FilterEconomyItem[] Items)
{
    public double? ChaosEquivalent { get; init; }

    public static FilterEconomySnapshot Parse(string json)
    {
        var snapshot = JsonSerializer.Deserialize<FilterEconomySnapshot>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (snapshot is null || snapshot.SchemaVersion is not (0 or 2) || string.IsNullOrWhiteSpace(snapshot.League)
            || snapshot.UpdatedAtUtc == default || snapshot.Items == null || snapshot.Items.Length == 0
            || snapshot.DivineRates == null || !snapshot.DivineRates.TryGetValue("exalted", out var rate)
            || !double.IsFinite(rate) || rate <= 0)
        {
            throw new JsonException("Invalid filter economy snapshot.");
        }

        if (snapshot.SchemaVersion == 0)
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("minimumDivinesExclusive", out _))
            {
                throw new JsonException("Unrecognized legacy filter economy snapshot.");
            }

            // Legacy exchange rows used name in place of baseType and contained only high-value entries.
            var items = snapshot.Items.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Category)
                    && double.IsFinite(item.DivineValue) && item.DivineValue >= 10)
                .Select(item => !item.Category.StartsWith("Unique", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(item.BaseType)
                    ? item with { BaseType = item.Name } : item)
                .Where(item => !string.IsNullOrWhiteSpace(item.BaseType))
                .ToArray();
            if (items.Length == 0)
            {
                throw new JsonException("Legacy filter economy snapshot contains no valid prices.");
            }

            return snapshot with
            {
                Items = items,
                CoveredCategories = items.Select(item => item.Category).Distinct(StringComparer.Ordinal).ToArray(),
            };
        }

        if (snapshot.CoveredCategories == null || snapshot.CoveredCategories.Length == 0
            || snapshot.CoveredCategories.Any(string.IsNullOrWhiteSpace))
        {
            throw new JsonException("Incomplete filter economy snapshot.");
        }

        if (!snapshot.Items.Any(item => item != null
                && snapshot.CoveredCategories.Contains(item.Category)
                && !string.IsNullOrWhiteSpace(item.BaseType)
                && double.IsFinite(item.DivineValue)
                && item.DivineValue > 0))
        {
            throw new JsonException("Filter economy snapshot contains no valid prices.");
        }

        return snapshot;
    }

    public bool IsUsable(string league, DateTimeOffset now) => SchemaVersion is 0 or 2
        && !string.IsNullOrWhiteSpace(league)
        && string.Equals(League, league, StringComparison.OrdinalIgnoreCase)
        && now >= UpdatedAtUtc && now - UpdatedAtUtc <= TimeSpan.FromHours(24)
        && Items != null && CoveredCategories != null && DivineRates != null
        && DivineRates.TryGetValue("exalted", out var rate) && double.IsFinite(rate) && rate > 0;
}
