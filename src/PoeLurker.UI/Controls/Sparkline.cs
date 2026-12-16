namespace PoeLurker.UI.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public sealed class Sparkline : Control
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IEnumerable<float?>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable<float?> Samples
    {
        get => (IEnumerable<float?>)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        const double inset = 3;
        if (Samples == null || RenderSize.Width <= 2 * inset || RenderSize.Height <= 2 * inset)
        {
            return;
        }

        var samples = Samples.ToArray();
        var first = Array.FindIndex(samples, IsAvailable);
        var last = Array.FindLastIndex(samples, IsAvailable);
        if (first >= last)
        {
            return;
        }

        var values = samples.OfType<float>().Where(float.IsFinite).ToArray();
        var min = (double)values.Min();
        var range = values.Max() - min;
        var step = (RenderSize.Width - 2 * inset) / (last - first);
        var plotHeight = RenderSize.Height - 2 * inset;
        var pen = new Pen(Foreground, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        Point? previous = null;
        for (var index = first; index <= last; index++)
        {
            if (samples[index] is not float value || !float.IsFinite(value))
            {
                previous = null;
                continue;
            }

            var position = range > 0 ? (value - min) / range : 0.5;
            var current = new Point(inset + (index - first) * step, inset + (1 - position) * plotHeight);
            if (previous is Point start)
            {
                drawingContext.DrawLine(pen, start, current);
            }

            drawingContext.DrawEllipse(Foreground, null, current, 1.75, 1.75);
            previous = current;
        }
    }

    private static bool IsAvailable(float? value) => value is float sample && float.IsFinite(sample);
}
