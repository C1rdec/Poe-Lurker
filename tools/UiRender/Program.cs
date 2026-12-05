namespace PoeLurker.Tools.UiRender;

using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Caliburn.Micro;

/// <summary>
/// Renders a PoeLurker.UI view offscreen to PNG files with <see cref="RenderTargetBitmap"/>.
/// </summary>
public static class Program
{
    private const string ViewNamespace = "PoeLurker.UI.Views";

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var options = RenderOptions.Parse(args);
            if (options.ShowHelp)
            {
                Console.WriteLine(RenderOptions.Usage);
                return 0;
            }

            if (options.ListViews)
            {
                foreach (var name in RenderableViews().Select(t => t.Name).Order())
                {
                    Console.WriteLine(name);
                }

                return 0;
            }

            Render(options);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static Assembly LurkerAssembly => typeof(PoeLurker.UI.App).Assembly;

    private static IEnumerable<Type> RenderableViews()
    {
        return LurkerAssembly.GetTypes()
            .Where(t => t.Namespace == ViewNamespace && !t.IsAbstract && typeof(FrameworkElement).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null);
    }

    private static void Render(RenderOptions options)
    {
        UseLurkerAsResourceAssembly();

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources = LoadAppResources();

        var viewType = RenderableViews().FirstOrDefault(t => string.Equals(t.Name, options.View, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"View '{options.View}' not found. Use --list to see available views.");
        var tab = options.Tab ?? SampleViewModels.DefaultTab(viewType.Name);
        var view = (FrameworkElement)Activator.CreateInstance(viewType);
        var window = view as Window ?? HostInWindow(view);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Width = options.Width ?? (double.IsNaN(window.Width) ? 800 : window.Width);
        window.Height = options.Height ?? (double.IsNaN(window.Height) ? 450 : window.Height);

        var viewModel = SampleViewModels.Create(viewType.Name, tab);
        if (viewModel == null)
        {
            Console.WriteLine($"No sample view model for {viewType.Name}; bindings will be empty.");
        }
        else
        {
            ViewModelBinder.Bind(viewModel, view, null);
        }

        window.Show();
        Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        if (!string.IsNullOrEmpty(tab))
        {
            SelectTab(window, tab);
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }

        window.UpdateLayout();
        Directory.CreateDirectory(options.OutputDirectory);
        var baseName = string.IsNullOrEmpty(tab) ? viewType.Name : $"{viewType.Name}-{tab}";
        BitmapSource largest = null;
        var largestScale = 0d;
        foreach (var scale in options.Scales)
        {
            var bitmap = RenderWindow(window, scale);
            Save(bitmap, Path.Combine(options.OutputDirectory, $"{baseName}{ScaleSuffix(scale)}.png"));
            if (scale > largestScale)
            {
                largest = bitmap;
                largestScale = scale;
            }
        }

        if (!string.IsNullOrEmpty(options.CropText) && largest != null)
        {
            var crop = Crop(window, largest, largestScale, options.CropText);
            Save(crop, Path.Combine(options.OutputDirectory, $"{baseName}-crop{ScaleSuffix(largestScale)}.png"));
        }

        window.Close();
        application.Shutdown();
    }

    private static string ScaleSuffix(double scale)
    {
        return scale == 1 ? string.Empty : $"@{scale:0.##}x";
    }

    // Pack URIs such as pack://application:,,,/Assets/#Fontin resolve against the entry assembly; point them at PoeLurker.
    private static void UseLurkerAsResourceAssembly()
    {
        typeof(Application).GetField("_resourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, LurkerAssembly);
        var resourceAssembly = typeof(UIElement).Assembly.GetType("System.Windows.Navigation.BaseUriHelper")
            ?.GetProperty("ResourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("BaseUriHelper.ResourceAssembly not found; pack URIs (fonts, assets) would not resolve.");
        resourceAssembly.SetValue(null, LurkerAssembly);
    }

    // Loads App.xaml resources without the AppBootstrapper so Caliburn does not start the real application.
    private static ResourceDictionary LoadAppResources()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PoeLurker.App.xaml"));
        xaml = Regex.Replace(xaml, @"<local:AppBootstrapper[^>]*/>", string.Empty);
        const string StartTag = "<Application.Resources>";
        var start = xaml.IndexOf(StartTag, StringComparison.Ordinal) + StartTag.Length;
        var end = xaml.IndexOf("</Application.Resources>", StringComparison.Ordinal);
        var resources = xaml[start..end].Trim();
        var assemblyName = LurkerAssembly.GetName().Name;
        var namespaces = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
            + $"xmlns:Converters=\"clr-namespace:PoeLurker.UI.Converters;assembly={assemblyName}\" "
            + $"xmlns:local=\"clr-namespace:PoeLurker.UI;assembly={assemblyName}\"";
        resources = $"<ResourceDictionary {namespaces}{resources["<ResourceDictionary".Length..]}";
        return (ResourceDictionary)XamlReader.Parse(resources);
    }

    private static Window HostInWindow(FrameworkElement view)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            Content = view,
        };
        window.SetResourceReference(Control.BackgroundProperty, "MahApps.Brushes.ThemeBackground");
        return window;
    }

    private static void SelectTab(Window window, string tab)
    {
        var normalized = tab.Replace(" ", string.Empty);
        foreach (var tabControl in FindVisuals<TabControl>(window))
        {
            var item = tabControl.Items.OfType<TabItem>().FirstOrDefault(i =>
                string.Equals(i.Tag?.ToString(), normalized, StringComparison.OrdinalIgnoreCase)
                || string.Equals(i.Header?.ToString()?.Replace(" ", string.Empty), normalized, StringComparison.OrdinalIgnoreCase));
            if (item != null)
            {
                tabControl.SelectedItem = item;
                Console.WriteLine($"Selected tab: {item.Header}");
                return;
            }
        }

        Console.WriteLine($"Tab '{tab}' not found.");
    }

    private static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static BitmapSource RenderWindow(Window window, double scale)
    {
        var bounds = new Rect(0, 0, window.ActualWidth, window.ActualHeight);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(window.Background ?? Brushes.Black, null, bounds);
            context.DrawRectangle(new VisualBrush(window) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, bounds);
        }

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(bounds.Width * scale),
            (int)Math.Ceiling(bounds.Height * scale),
            96 * scale,
            96 * scale,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource Crop(Window window, BitmapSource bitmap, double scale, string text)
    {
        var target = FindVisuals<FrameworkElement>(window).FirstOrDefault(e =>
            (e is ContentControl control && control.Content as string == text) || (e is TextBlock block && block.Text == text))
            ?? throw new ArgumentException($"No Label or TextBlock with text '{text}' found.");

        var panel = VisualTreeHelper.GetParent(target) is FrameworkElement parent && VisualTreeHelper.GetParent(parent) is FrameworkElement grandParent
            ? grandParent
            : target;
        var bounds = panel.TransformToAncestor(window).TransformBounds(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));
        bounds.Inflate(10, 10);
        bounds.Intersect(new Rect(0, 0, window.ActualWidth, window.ActualHeight));
        var region = new Int32Rect(
            (int)(bounds.X * scale),
            (int)(bounds.Y * scale),
            Math.Min((int)(bounds.Width * scale), bitmap.PixelWidth - (int)(bounds.X * scale)),
            Math.Min((int)(bounds.Height * scale), bitmap.PixelHeight - (int)(bounds.Y * scale)));
        return new CroppedBitmap(bitmap, region);
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine($"Saved {path} ({bitmap.PixelWidth}x{bitmap.PixelHeight})");
    }

    private static IEnumerable<T> FindVisuals<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in FindVisuals<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
