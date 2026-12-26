namespace PoeLurker.Core.Models;

public sealed record FactionWarStandings(int Ezomyte, int Maraketh, int Karui)
{
    public DateTimeOffset? WeaponReadyAt { get; init; }

    public string WeaponCastleFaction { get; init; }

    public string WeaponCastleAccount { get; init; }

    public IReadOnlyList<FactionWarCastle> Castles { get; init; } = Array.Empty<FactionWarCastle>();

    public DateTimeOffset? UpdatedAt { get; init; }

    public int Total => Ezomyte + Maraketh + Karui;

    public FactionWarStandings WithPreviousHolders(FactionWarStandings previous)
    {
        if (previous == null || previous.Castles.Count == 0)
        {
            return this;
        }

        if (UpdatedAt < previous.UpdatedAt)
        {
            return previous;
        }

        var previousCastles = previous.Castles.ToLookup(castle => (castle.Index, castle.X, castle.Y));
        var castles = Castles.Select(castle =>
        {
            var earlier = previousCastles[(castle.Index, castle.X, castle.Y)].FirstOrDefault();
            if (earlier == null || !castle.CapturedAt.HasValue)
            {
                return castle;
            }

            var sameFaction = string.Equals(castle.Faction, earlier.Faction, StringComparison.OrdinalIgnoreCase);
            var sameAccount = string.Equals(castle.Account, earlier.Account, StringComparison.OrdinalIgnoreCase);
            if (castle.CapturedAt == earlier.CapturedAt && sameFaction && sameAccount)
            {
                return castle with { PreviousFaction = earlier.PreviousFaction };
            }

            var accountChanged = !sameAccount && !string.IsNullOrWhiteSpace(castle.Account)
                && !string.IsNullOrWhiteSpace(earlier.Account);
            if (castle.CapturedAt > (previous.UpdatedAt ?? earlier.CapturedAt) && (!sameFaction || accountChanged))
            {
                return castle with { PreviousFaction = earlier.Faction };
            }

            return castle;
        }).ToArray();
        return this with { Castles = castles };
    }
}
