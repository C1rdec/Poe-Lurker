namespace PoeLurker.UI.Controls;

using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PoeLurker.Core.Models;

public sealed class FactionWarMap : FrameworkElement
{
    private const double MapWidth = 1760;
    private const double MapHeight = 808;
    private const double DestroyedBadgeFontSize = 16;
    private static readonly Typeface ClockFont = new(new FontFamily("Consolas"),
        FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Brush QuietText = CreateBrush(Color.FromRgb(176, 161, 139));
    private static readonly Brush CastleFill = CreateBrush(Color.FromRgb(28, 27, 23));
    private static readonly Brush BadgeFill = CreateBrush(Color.FromRgb(24, 23, 20));
    private static readonly Brush BadgeText = CreateBrush(Color.FromRgb(232, 220, 196));
    private static readonly Pen GridPen = new(CreateBrush(Color.FromArgb(36, 132, 120, 94)), 1);
    private static readonly Pen RoutePen = new(CreateBrush(Color.FromArgb(56, 163, 150, 122)), 1.1);
    private static readonly Pen BadgeBorder = new(CreateBrush(Color.FromRgb(87, 74, 57)), .9);
    private static readonly Brush DestroyedGlow = new RadialGradientBrush(Color.FromArgb(125, 255, 89, 48), Colors.Transparent);
    private static readonly Lazy<Cursor> GrabbingCursor = new(() =>
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/PoeLurker;component/Assets/MapGrabbing.cur"));
        using var stream = resource.Stream;
        return new Cursor(stream, scaleWithDpi: true);
    });

    public static readonly DependencyProperty StandingsProperty = DependencyProperty.Register(
        nameof(Standings), typeof(FactionWarStandings), typeof(FactionWarMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnStandingsChanged));

    public static readonly DependencyProperty WeaponCountdownProperty = DependencyProperty.Register(
        nameof(WeaponCountdown), typeof(string), typeof(FactionWarMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CaptureHighlightIndexProperty = DependencyProperty.Register(
        nameof(CaptureHighlightIndex), typeof(int?), typeof(FactionWarMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Dictionary<int, CastlePosition> _positions = new();
    private readonly DispatcherTimer _ownerHoverTimer = new(DispatcherPriority.Input)
    {
        Interval = TimeSpan.FromMilliseconds(100),
    };
    private CastlePosition _weapon;
    private HashSet<int> _neighbors = new();
    private Rect _weaponCallout;
    private Rect _grid;
    private (int MinX, int MaxX, int MinY, int MaxY, double Step) _extent;
    private int? _hoveredCastle;
    private int? _hoverCardCastle;
    private Point _hoverPoint;
    private Vector _pan;
    private Point? _pressPoint;
    private int? _pressedCastle;
    private Point? _lastDragPoint;
    private Vector _ownerCardOffset;

    public FactionWarMap()
    {
        _ownerHoverTimer.Tick += ShowHoveredOwner;
        Unloaded += (_, _) => SetHoveredCastle(null);
    }

    public FactionWarStandings Standings
    {
        get => (FactionWarStandings)GetValue(StandingsProperty);
        set => SetValue(StandingsProperty, value);
    }

    public string WeaponCountdown
    {
        get => (string)GetValue(WeaponCountdownProperty);
        set => SetValue(WeaponCountdownProperty, value);
    }

    public int? CaptureHighlightIndex
    {
        get => (int?)GetValue(CaptureHighlightIndexProperty);
        set => SetValue(CaptureHighlightIndexProperty, value);
    }

    public double Zoom { get; private set; } = 1;

    public int? PinnedCastleIndex { get; private set; }

    public int? OwnerCardCastleIndex => PinnedCastleIndex ?? _hoverCardCastle;

    private double FitScale => Math.Min(ActualWidth / MapWidth, ActualHeight / MapHeight);

    private static void OnStandingsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((FactionWarMap)sender).PlaceCastles(((FactionWarStandings)args.NewValue)?.Castles ?? Array.Empty<FactionWarCastle>());

    private Matrix GetMapTransform()
    {
        var fit = FitScale;
        return new Matrix(fit * Zoom, 0, 0, fit * Zoom,
            (ActualWidth - MapWidth * fit) / 2 + _pan.X * fit,
            (ActualHeight - MapHeight * fit) / 2 + _pan.Y * fit);
    }

    private void PlaceCastles(IReadOnlyList<FactionWarCastle> castles)
    {
        _positions.Clear();
        _weapon = null;
        _neighbors.Clear();
        if (castles.Count == 0)
        {
            PinnedCastleIndex = null;
            SetHoveredCastle(null);
            return;
        }

        var minX = castles.Min(castle => castle.X);
        var maxX = castles.Max(castle => castle.X);
        var minY = castles.Min(castle => castle.Y);
        var maxY = castles.Max(castle => castle.Y);
        var columns = (double)maxX - minX;
        var rows = (double)maxY - minY;
        var step = Math.Min(1440 / Math.Max(columns, 1), 705 / Math.Max(rows, 1));
        _extent = (minX, maxX, minY, maxY, step);
        var left = (MapWidth - columns * step) / 2 - 12;
        var top = (MapHeight - rows * step) / 2 - 6;
        _grid = new Rect(left - 30, top - 27, columns * step + 60, rows * step + 54);
        foreach (var castle in castles)
        {
            var point = new Point(left + (castle.X - (double)minX) * step, top + (maxY - (double)castle.Y) * step);
            _positions.TryAdd(castle.Index, new CastlePosition(castle, point));
        }
        _weapon = _positions.Values.FirstOrDefault(position => position.Castle.HasWeapon);
        _neighbors = _weapon?.Castle.AdjacentCastleIndices.ToHashSet() ?? new();
        _weaponCallout = _weapon == null ? Rect.Empty : PlaceCallout(_weapon.Point);
        PlaceBadges();
        if (PinnedCastleIndex is int pinned && !_positions.ContainsKey(pinned))
        {
            PinnedCastleIndex = null;
            if (_hoveredCastle.HasValue)
            {
                _ownerHoverTimer.Start();
            }
        }
        if (_hoveredCastle.HasValue)
        {
            SetHoveredCastle(HitCastle(_hoverPoint), _hoverPoint);
        }
    }

    private double MarkerRadius(CastlePosition position) =>
        position.Castle.IsDestroyed ? 18 : position == _weapon ? 28 : _neighbors.Contains(position.Castle.Index) ? 12 : 10;

    private void PlaceBadges()
    {
        var markerBounds = _positions.Values.ToDictionary(position => position.Castle.Index, position =>
        {
            var radius = MarkerRadius(position);
            return new Rect(position.Point.X - radius, position.Point.Y - radius, 2 * radius, 2 * radius);
        });
        var placed = new List<Rect>(_positions.Count);
        foreach (var position in _positions.Values.OrderByDescending(position => position.Castle.IsDestroyed)
            .ThenByDescending(position => position == _weapon).ThenBy(position => position.Castle.Index))
        {
            var index = position.Castle.Index;
            var radius = MarkerRadius(position);
            var center = position.Point;
            var width = position.Castle.IsDestroyed
                ? Math.Ceiling(Text(position.BadgeLabel, DestroyedBadgeFontSize, BadgeText).Width) + 12
                : Math.Max(22, 7 + position.BadgeLabel.Length * 8);
            var height = position.Castle.IsDestroyed ? 22 : 18;
            var left = center.X - radius * .65 - width;
            var right = center.X + radius * .65;
            var above = center.Y - radius - 9;
            var below = center.Y + radius - 3;
            var candidates = new[]
            {
                new Rect(right, above, width, height),
                new Rect(right, below, width, height),
                new Rect(left, above, width, height),
                new Rect(left, below, width, height),
                new Rect(center.X - width / 2.0, below + 6, width, height),
                new Rect(center.X - width / 2.0, above - 12, width, height),
            };
            position.Badge = candidates.MinBy(candidate =>
                8 * markerBounds.Count(marker => marker.Key != index && marker.Value.IntersectsWith(candidate))
                + 6 * placed.Count(badge => badge.IntersectsWith(candidate))
                + (_weaponCallout.IntersectsWith(candidate) ? 12 : 0));
            placed.Add(position.Badge);
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        if (_positions.Count == 0)
        {
            var message = Text("Castle positions are unavailable in this snapshot.", 18, QuietText);
            drawing.DrawText(message, new Point((ActualWidth - message.Width) / 2, (ActualHeight - message.Height) / 2));
            return;
        }

        var mapTransform = GetMapTransform();
        drawing.PushTransform(new MatrixTransform(mapTransform));
        DrawGrid(drawing);
        var icon = (Geometry)FindResource("CastleIcon");
        var weaponBrush = _weapon == null ? null : FactionBrush(_weapon.Castle.Faction);
        DrawRoutes(drawing, weaponBrush);
        foreach (var position in _positions.Values)
        {
            if (position != _weapon && !position.Castle.IsDestroyed)
            {
                DrawCastle(drawing, icon, position);
            }
        }
        if (_weapon != null)
        {
            DrawWeapon(drawing, icon, weaponBrush);
        }
        foreach (var position in _positions.Values)
        {
            if (!position.Castle.IsDestroyed)
            {
                DrawBadge(drawing, position);
            }
        }
        foreach (var position in _positions.Values.Where(position => position.Castle.IsDestroyed))
        {
            DrawDestroyedCastle(drawing, position);
            DrawBadge(drawing, position);
        }
        drawing.Pop();
        if (CaptureHighlightIndex is int captureIndex && _positions.TryGetValue(captureIndex, out var capture))
        {
            var radius = Math.Max(10, MarkerRadius(capture) * mapTransform.M11 + 4);
            drawing.DrawEllipse(null, new Pen(CastleHighlight(capture.Castle), 2),
                mapTransform.Transform(capture.Point), radius, radius);
        }
        if (OwnerCardCastleIndex is int index && _positions.TryGetValue(index, out var selection))
        {
            var weaponCard = _weaponCallout.IsEmpty ? Rect.Empty : new Rect(
                mapTransform.Transform(_weaponCallout.TopLeft), mapTransform.Transform(_weaponCallout.BottomRight));
            DrawOwnerCard(drawing, selection.Castle, mapTransform.Transform(selection.Point + _ownerCardOffset), weaponCard);
        }
    }

    private void DrawOwnerCard(DrawingContext drawing, FactionWarCastle castle, Point anchor, Rect weaponCard)
    {
        if (!new Rect(RenderSize).Contains(anchor))
        {
            return;
        }

        const double margin = 5;
        const double padding = 12;
        const double gap = 13;
        var usableWidth = ActualWidth - 2 * margin;
        if (usableWidth < 112)
        {
            return;
        }

        var accountName = string.IsNullOrWhiteSpace(castle.Account) ? "—" : castle.Account.Split('#', 2)[0];
        var label = Text(castle.IsDestroyed ? $"Castle #{castle.Index}" : "Held by", 14, QuietText);
        var owner = Text(castle.IsDestroyed ? "Destroyed" : accountName, 24, CastleHighlight(castle));
        var width = Math.Clamp(Math.Ceiling(owner.Width) + padding * 2, 112, Math.Min(270, usableWidth));
        owner.MaxTextWidth = width - padding * 2;
        owner.MaxLineCount = 1;
        owner.Trimming = TextTrimming.CharacterEllipsis;
        var height = Math.Ceiling(label.Height + owner.Height) + padding * 2;
        if (height > ActualHeight - 2 * margin)
        {
            return;
        }

        var right = anchor.X + gap;
        var left = anchor.X - gap - width;
        var below = anchor.Y + gap;
        var above = anchor.Y - gap - height;
        var viewport = new Rect(margin, margin, usableWidth, ActualHeight - 2 * margin);
        var candidates = new[]
        {
            new Rect(right, below, width, height),
            new Rect(left, below, width, height),
            new Rect(right, above, width, height),
            new Rect(left, above, width, height),
        };
        var card = candidates.FirstOrDefault(candidate => viewport.Contains(candidate) && !candidate.IntersectsWith(weaponCard), Rect.Empty);
        if (card.IsEmpty)
        {
            card = new Rect(
                Math.Clamp(right, viewport.Left, viewport.Right - width),
                Math.Clamp(below, viewport.Top, viewport.Bottom - height),
                width, height);
        }
        var background = (Brush)FindResource("BuildOverlay.Brushes.Popup");
        var border = castle.IsDestroyed ? (Brush)FindResource("DestroyedCastleBorder")
            : castle.Index == PinnedCastleIndex ? FactionBrush(castle.Faction)
            : (Brush)FindResource("BuildOverlay.Brushes.ControlBorder");
        drawing.DrawRoundedRectangle(background, new Pen(border, 1), card, 4, 4);
        var origin = card.TopLeft + new Vector(padding, padding);
        drawing.DrawText(label, origin);
        drawing.DrawText(owner, origin + new Vector(0, label.Height));
    }

    private void DrawGrid(DrawingContext drawing)
    {
        var sample = _positions.Values.First();
        var (minX, maxX, minY, maxY, step) = _extent;
        var horizontalTick = Math.Max(5, Math.Ceiling(((double)maxX - minX) / 45) * 5);
        var verticalTick = Math.Max(5, Math.Ceiling(((double)maxY - minY) / 25) * 5);
        for (var i = Math.Ceiling(minX / horizontalTick) * horizontalTick; i <= maxX; i += horizontalTick)
        {
            var x = sample.Point.X + (i - sample.Castle.X) * step;
            drawing.DrawLine(GridPen, new Point(x, _grid.Top), new Point(x, _grid.Bottom));
            drawing.DrawText(Text($"{i:0}", 13, QuietText, TextAlignment.Center), new Point(x, _grid.Bottom + 5));
        }
        for (var i = Math.Ceiling(minY / verticalTick) * verticalTick; i <= maxY; i += verticalTick)
        {
            var y = sample.Point.Y - (i - sample.Castle.Y) * step;
            drawing.DrawLine(GridPen, new Point(_grid.Left, y), new Point(_grid.Right, y));
            drawing.DrawText(Text($"{i:0}", 13, QuietText, TextAlignment.Right), new Point(_grid.Left - 12, y - 8));
        }
    }

    private void DrawRoutes(DrawingContext drawing, Brush weaponBrush)
    {
        var drawn = new HashSet<(int, int)>();
        foreach (var position in _positions.Values)
        {
            var index = position.Castle.Index;
            foreach (var next in position.Castle.AdjacentCastleIndices)
            {
                if (_positions.TryGetValue(next, out var neighbor) && position != _weapon && neighbor != _weapon
                    && drawn.Add((Math.Min(index, next), Math.Max(index, next))))
                {
                    drawing.DrawLine(RoutePen, position.Point, neighbor.Point);
                }
            }
        }
        if (_weapon != null)
        {
            drawing.PushOpacity(.55);
            var pen = new Pen(weaponBrush, 1.5);
            foreach (var index in _neighbors)
            {
                if (_positions.TryGetValue(index, out var neighbor))
                {
                    drawing.DrawLine(pen, _weapon.Point, neighbor.Point);
                }
            }
            drawing.Pop();
        }
    }

    private void DrawCastle(DrawingContext drawing, Geometry icon, CastlePosition position)
    {
        var neighbor = _neighbors.Contains(position.Castle.Index);
        var emphasized = IsEmphasized(position);
        var brush = FactionBrush(position.Castle.Faction);
        var radius = MarkerRadius(position);
        if (emphasized)
        {
            DrawMarkerHighlight(drawing, position);
        }
        drawing.PushOpacity(emphasized || neighbor ? 1 : .88);
        drawing.DrawEllipse(CastleFill, new Pen(brush, .8), position.Point, radius, radius);
        DrawIcon(drawing, icon, emphasized ? FactionHighlight(position.Castle.Faction) : brush, position.Point, neighbor ? 16 : 13);
        drawing.Pop();
    }

    private bool IsEmphasized(CastlePosition position) =>
        position.Castle.Index == _hoveredCastle || position.Castle.Index == PinnedCastleIndex
        || position.Castle.Index == CaptureHighlightIndex;

    private void DrawDestroyedCastle(DrawingContext drawing, CastlePosition position)
    {
        var center = position.Point;
        var radius = MarkerRadius(position);
        var border = (Brush)FindResource("DestroyedCastleBorder");
        var fill = (Brush)FindResource("DestroyedCastleFill");
        drawing.DrawEllipse(DestroyedGlow, null, center, radius * 2.8, radius * 2.8);
        drawing.DrawEllipse(null, new Pen(border, 1), center, radius + 5, radius + 5);
        drawing.DrawEllipse(fill, new Pen(border, 2.5), center, radius, radius);
        var cross = new Pen(CastleHighlight(position.Castle), 3.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        drawing.DrawLine(cross, center + new Vector(-7, -7), center + new Vector(7, 7));
        drawing.DrawLine(cross, center + new Vector(-7, 7), center + new Vector(7, -7));
        if (IsEmphasized(position))
        {
            drawing.DrawEllipse(null, new Pen(CastleHighlight(position.Castle), 1.5), center, radius + 9, radius + 9);
        }
    }

    private void DrawMarkerHighlight(DrawingContext drawing, CastlePosition position)
    {
        var radius = MarkerRadius(position) + 3;
        var accent = FactionHighlight(position.Castle.Faction);
        drawing.PushOpacity(.48);
        drawing.DrawEllipse(null, new Pen(accent, 1.5), position.Point, radius, radius);
        drawing.Pop();
    }

    private void DrawBadge(DrawingContext drawing, CastlePosition position)
    {
        var destroyed = position.Castle.IsDestroyed;
        var emphasized = IsEmphasized(position) || position == _weapon;
        var foreground = destroyed || emphasized ? CastleHighlight(position.Castle) : BadgeText;
        var outline = destroyed ? new Pen((Brush)FindResource("DestroyedCastleBorder"), 1.5)
            : emphasized ? new Pen(FactionBrush(position.Castle.Faction), 1) : BadgeBorder;
        var fill = destroyed ? (Brush)FindResource("DestroyedCastleFill") : BadgeFill;
        var bounds = position.Badge;
        var text = Text(position.BadgeLabel, destroyed ? DestroyedBadgeFontSize : 14, foreground, TextAlignment.Center);
        drawing.DrawRoundedRectangle(fill, outline, bounds, 3, 3);
        drawing.DrawText(text, new Point(bounds.Left + bounds.Width / 2, bounds.Top + (bounds.Height - text.Height) / 2));
    }

    private void DrawWeapon(DrawingContext drawing, Geometry icon, Brush brush)
    {
        var center = _weapon.Point;
        var castle = _weapon.Castle;
        var accent = FactionHighlight(castle.Faction);
        var glowColor = ((SolidColorBrush)brush).Color;
        var glow = new RadialGradientBrush(Color.FromArgb(64, glowColor.R, glowColor.G, glowColor.B), Colors.Transparent);
        drawing.DrawEllipse(glow, null, center, 84, 84);
        drawing.DrawEllipse(null, new Pen(brush, .9), center, 27, 27);
        drawing.DrawEllipse(CreateBrush(Color.FromRgb(26, 35, 25)), new Pen(accent, 2), center, 22, 22);
        DrawIcon(drawing, icon, accent, center, 27);
        if (IsEmphasized(_weapon))
        {
            DrawMarkerHighlight(drawing, _weapon);
        }

        var card = _weaponCallout;
        var edge = new Point(card.Left > center.X ? card.Left : card.Right, card.Top + card.Height / 2);
        var direction = Math.Sign(edge.X - center.X);
        var bend = center + new Vector(direction * 40, 28);
        var leader = new Pen(brush, 1.2);
        drawing.DrawLine(leader, center + new Vector(direction * 20, 12), bend);
        drawing.DrawLine(leader, bend, new Point(edge.X, bend.Y));
        drawing.DrawLine(leader, new Point(edge.X, bend.Y), edge);
        drawing.DrawRoundedRectangle(CreateBrush(Color.FromRgb(25, 34, 24)), leader, card, 5, 5);
        var inner = card;
        inner.Inflate(-5, -5);
        drawing.DrawRoundedRectangle(null, GridPen, inner, 3, 3);
        drawing.DrawText(Text("Weapon Castle", 33, accent), card.TopLeft + new Vector(18, 8));
        var holder = string.IsNullOrWhiteSpace(castle.Account) ? "" : $" · {castle.Account.Split('#', 2)[0]}";
        var owner = Text($"#{castle.Index} · {castle.Faction}{holder}", 16, accent);
        owner.MaxTextWidth = card.Width - 36;
        owner.Trimming = TextTrimming.CharacterEllipsis;
        drawing.DrawText(owner, card.TopLeft + new Vector(18, 47));
        drawing.DrawLine(GridPen, card.TopLeft + new Vector(18, 74), card.TopRight + new Vector(-18, 74));
        var status = WeaponCountdown == null ? $"Atlas block ({castle.X}, {castle.Y})" : "Weapon ready in";
        drawing.DrawText(Text(status, 16, QuietText), card.TopLeft + new Vector(18, 87));
        if (WeaponCountdown != null)
        {
            drawing.DrawText(Text(WeaponCountdown, 18, accent, TextAlignment.Right, ClockFont),
                card.TopRight + new Vector(-18, 87));
        }
    }

    private Rect PlaceCallout(Point center)
    {
        const int width = 267;
        const int height = 123;
        var candidates = new[]
        {
            new Rect(center.X + 135, center.Y - 36, width, height),
            new Rect(center.X - 58 - width, center.Y - 36, width, height),
            new Rect(center.X + 56, center.Y - 118, width, height),
            new Rect(center.X - 56 - width, center.Y - 118, width, height),
        };
        return candidates.Select(rect => new Rect(
                Math.Clamp(rect.X, 12, MapWidth - width - 12),
                Math.Clamp(rect.Y, 12, MapHeight - height - 32), width, height))
            .MinBy(rect => _positions.Values.Count(position => rect.Contains(position.Point))
                + (rect.Contains(center) ? _positions.Count : 0));
    }

    private static void DrawIcon(DrawingContext drawing, Geometry icon, Brush brush, Point center, double size)
    {
        var scale = size / 20;
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale, center.X - size / 2, center.Y - size * .475));
        drawing.DrawGeometry(brush, null, icon);
        drawing.Pop();
    }

    private Brush FactionBrush(string faction) => (Brush)FindResource($"{faction}Brush");

    private Brush FactionHighlight(string faction) => (Brush)FindResource($"{faction}Highlight");

    private Brush CastleHighlight(FactionWarCastle castle) =>
        castle.IsDestroyed ? (Brush)FindResource("DestroyedCastleText") : FactionHighlight(castle.Faction);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_positions.Count == 0 || FitScale <= 0)
        {
            return;
        }

        e.Handled = true;
        var zoom = Math.Clamp(Zoom + e.Delta / 480.0, 1, 2);
        if (zoom != Zoom)
        {
            var mapPoint = ToMapPoint(e.GetPosition(this));
            // Keep the map point under the cursor at the same viewport position.
            _pan += (Vector)mapPoint * (Zoom - zoom);
            Zoom = zoom;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_positions.Count > 0 && CaptureMouse())
        {
            _pressPoint = e.GetPosition(this);
            _pressedCastle = HitCastle(_pressPoint.Value)?.Index;
            SetHoveredCastle(null);
            e.Handled = true;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            var cursor = e.GetPosition(this);
            var castle = new Rect(RenderSize).Contains(cursor)
                ? HitCastle(cursor, _lastDragPoint == null ? _pressedCastle : null)
                : null;
            var clickedCastle = castle != null && castle.Index == _pressedCastle
                && _lastDragPoint == null && _pressPoint is { } press && !IsDrag(cursor - press);
            ReleaseMouseCapture();
            SetHoveredCastle(castle, cursor);
            if (clickedCastle)
            {
                TogglePinnedCastle(castle, cursor);
            }
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _pressPoint = null;
        _pressedCastle = null;
        _lastDragPoint = null;
        Mouse.UpdateCursor();
    }

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        base.OnQueryCursor(e);
        if (_lastDragPoint.HasValue)
        {
            e.Cursor = GrabbingCursor.Value;
            e.Handled = true;
        }
        else if (_hoveredCastle.HasValue)
        {
            e.Cursor = Cursors.Hand;
            e.Handled = true;
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (_pressPoint == null)
        {
            var cursor = e.GetPosition(this);
            SetHoveredCastle(HitCastle(cursor), cursor);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHoveredCastle(null);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var fit = FitScale;
        if (fit <= 0)
        {
            return;
        }

        var cursor = e.GetPosition(this);
        if (_pressPoint is { } press)
        {
            var movement = cursor - (_lastDragPoint ?? press);
            if (_lastDragPoint == null && !IsDrag(movement))
            {
                return;
            }

            var started = _lastDragPoint == null;
            _pan += movement / fit;
            _lastDragPoint = cursor;
            if (started)
            {
                Mouse.UpdateCursor();
            }
            InvalidateVisual();
            return;
        }

        SetHoveredCastle(HitCastle(cursor), cursor);
    }

    private static bool IsDrag(Vector movement) =>
        Math.Abs(movement.X) >= SystemParameters.MinimumHorizontalDragDistance
        || Math.Abs(movement.Y) >= SystemParameters.MinimumVerticalDragDistance;

    private FactionWarCastle HitCastle(Point cursor, int? preferredCastle = null)
    {
        if (FitScale <= 0)
        {
            return null;
        }

        var point = ToMapPoint(cursor);
        if ((preferredCastle ?? _hoveredCastle) is int index && _positions.TryGetValue(index, out var current)
            && (current.Badge.Contains(point) || (current.Point - point).Length <= MarkerRadius(current) + 2))
        {
            return current.Castle;
        }

        var marker = _positions.Values
            .Where(position => (position.Point - point).Length <= MarkerRadius(position) + 2)
            .MinBy(position => (position.Point - point).LengthSquared);
        return (marker ?? _positions.Values.FirstOrDefault(position => position.Badge.Contains(point)))?.Castle;
    }

    private Point ToMapPoint(Point cursor)
    {
        var inverse = GetMapTransform();
        inverse.Invert();
        return inverse.Transform(cursor);
    }

    private void SetHoveredCastle(FactionWarCastle castle, Point cursor = default)
    {
        _hoverPoint = cursor;
        if (castle?.Index == _hoveredCastle)
        {
            return;
        }

        _ownerHoverTimer.Stop();
        _hoveredCastle = castle?.Index;
        _hoverCardCastle = null;
        if (castle != null && !PinnedCastleIndex.HasValue)
        {
            _ownerHoverTimer.Start();
        }
        InvalidateVisual();
        Mouse.UpdateCursor();
    }

    private void ShowHoveredOwner(object sender, EventArgs e)
    {
        _ownerHoverTimer.Stop();
        if (!PinnedCastleIndex.HasValue && _hoveredCastle is int index
            && _positions.TryGetValue(index, out var position) && FitScale > 0)
        {
            _ownerCardOffset = ToMapPoint(_hoverPoint) - position.Point;
            _hoverCardCastle = index;
            InvalidateVisual();
        }
    }

    private void TogglePinnedCastle(FactionWarCastle castle, Point cursor)
    {
        _ownerHoverTimer.Stop();
        _hoverCardCastle = null;
        PinnedCastleIndex = PinnedCastleIndex == castle.Index ? null : castle.Index;
        if (PinnedCastleIndex.HasValue && _positions.TryGetValue(castle.Index, out var position))
        {
            _ownerCardOffset = ToMapPoint(cursor) - position.Point;
        }
        InvalidateVisual();
    }

    private FormattedText Text(string value, double size, Brush brush, TextAlignment alignment = TextAlignment.Left, Typeface font = null)
        => new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            font ?? new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip) { TextAlignment = alignment };

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private sealed class CastlePosition(FactionWarCastle castle, Point point)
    {
        public FactionWarCastle Castle { get; } = castle;
        public Point Point { get; } = point;
        public string BadgeLabel { get; } = castle.IsDestroyed
            ? $"#{castle.Index}"
            : castle.Index.ToString(CultureInfo.InvariantCulture);
        public Rect Badge { get; set; }
    }
}
