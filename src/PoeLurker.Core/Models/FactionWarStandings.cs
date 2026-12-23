namespace PoeLurker.Core.Models;

public sealed record FactionWarStandings(int Ezomyte, int Maraketh, int Karui)
{
    public int Total => Ezomyte + Maraketh + Karui;
}
