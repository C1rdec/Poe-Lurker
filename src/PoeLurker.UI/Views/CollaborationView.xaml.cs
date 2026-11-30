//-----------------------------------------------------------------------
// <copyright file="CollaborationView.xaml.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Views;

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using PoeLurker.Core.Services;

/// <summary>
/// Interaction logic for CollaborationView.xaml.
/// </summary>
public partial class CollaborationView : UserControl
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CollaborationView"/> class.
    /// </summary>
    public CollaborationView()
    {
        IsVisibleChanged += CollaborationView_IsVisibleChanged;
    }

    private async void CollaborationView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue || Image.Source != null)
        {
            return;
        }

        try
        {
            var content = await new CollaborationService().GetImageAsync();
            using var stream = new MemoryStream(content);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            Image.Source = bitmap;
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Warn(ex, "Could not load the collaboration image.");
        }
    }
}
