namespace PoeLurker.UI.ViewModels;

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Caliburn.Micro;
using PoeLurker.Core.Extensions;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Services;

public sealed class CurrencyPricesViewModel(Poe2NinjaService ninja) : Screen
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly CancellationTokenSource _lifetime = new();
    private string _leagueName;
    private string _marketUrl;
    private string _status = "Loading currency prices…";
    private bool _failed;
    private IReadOnlyList<CurrencyPriceRow> _rows = [];

    public string LeagueName => _leagueName;
    public bool HasMarketPage => _marketUrl != null;
    public string Status => _status;
    public bool Failed => _failed;
    public IReadOnlyList<CurrencyPriceRow> Rows => _rows;

    public async Task OpenMarketPage()
    {
        if (_marketUrl != null)
        {
            ProcessExtensions.OpenUrl(_marketUrl);
            await TryCloseAsync();
        }
    }

    public async Task RetryPrices()
    {
        Set(ref _failed, false, nameof(Failed));
        Set(ref _status, "Loading currency prices…", nameof(Status));
        var lifetime = _lifetime.Token;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        request.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            // poe.ninja lists the active challenge league first.
            var league = (await ninja.GetLeaguesAsync(request.Token)).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(league?.Id))
            {
                throw new InvalidOperationException("No PoE 2 economy league is available.");
            }

            lifetime.ThrowIfCancellationRequested();
            Set(ref _leagueName, league.Name ?? league.Id, nameof(LeagueName));
            var slug = Uri.EscapeDataString(league.Id.ToLowerInvariant().Replace(" ", ""));
            _marketUrl = $"https://poe.ninja/poe2/economy/{slug}/currency";
            NotifyOfPropertyChange(nameof(HasMarketPage));

            var market = await ninja.GetExchangeOverviewAsync(league.Id, cancellationToken: request.Token);
            lifetime.ThrowIfCancellationRequested();
            if (market.Core == null || market.Lines is not { Count: > 0 })
            {
                throw new InvalidOperationException("No PoE 2 currency prices are available.");
            }

            Set(ref _rows, CurrencyPrice.FromOverview(market).Select(price => new CurrencyPriceRow(price)).ToArray(), nameof(Rows));
            Set(ref _status, null, nameof(Status));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.Text.Json.JsonException
                                   or OperationCanceledException or InvalidOperationException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Logger.Warn(ex, "Could not load the PoE 2 currency prices.");
                Set(ref _status, "Could not load currency prices.", nameof(Status));
                Set(ref _failed, true, nameof(Failed));
            }
        }
    }

    protected override void OnViewLoaded(object view)
    {
        base.OnViewLoaded(view);
        _ = RetryPrices();
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }
}

public sealed class CurrencyPriceRow(CurrencyPrice price)
{
    public string Name => price.Name;
    public Uri Icon => GetIcon(price.Icon);
    public string Value => price.Value;
    public Uri UnitIcon => price.UnitIcon == null ? null : GetIcon(price.UnitIcon);
    public string UnitLabel => price.UnitIcon switch
    {
        CurrencyPrice.ChaosIcon => "Chaos",
        CurrencyPrice.ExaltedIcon => "Exalt",
        _ => null,
    };
    public string UnitName => price.UnitIcon switch
    {
        CurrencyPrice.ChaosIcon => "Chaos Orbs",
        CurrencyPrice.ExaltedIcon => "Exalted Orbs",
        _ => null,
    };
    public bool HasTrend => price.Trend != null;
    public string TrendTooltip => HasTrend ? $"Trend against {price.Trend.QuoteName}" : null;
    private double DisplayChange => Math.Round(price.Trend?.PercentChange ?? 0, MidpointRounding.AwayFromZero);
    public string Trend => HasTrend
        ? DisplayChange.ToString("+0'%';-0'%';0'%'", CultureInfo.InvariantCulture)
        : "Unavailable";
    public Brush TrendBrush => DisplayChange switch
    {
        > 0 => Brushes.LightGreen,
        < 0 => Brushes.LightSalmon,
        _ => Brushes.Wheat,
    };

    public Geometry Sparkline { get; } = CreateSparkline(price.Trend?.Samples);

    private static Uri GetIcon(string name) => new($"pack://application:,,,/Assets/Poe2/{name}.png");

    private static Geometry CreateSparkline(IReadOnlyList<double> history)
    {
        if (history is not { Count: >= 2 })
        {
            return null;
        }

        var min = history.Min();
        var max = history.Max();
        var step = 76d / (history.Count - 1);
        var points = history.Select((value, index) =>
            new Point(2 + step * index, max == min ? 11 : 20 - 18 * ((value - min) / (max - min)))).ToArray();

        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], isFilled: true, isClosed: false);
            var startTangent = GetTangent(points, 0);
            for (var index = 1; index < points.Length; index++)
            {
                var start = points[index - 1];
                var end = points[index];
                var endTangent = GetTangent(points, index);
                path.BezierTo(
                    new Point(start.X + step / 3, start.Y + startTangent / 3),
                    new Point(end.X - step / 3, end.Y - endTangent / 3),
                    end, isStroked: true, isSmoothJoin: true);
                startTangent = endTangent;
            }

            // WPF closes the fill implicitly. Leave the baseline edges unstroked.
            path.LineTo(new Point(points[^1].X, 22), isStroked: false, isSmoothJoin: false);
            path.LineTo(new Point(points[0].X, 22), isStroked: false, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static double GetTangent(Point[] points, int index)
    {
        var previous = Math.Max(0, index - 1);
        var next = Math.Min(index, points.Length - 2);
        var incoming = points[previous + 1].Y - points[previous].Y;
        var outgoing = points[next + 1].Y - points[next].Y;

        // Flatten at peaks and valleys and limit each tangent to prevent overshoot.
        return Math.Sign(incoming) == Math.Sign(outgoing)
            ? Math.CopySign(Math.Min(Math.Abs(incoming), Math.Abs(outgoing)), incoming)
            : 0;
    }
}
