namespace PoeLurker.Tools.UiRender;

using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Caliburn.Micro;
using Hardcodet.Wpf.TaskbarNotification;
using MahApps.Metro.Controls.Dialogs;
using PoeLurker.Core;
using PoeLurker.UI.Controls;
using PoeLurker.UI.ViewModels;
using PoeLurker.UI.Views;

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
        SampleViewModels.RegisterViewLocation();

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

        var viewModel = SampleViewModels.Create(viewType.Name, tab, options.Sample);
        if (viewModel == null)
        {
            Console.WriteLine($"No sample view model for {viewType.Name}; bindings will be empty.");
        }
        else
        {
            ViewModelBinder.Bind(viewModel, view, null);
        }

        var checkMapPlacement = options.Sample is "map-placement" or "map-placement-small" && window is FactionWarMapView;
        var gameBounds = options.Sample == "map-placement-small"
            ? new Native.Rect { Left = 180, Top = 120, Right = 1140, Bottom = 680 }
            : new Native.Rect { Left = 180, Top = 120, Right = 1460, Bottom = 920 };
        if (checkMapPlacement)
        {
            ((FactionWarMapView)window).GameBounds = gameBounds;
            window.Opacity = 0;
        }
        window.Show();
        Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        if (window is ShellView shell)
        {
            const long visibleWindowStyle = 0x10000000;
            var handle = new WindowInteropHelper(shell).Handle;
            var nativeStyle = Native.GetWindowLong(handle, (int)Native.GWL.GWL_STYLE).ToInt64();
            var trayIcon = (TaskbarIcon)shell.FindName("myNotifyIcon");
            if (handle == IntPtr.Zero || shell.IsVisible || (nativeStyle & visibleWindowStyle) != 0 ||
                trayIcon.IsDisposed || trayIcon.Visibility != Visibility.Visible || trayIcon.IconSource == null)
            {
                throw new InvalidOperationException("The shell should be hidden with its tray icon still configured.");
            }

            Console.WriteLine("The native shell window is hidden and the tray icon is configured.");
            shell.Close();
            application.Shutdown();
            return;
        }

        if (options.Sample == "stream-controls" && window is ItemInspectionStreamView stream)
        {
            // Preview the buttons without moving the desktop pointer to the offscreen window.
            stream.WindowButtonCommands.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Visible);
            window.UpdateLayout();
        }

        if (options.Sample == "stream-resize" && window is ItemInspectionStreamView resizingStream)
        {
            CheckStreamResize(resizingStream);
        }

        if (checkMapPlacement)
        {
            var bounds = new Native.Rect();
            if (!Native.GetWindowRect(new WindowInteropHelper(window).Handle, ref bounds) || !window.Topmost
                || Math.Abs(bounds.Left + bounds.Right - gameBounds.Left - gameBounds.Right) > 2
                || Math.Abs(bounds.Top + bounds.Bottom - gameBounds.Top - gameBounds.Bottom) > 2
                || Math.Abs(bounds.Right - bounds.Left - (gameBounds.Right - gameBounds.Left) * .62) > 2
                || Math.Abs(bounds.Bottom - bounds.Top - (gameBounds.Bottom - gameBounds.Top) * .71) > 2)
            {
                throw new InvalidOperationException($"The map was not centered over the game at the expected size. Map bounds: "
                    + $"({bounds.Left}, {bounds.Top}) to ({bounds.Right}, {bounds.Bottom}). "
                    + $"Game bounds: ({gameBounds.Left}, {gameBounds.Top}) to ({gameBounds.Right}, {gameBounds.Bottom}).");
            }
            window.Left = -20000;
            window.Top = -20000;
            window.Opacity = 1;
        }
        if (options.Sample == "map-entry" && viewModel is FactionWarSampleViewModel factionWar)
        {
            var target = window.OwnedWindows.OfType<Window>().Single();
            var button = FindVisuals<Button>(target).Single();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!target.IsVisible || button.ActualWidth <= 0 || !factionWar.MapOpened)
            {
                throw new InvalidOperationException("The Faction War standings did not route the map click.");
            }
        }
        if (options.Sample is "capture-history" or "destroyed-castle" && viewModel is FactionWarMapViewModel captureMap)
        {
            var toggle = (ToggleButton)view.FindName("RecentCapturesToggle");
            var panel = (Border)view.FindName("RecentCapturesPanel");
            var map = (FactionWarMap)view.FindName("CastleMap");
            var collapsedWidth = map.ActualWidth;
            if (panel.IsVisible || toggle.IsChecked == true)
            {
                throw new InvalidOperationException("Recent captures should start collapsed.");
            }

            toggle.IsChecked = true;
            view.UpdateLayout();
            var scrollBar = FindVisuals<ScrollBar>(panel).Single();
            if (!panel.IsVisible || map.ActualWidth >= collapsedWidth || !scrollBar.IsVisible
                || !ReferenceEquals(scrollBar.Style, view.FindResource("BuildOverlay.PopupScrollBar")))
            {
                throw new InvalidOperationException("The expanded captures panel did not make room for its styled scrollbar.");
            }

            var captures = (ItemsControl)view.FindName("RecentCaptures");
            var castle = captureMap.RecentCaptures[0];
            var row = FindVisuals<Border>(captures).First(border => ReferenceEquals(border.DataContext, castle));
            row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
            if (map.CaptureHighlightIndex != castle.Index || map.OwnerCardCastleIndex.HasValue)
            {
                throw new InvalidOperationException("Hovering over a capture should highlight its castle on the map.");
            }
            row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
            if (map.CaptureHighlightIndex.HasValue)
            {
                throw new InvalidOperationException("Leaving the capture row should clear the castle highlight.");
            }

            row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
            toggle.IsChecked = false;
            view.UpdateLayout();
            if (panel.IsVisible || map.CaptureHighlightIndex.HasValue || map.ActualWidth != collapsedWidth)
            {
                throw new InvalidOperationException("Collapsing captures should clear the highlight and restore the map width.");
            }

            toggle.IsChecked = true;
            view.UpdateLayout();
            row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
        }
        if (options.Sample == "map-controls" && viewModel is FactionWarMapViewModel)
        {
            var map = FindVisuals<FactionWarMap>(view).Single();
            map.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
            {
                RoutedEvent = Mouse.MouseWheelEvent,
            });
            if (map.Zoom != 1.25)
            {
                throw new InvalidOperationException("The Faction War map did not zoom in with the wheel.");
            }
            map.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
            {
                RoutedEvent = Mouse.MouseWheelEvent,
            });
            if (map.Zoom != 1)
            {
                throw new InvalidOperationException("The Faction War map did not zoom out with the wheel.");
            }
        }
        if (options.Sample == "map-markers" && viewModel is FactionWarMapViewModel markerMap)
        {
            var map = FindVisuals<FactionWarMap>(view).Single();
            var weapon = markerMap.Standings.Castles.Single(castle => castle.HasWeapon);
            var pointer = new Point(map.ActualWidth / 3, map.ActualHeight * .75);
            var hover = typeof(FactionWarMap).GetMethod("SetHoveredCastle", BindingFlags.Instance | BindingFlags.NonPublic);
            hover.Invoke(map, [weapon, pointer]);
            if (map.OwnerCardCastleIndex.HasValue)
            {
                throw new InvalidOperationException("The castle owner card opened before the hover delay.");
            }
            var hoverCursor = new QueryCursorEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.QueryCursorEvent };
            map.RaiseEvent(hoverCursor);
            if (hoverCursor.Cursor != Cursors.Hand)
            {
                throw new InvalidOperationException("The castle marker did not use the hand cursor on hover.");
            }
            hover.Invoke(map, [null, pointer]);
            var mapCursor = new QueryCursorEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.QueryCursorEvent };
            map.RaiseEvent(mapCursor);
            if (mapCursor.Cursor == Cursors.Hand)
            {
                throw new InvalidOperationException("The hand cursor did not clear after leaving the castle.");
            }
            Pump(TimeSpan.FromMilliseconds(200));
            if (map.OwnerCardCastleIndex.HasValue)
            {
                throw new InvalidOperationException("The castle owner card opened after the pointer left.");
            }
            hover.Invoke(map, [weapon, pointer]);
            Pump(TimeSpan.FromMilliseconds(200));
            if (map.OwnerCardCastleIndex != weapon.Index)
            {
                throw new InvalidOperationException("The castle owner card did not open after the hover delay.");
            }
            hover.Invoke(map, [null, pointer]);
            if (map.OwnerCardCastleIndex.HasValue)
            {
                throw new InvalidOperationException("Leaving a castle should dismiss its owner card immediately.");
            }
            var pin = typeof(FactionWarMap).GetMethod("TogglePinnedCastle", BindingFlags.Instance | BindingFlags.NonPublic);
            pin.Invoke(map, [weapon, pointer]);
            if (map.OwnerCardCastleIndex != weapon.Index)
            {
                throw new InvalidOperationException("Pinning a castle should open its owner card immediately.");
            }
            var otherCastle = markerMap.Standings.Castles.First(castle => castle.Index != weapon.Index);
            hover.Invoke(map, [otherCastle, pointer]);
            Pump(TimeSpan.FromMilliseconds(200));
            if (map.OwnerCardCastleIndex != weapon.Index)
            {
                throw new InvalidOperationException("The pinned owner card should stay open when hovering another castle.");
            }
            pin.Invoke(map, [otherCastle, pointer]);
            if (map.OwnerCardCastleIndex != otherCastle.Index)
            {
                throw new InvalidOperationException("Pinning another castle should switch the open owner card.");
            }
            pin.Invoke(map, [otherCastle, pointer]);
            Pump(TimeSpan.FromMilliseconds(200));
            if (map.OwnerCardCastleIndex.HasValue)
            {
                throw new InvalidOperationException("Clicking the pinned castle again should close its owner card.");
            }
            hover.Invoke(map, [null, pointer]);
            pin.Invoke(map, [weapon, pointer]);
            using var cursorStream = Application.GetResourceStream(
                new Uri("pack://application:,,,/PoeLurker;component/Assets/MapGrabbing.cur")).Stream;
            using var grabbingCursor = new Cursor(cursorStream, scaleWithDpi: true);
        }
        var dropDownSelector = (options.Sample, viewModel) switch
        {
            ("player-selector", PlayerSampleViewModel) => FindVisuals<ComboBox>(window).Single(),
            ("weapon-element-menu", BuildDetailsSampleViewModel) => (ComboBox)view.FindName("WeaponElements"),
            _ => null,
        };
        Popup dropDown = null;
        if (dropDownSelector != null)
        {
            dropDown = FindVisuals<Popup>(dropDownSelector).Single();
            dropDown.StaysOpen = true;
            dropDownSelector.IsDropDownOpen = true;
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }
        using var dialogCancellation = new CancellationTokenSource();
        Task<MessageDialogResult> dialog = null;
        if (options.Sample == "selector-delete" && viewModel is BuildSampleViewModel)
        {
            dialog = DialogCoordinator.Instance.ShowMessageAsync(viewModel, "Delete build?",
                "Permanently delete Raxx's 1.0 Plant Oracle Druid Endgame Build Guide? This will delete the locally imported Mobalytics build and clear its character selections.",
                MessageDialogStyle.AffirmativeAndNegative, new MetroDialogSettings
                {
                    AffirmativeButtonText = "Delete",
                    NegativeButtonText = "Cancel",
                    DefaultButtonFocus = MessageDialogResult.Negative,
                    CancellationToken = dialogCancellation.Token,
                });
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }
        var baseName = viewType.Name;
        if (!string.IsNullOrEmpty(tab))
        {
            baseName = $"{viewType.Name}-{SelectTab(window, tab)}";
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }

        window.UpdateLayout();
        ToolTip titleToolTip = null;
        if (options.Sample == "selector-tooltip" && viewModel is BuildSampleViewModel)
        {
            var titles = FindVisuals<TextBlock>(window).Where(text => text.ToolTip is ToolTip && text.IsVisible).ToArray();
            var longTitle = titles.First(text => text.Text == "Spark Comet Stormweaver");
            var shortTitle = titles.First(text => text.Text == "Master");
            foreach (var title in new[] { longTitle, shortTitle })
            {
                var args = (ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, [true], CultureInfo.InvariantCulture);
                title.RaiseEvent(args);
                if (args.Handled != (title == shortTitle))
                {
                    throw new InvalidOperationException($"Unexpected tooltip visibility for '{title.Text}'.");
                }
            }

            titleToolTip = (ToolTip)longTitle.ToolTip;
            titleToolTip.PlacementTarget = longTitle;
            titleToolTip.IsOpen = true;
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }

        if (options.Sample is "valuable-items-on" or "valuable-items-off" && viewModel is BuildDetailsSampleViewModel)
        {
            var toggle = (ToggleButton)view.FindName("HighlightValuableItems");
            titleToolTip = (ToolTip)toggle.ToolTip;
            titleToolTip.PlacementTarget = toggle;
            titleToolTip.IsOpen = true;
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
        }

        Directory.CreateDirectory(options.OutputDirectory);
        BitmapSource largest = null;
        var largestScale = 0d;
        foreach (var scale in options.Scales)
        {
            var bitmap = RenderWindow(window, scale);
            Save(bitmap, Path.Combine(options.OutputDirectory, $"{baseName}{ScaleSuffix(scale)}.png"));
            if (titleToolTip != null)
            {
                var tooltipBitmap = new RenderTargetBitmap(
                    (int)Math.Ceiling(titleToolTip.ActualWidth * scale),
                    (int)Math.Ceiling(titleToolTip.ActualHeight * scale),
                    96 * scale, 96 * scale, PixelFormats.Pbgra32);
                tooltipBitmap.Render(titleToolTip);
                Save(tooltipBitmap, Path.Combine(options.OutputDirectory, $"{baseName}-tooltip{ScaleSuffix(scale)}.png"));
            }
            if (dropDown != null)
            {
                var content = (FrameworkElement)dropDown.Child;
                var popupBitmap = new RenderTargetBitmap(
                    (int)Math.Ceiling(content.ActualWidth * scale),
                    (int)Math.Ceiling(content.ActualHeight * scale),
                    96 * scale, 96 * scale, PixelFormats.Pbgra32);
                popupBitmap.Render(content);
                Save(popupBitmap, Path.Combine(options.OutputDirectory, $"{baseName}-dropdown{ScaleSuffix(scale)}.png"));
            }
            if (options.Sample == "planner-settings" && viewModel is BuildSampleViewModel)
            {
                var panel = FindVisuals<FrameworkElement>(window).Single(e => e.Name == "PlannerSettingsPanel");
                var origin = panel.TranslatePoint(new Point(0, 0), window);
                var bounds = new Int32Rect(
                    (int)Math.Floor(origin.X * scale), (int)Math.Floor(origin.Y * scale),
                    (int)Math.Ceiling(panel.ActualWidth * scale), (int)Math.Ceiling(panel.ActualHeight * scale));
                Save(new CroppedBitmap(bitmap, bounds), Path.Combine(options.OutputDirectory, $"{baseName}-dropdown{ScaleSuffix(scale)}.png"));
            }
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

        if (dialog != null)
        {
            dialogCancellation.Cancel();
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
            if (!dialog.IsCompleted)
            {
                throw new InvalidOperationException("The sample dialog did not close.");
            }

            dialog.GetAwaiter().GetResult();
        }

        if (titleToolTip != null)
        {
            titleToolTip.IsOpen = false;
        }

        if (options.Sample == "planner-settings" && viewModel is BuildSampleViewModel plannerSample)
        {
            var panel = FindVisuals<FrameworkElement>(window).Single(e => e.Name == "PlannerSettingsPanel" && e.IsVisible);
            var settingsButton = FindVisuals<Button>(panel).Single(button =>
                System.Windows.Automation.AutomationProperties.GetName(button) == "Application Settings");
            settingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(TimeSpan.FromMilliseconds(options.WaitMilliseconds));
            if (plannerSample.IsPlannerSettingsOpen || panel.IsVisible)
            {
                throw new InvalidOperationException("The Application Settings action did not close the planner panel.");
            }
        }

        window.Close();
        application.Shutdown();
    }

    private static string ScaleSuffix(double scale)
    {
        return scale == 1 ? string.Empty : $"@{scale.ToString("0.##", CultureInfo.InvariantCulture)}x";
    }

    private static void CheckStreamResize(ItemInspectionStreamView stream)
    {
        const BindingFlags viewMembers = BindingFlags.Instance | BindingFlags.NonPublic;
        var card = FindVisuals<ItemInspectionCard>(stream).Single();
        var originalSize = card.RenderSize;
        var handle = new WindowInteropHelper(stream).Handle;
        var original = GetWindowBounds(handle);
        var start = new Point(original.Left, original.Bottom);
        var pointParam = new IntPtr(unchecked((int)((uint)(ushort)(int)start.X | ((uint)(ushort)(int)start.Y << 16))));
        var viewType = typeof(ItemInspectionStreamView);
        var update = viewType.GetMethod("UpdateResizeOutline", viewMembers)!.CreateDelegate<Action<Point>>(stream);
        var finish = viewType.GetMethod("FinishResize", viewMembers)!.CreateDelegate<Action<bool, Point>>(stream);
        var outlineField = viewType.GetField("_resizeOutline", viewMembers)!;

        SendMessage(handle, 0x00A1, new IntPtr(16), pointParam); // WM_NCLBUTTONDOWN, HTBOTTOMLEFT
        if (outlineField.GetValue(stream) is not HwndSource outline)
        {
            throw new InvalidOperationException("Dragging the bottom-left corner should open an outline.");
        }

        for (var step = 1; step <= 30; step++)
        {
            var cursor = new Point(start.X + step * 8, start.Y - step * 5);
            update(cursor);
            stream.UpdateLayout();
            var preview = GetWindowBounds(outline.Handle);
            if (!GetWindowBounds(handle).Equals(original) || card.RenderSize != originalSize ||
                preview.Left != cursor.X || preview.Bottom != cursor.Y || preview.Right != original.Right || preview.Top != original.Top)
            {
                throw new InvalidOperationException("Only the outline should move while dragging.");
            }
        }

        var proposed = GetWindowBounds(outline.Handle);
        finish(true, new Point(proposed.Left, proposed.Bottom));
        stream.UpdateLayout();
        if (!GetWindowBounds(handle).Equals(proposed) || card.RenderSize == originalSize ||
            outlineField.GetValue(stream) != null || stream.IsMouseCaptured)
        {
            throw new InvalidOperationException("Release should apply the outline bounds and close the preview.");
        }

        Console.WriteLine("Only the outline moved through 30 drag steps. The stream window resized on release.");
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    private static Native.Rect GetWindowBounds(IntPtr handle)
    {
        var bounds = new Native.Rect();
        if (!Native.GetWindowRect(handle, ref bounds))
        {
            throw new InvalidOperationException("Could not read the window bounds.");
        }

        return bounds;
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

    // Returns a file-name-safe tab id (Tag, or header without spaces).
    private static string SelectTab(Window window, string tab)
    {
        var normalized = tab.Replace(" ", string.Empty);
        var items = FindVisuals<TabControl>(window)
            .SelectMany(c => c.Items.OfType<TabItem>().Select(i => (Control: c, Item: i, Id: TabId(i))))
            .ToList();
        if (items.Count == 0)
        {
            throw new ArgumentException($"--tab '{tab}' was given, but the view has no TabControl.");
        }

        var match = items.FirstOrDefault(i => string.Equals(i.Id, normalized, StringComparison.OrdinalIgnoreCase)
            || string.Equals(i.Item.Header?.ToString()?.Replace(" ", string.Empty), normalized, StringComparison.OrdinalIgnoreCase));
        if (match.Item == null)
        {
            throw new ArgumentException($"Tab '{tab}' not found. Valid tabs: {string.Join(", ", items.Select(i => i.Id).Distinct())}.");
        }

        match.Control.SelectedItem = match.Item;
        Console.WriteLine($"Selected tab: {match.Item.Header}");
        return match.Id;
    }

    private static string TabId(TabItem item)
    {
        return (item.Tag?.ToString() ?? item.Header?.ToString() ?? "Tab").Replace(" ", string.Empty);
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
            // Absolute viewbox pins (0,0) to the window origin; the default bounding-box mapping shifts content that overflows to negative offsets.
            var brush = new VisualBrush(window)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                Viewbox = bounds,
                ViewboxUnits = BrushMappingMode.Absolute,
            };
            context.DrawRectangle(brush, null, bounds);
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
            e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0
            && ((e is ContentControl control && control.Content as string == text) || (e is TextBlock block && block.Text == text)))
            ?? throw new ArgumentException($"No visible Label or TextBlock with text '{text}' found.");

        var panel = VisualTreeHelper.GetParent(target) is FrameworkElement parent && VisualTreeHelper.GetParent(parent) is FrameworkElement grandParent
            ? grandParent
            : target;
        var bounds = panel.TransformToAncestor(window).TransformBounds(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));
        bounds.Inflate(10, 10);
        bounds.Intersect(new Rect(0, 0, window.ActualWidth, window.ActualHeight));
        if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
        {
            throw new ArgumentException($"Crop target '{text}' is outside the rendered window.");
        }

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
