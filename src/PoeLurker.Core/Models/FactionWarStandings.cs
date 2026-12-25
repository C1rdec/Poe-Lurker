namespace PoeLurker.Core.Models;

public sealed record FactionWarStandings(int Ezomyte, int Maraketh, int Karui)
{
    public DateTimeOffset? WeaponReadyAt { get; init; }

    public string WeaponCastleFaction { get; init; }

    public string WeaponCastleAccount { get; init; }

    public IReadOnlyList<FactionWarCastle> Castles { get; init; } = Array.Empty<FactionWarCastle>();

    public DateTimeOffset? UpdatedAt { get; init; }

    public int Total => Ezomyte + Maraketh + Karui;
}
