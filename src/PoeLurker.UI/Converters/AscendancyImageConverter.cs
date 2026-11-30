//-----------------------------------------------------------------------
// <copyright file="AscendancyImageConverter.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Converters;

using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>
/// Converts an ascendancy name to its cached avatar image.
/// </summary>
public class AscendancyImageConverter : MarkupExtension, IValueConverter
{
    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static AscendancyImageConverter _instance;

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return _instance ??= new AscendancyImageConverter();
    }

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string ascendancy || string.IsNullOrWhiteSpace(ascendancy))
        {
            return null;
        }

        return Cache.GetOrAdd(ascendancy, Load);
    }

    /// <summary>
    /// Gets a value indicating whether an avatar exists for the ascendancy.
    /// </summary>
    /// <param name="ascendancy">The ascendancy name.</param>
    /// <returns>True when an avatar can be loaded.</returns>
    public static bool HasAvatar(string ascendancy)
    {
        return !string.IsNullOrWhiteSpace(ascendancy) && Cache.GetOrAdd(ascendancy, Load) != null;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static ImageSource Load(string ascendancy)
    {
        var name = string.Concat(ascendancy
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri($"pack://application:,,,/Assets/{name}_avatar.png", UriKind.Absolute);
            image.DecodePixelHeight = 100;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException)
        {
            return null;
        }
    }
}
