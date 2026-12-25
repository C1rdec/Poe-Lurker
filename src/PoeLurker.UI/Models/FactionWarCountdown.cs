namespace PoeLurker.UI.Models;

internal static class FactionWarCountdown
{
    public static string Format(DateTimeOffset? readyAt, DateTimeOffset now)
    {
        if (readyAt - now is not { Ticks: > 0 } remaining)
        {
            return null;
        }

        var minutes = (long)remaining.TotalMinutes;
        var seconds = (long)Math.Ceiling(remaining.TotalSeconds);
        return remaining > TimeSpan.FromHours(1)
            ? $"{minutes / 60}h {minutes % 60:00}m"
            : $"{seconds / 60:00}:{seconds % 60:00}";
    }
}
