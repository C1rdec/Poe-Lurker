namespace PoeLurker.UI.ViewModels;

using System.Globalization;
using System.Windows.Threading;
using Caliburn.Micro;
using PoeLurker.Core.Models;
using PoeLurker.UI.Models;

public sealed class FactionWarMapViewModel : Screen
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TimeProvider _clock;
    private FactionWarStandings _standings;
    private string _weaponCountdown;

    public FactionWarMapViewModel(FactionWarStandings standings, TimeProvider clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _timer.Tick += (_, _) => UpdateCountdown();
        UpdateStandings(standings);
    }

    public FactionWarStandings Standings => _standings;

    public IReadOnlyList<FactionWarCastle> RecentCaptures { get; private set; } = [];

    public string WeaponCountdown => _weaponCountdown;

    public string SnapshotLabel => Standings?.UpdatedAt is { } time
        ? string.Create(CultureInfo.InvariantCulture, $"{Standings.Castles.Count} castles mapped  ·  {time.UtcDateTime:MMM d, HH:mm} UTC snapshot")
        : $"{Standings?.Castles.Count ?? 0} castles mapped";

    internal void UpdateStandings(FactionWarStandings standings)
    {
        if (Set(ref _standings, standings, nameof(Standings)))
        {
            RecentCaptures = standings?.Castles
                .Where(castle => castle.CapturedAt.HasValue)
                .OrderByDescending(castle => castle.CapturedAt)
                .ThenBy(castle => castle.Index)
                .Take(15)
                .ToArray() ?? [];
            NotifyOfPropertyChange(nameof(RecentCaptures));
            NotifyOfPropertyChange(nameof(SnapshotLabel));
            UpdateCountdown();
        }
    }

    protected override Task OnActivatedAsync(CancellationToken cancellationToken)
    {
        UpdateCountdown();
        _timer.Start();
        return base.OnActivatedAsync(cancellationToken);
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        _timer.Stop();
        return base.OnDeactivateAsync(close, cancellationToken);
    }

    private void UpdateCountdown() =>
        Set(ref _weaponCountdown, FactionWarCountdown.Format(Standings?.WeaponReadyAt, _clock.GetUtcNow()), nameof(WeaponCountdown));
}
