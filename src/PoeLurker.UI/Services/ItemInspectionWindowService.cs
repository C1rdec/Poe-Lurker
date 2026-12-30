namespace PoeLurker.UI.Services;

using System.Windows;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.ViewModels;
using PoeLurker.UI.Views;

public sealed class ItemInspectionWindowService
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly SettingsService _settings;
    private readonly IWindowManager _windowManager;
    private readonly SemaphoreSlim _windowGate = new(1);
    private ItemInspectionStreamViewModel _stream;

    public ItemInspectionWindowService(SettingsService settings, IWindowManager windowManager)
    {
        _settings = settings;
        _windowManager = windowManager;
    }

    internal async Task ShowAsync(MouseLurker mouse = null, PoeItem item = null, string clipboardText = null, bool resetPosition = false)
    {
        await _windowGate.WaitAsync();
        try
        {
            var open = _stream;
            var stream = open ?? new ItemInspectionStreamViewModel(_settings, resetPosition);
            if (item != null)
            {
                stream.Inspection.Inspect(mouse, item, clipboardText);
            }

            if (open == null)
            {
                _stream = stream;
                stream.Deactivated += (_, args) =>
                {
                    if (args.WasClosed && _stream == stream)
                    {
                        _stream = null;
                        DisableStreamerMode();
                    }

                    return Task.CompletedTask;
                };

                try
                {
                    await _windowManager.ShowWindowAsync(stream, settings: new Dictionary<string, object> { [nameof(Window.Owner)] = null });
                }
                catch
                {
                    await CloseCoreAsync();
                    throw;
                }
            }

            if (resetPosition && stream.GetView() is ItemInspectionStreamView view)
            {
                view.ShowAtDefaultPosition();
            }
        }
        finally
        {
            _windowGate.Release();
        }
    }

    internal async Task CloseAsync()
    {
        await _windowGate.WaitAsync();
        try
        {
            await CloseCoreAsync();
        }
        finally
        {
            _windowGate.Release();
        }
    }

    private void DisableStreamerMode()
    {
        if (!_settings.AffixLensStreamerMode)
        {
            return;
        }

        _settings.AffixLensStreamerMode = false;
        try
        {
            _settings.Save(raiseEvent: false);
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not save the Affix Lens Streamer Mode setting.");
        }
    }

    private async Task CloseCoreAsync()
    {
        var stream = _stream;
        _stream = null;
        stream?.Inspection.StopObserving();
        if (stream is { IsActive: true })
        {
            await stream.TryCloseAsync();
        }
    }
}
