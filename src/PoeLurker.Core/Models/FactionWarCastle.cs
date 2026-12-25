namespace PoeLurker.Core.Models;

public sealed record FactionWarCastle(
    int Index, int X, int Y, string Faction, string Account, IReadOnlyList<int> AdjacentCastleIndices, bool HasWeapon);
