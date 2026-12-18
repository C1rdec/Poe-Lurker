namespace PoeLurker.Tools.UiRender;

using System.Globalization;
using System.IO;

/// <summary>
/// Command-line options for the UI render tool.
/// </summary>
public sealed class RenderOptions
{
    public string View { get; private set; } = "SettingsView";

    public string Tab { get; private set; }

    public string Sample { get; private set; }

    public string OutputDirectory { get; private set; }

    public double? Width { get; private set; }

    public double? Height { get; private set; }

    public IReadOnlyList<double> Scales { get; private set; } = [1, 2];

    public string CropText { get; private set; }

    public int WaitMilliseconds { get; private set; } = 1500;

    public bool ShowHelp { get; private set; }

    public bool ListViews { get; private set; }

    public static string Usage => """
        Usage: UiRender [options]

          --view <Name>     View type in PoeLurker.UI.Views (default: SettingsView)
          --tab <Name>      Tab to select, by SettingsTab value, Tag or Header (SettingsView default: ItemAlerts)
          --sample <Name>   BuildView sample (no-build, no-build-hidden-tip, no-build-advanced,
                            no-build-attribute-picker, no-build-attributes-selected, or selector)
          --out <Dir>       Output folder (default: tools/UiRender/output)
          --width <Px>      Override window width
          --height <Px>     Override window height
          --scale <List>    Comma-separated render scales (default: 1,2)
          --crop <Text>     Also save a crop of the panel containing the Label/TextBlock with this text
          --wait <Ms>       Time to let layout and animations settle (default: 1500)
          --list            List renderable views
          --help            Show this help
        """;

    public static RenderOptions Parse(string[] args)
    {
        var options = new RenderOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {arg}.");

            switch (arg.ToLowerInvariant())
            {
                case "--view":
                    options.View = Next();
                    break;
                case "--tab":
                    options.Tab = Next();
                    break;
                case "--sample":
                    options.Sample = Next();
                    break;
                case "--out":
                    options.OutputDirectory = Next();
                    break;
                case "--width":
                    options.Width = double.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--height":
                    options.Height = double.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--scale":
                    options.Scales = Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(s => double.Parse(s, CultureInfo.InvariantCulture))
                        .ToList();
                    break;
                case "--crop":
                    options.CropText = Next();
                    break;
                case "--wait":
                    options.WaitMilliseconds = int.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--list":
                    options.ListViews = true;
                    break;
                case "-h":
                case "--help":
                case "/?":
                    options.ShowHelp = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'.");
            }
        }

        options.OutputDirectory ??= DefaultOutputDirectory();
        return options;
    }

    private static string DefaultOutputDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Lurker.sln")))
        {
            directory = directory.Parent;
        }

        return directory == null
            ? Path.Combine(Environment.CurrentDirectory, "output")
            : Path.Combine(directory.FullName, "tools", "UiRender", "output");
    }
}
