namespace PoeLurker.UI.Views;

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal static class WindowEntranceAnimation
{
    private const double DefaultOffset = 22;
    private const double DefaultOpacity = .42;
    private const int DefaultSlideMilliseconds = 270;
    private const int DefaultFadeMilliseconds = 210;

    internal static void PlayOnLoad(
        Window window, FrameworkElement panel, double verticalOffset = DefaultOffset, double initialOpacity = DefaultOpacity,
        int slideMilliseconds = DefaultSlideMilliseconds, int fadeMilliseconds = DefaultFadeMilliseconds)
    {
        window.Loaded += AnimateEntrance;

        void AnimateEntrance(object sender, RoutedEventArgs e)
        {
            window.Loaded -= AnimateEntrance;
            Play(panel, verticalOffset, initialOpacity, slideMilliseconds, fadeMilliseconds);
        }
    }

    internal static void PlayOnShow(Window window, FrameworkElement panel)
    {
        window.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true)
            {
                Play(panel, DefaultOffset, DefaultOpacity, DefaultSlideMilliseconds, DefaultFadeMilliseconds);
            }
        };
    }

    private static void Play(
        FrameworkElement panel, double verticalOffset, double initialOpacity, int slideMilliseconds, int fadeMilliseconds)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var offset = new TranslateTransform();
        panel.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(verticalOffset, 0, TimeSpan.FromMilliseconds(slideMilliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
        panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(initialOpacity, 1, TimeSpan.FromMilliseconds(fadeMilliseconds))
        {
            FillBehavior = FillBehavior.Stop,
        });
    }
}
