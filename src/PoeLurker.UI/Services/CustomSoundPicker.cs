namespace PoeLurker.UI.Services;

using System;
using System.IO;
using Microsoft.Win32;
using PoeLurker.Core.Services;

internal static class CustomSoundPicker
{
    public static void Toggle(string assetFileName, Action stopPreview = null)
    {
        try
        {
            if (AssetService.Exists(assetFileName))
            {
                stopPreview?.Invoke();
                AssetService.Delete(assetFileName);
                return;
            }

            var dialog = new OpenFileDialog
            {
                Filter = "MP3 files (*.mp3)|*.mp3",
            };

            if (dialog.ShowDialog() == true && File.Exists(dialog.FileName))
            {
                AssetService.Create(assetFileName, File.ReadAllBytes(dialog.FileName));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The file may be unavailable or currently playing.
        }
    }
}
