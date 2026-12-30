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
    private readonly ItemInspectionSession _session;
    private readonly SemaphoreSlim _windowGate = new(1);
    private ItemInspectionStreamViewModel _stream;

    public ItemInspectionWindowService(SettingsService settings, IWindowManager windowManager, ItemInspectionSession session)
    {
        _settings = settings;
        _windowManager = windowManager;
        _session = session;
    }

    internal string JoinFeedback => _session.Feedback;
    internal bool SessionsConfigured => _session.Configured;

    internal async Task JoinAsync(string code)
    {
        if (_session.Join(code))
        {
            await ShowSessionFallbackAsync();
            if (_stream?.GetView() is Window window)
            {
                window.Activate();
            }
        }
    }

    internal async Task ShowSessionFallbackAsync()
    {
        if (_session.InSession)
        {
            await ShowAsync();
        }
    }

    internal async Task ShowAsync(MouseLurker mouse = null, PoeItem item = null, string clipboardText = null, bool resetPosition = false)
    {
        await _windowGate.WaitAsync();
        try
        {
            var open = _stream;
            var stream = open ?? new ItemInspectionStreamViewModel(_settings, resetPosition);
            if (open == null)
            {
                stream.Inspection.AttachSession(_session);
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
            }

            try
            {
                if (item != null)
                {
                    stream.Inspection.Inspect(mouse, item, clipboardText);
                }

                if (open == null)
                {
                    await _windowManager.ShowWindowAsync(stream, settings: new Dictionary<string, object> { [nameof(Window.Owner)] = null });
                }
            }
            catch
            {
                if (open == null)
                {
                    await CloseCoreAsync();
                }

                throw;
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
        stream?.Inspection.DetachSession();
        if (stream is { IsActive: true })
        {
            await stream.TryCloseAsync();
        }
    }
}
