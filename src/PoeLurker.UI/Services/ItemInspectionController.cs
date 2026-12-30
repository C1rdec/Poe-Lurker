namespace PoeLurker.UI.Services;

using System.Windows;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using PoeLurker.UI.ViewModels;
using ProcessLurker;
using Winook;

internal sealed class ItemInspectionController : IAsyncDisposable
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly SettingsService _settings;
    private readonly IWindowManager _windowManager;
    private readonly SemaphoreSlim _windowGate = new(1);
    private MouseLurker _mouse;
    private KeyboardLurker _keyboard;
    private DockingHelper _docking;
    private ProcessService _process;
    private ItemInspectionViewModel _overlay;
    private ItemInspectionStreamViewModel _stream;
    private bool _disposed;

    public ItemInspectionController(SettingsService settings, IWindowManager windowManager)
    {
        _settings = settings;
        _windowManager = windowManager;
        _settings.AffixLensEnabledChanged += OnSettingsChanged;
        _settings.AffixLensStreamerModeChanged += OnSettingsChanged;
    }

    private bool IsStreaming => _settings.AffixLensEnabled && _settings.AffixLensStreamerMode;

    public Task InitializeAsync() => RefreshModeAsync();

    public void Attach(MouseLurker mouse, KeyboardLurker keyboard, DockingHelper docking, ProcessService process)
    {
        _mouse = mouse;
        _keyboard = keyboard;
        _docking = docking;
        _process = process;
        _mouse.ItemInspected += OnItemInspected;
        _mouse.MouseLeftButtonUp += OnDismissRequested;
        _keyboard.EscapePressed += OnDismissRequested;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.AffixLensEnabledChanged -= OnSettingsChanged;
        _settings.AffixLensStreamerModeChanged -= OnSettingsChanged;
        if (_mouse != null)
        {
            _mouse.ItemInspected -= OnItemInspected;
            _mouse.MouseLeftButtonUp -= OnDismissRequested;
            _keyboard.EscapePressed -= OnDismissRequested;
        }

        _overlay?.Inspection.StopObserving();
        _stream?.Inspection.StopObserving();
        await _windowGate.WaitAsync();
        try
        {
            await CloseStreamAsync();
            await CloseWindowAsync(_overlay);
            _overlay = null;
        }
        finally
        {
            _windowGate.Release();
        }
    }

    private void OnSettingsChanged(object sender, EventArgs e) => _ = RefreshModeAsync();

    private Task RefreshModeAsync() => RunWindowOperationAsync(async () =>
    {
        if (!_settings.AffixLensEnabled || IsStreaming)
        {
            _overlay?.Dismiss();
        }

        if (IsStreaming)
        {
            await ShowStreamAsync();
        }
        else
        {
            await CloseStreamAsync();
        }
    });

    private void OnDismissRequested(object sender, EventArgs e)
    {
        if (e is MouseMessageEventArgs click && (click.Shift || click.Alt || click.Control))
        {
            return;
        }

        Execute.BeginOnUIThread(() =>
        {
            if (!_disposed && _docking.IsWindowInForeground)
            {
                _overlay?.Dismiss();
            }
        });
    }

    private void OnItemInspected(object sender, (PoeItem Item, string ClipboardText, int X) capture)
        => _ = RunWindowOperationAsync(async () =>
        {
            if (!_settings.AffixLensEnabled)
            {
                return;
            }

            if (IsStreaming)
            {
                await ShowStreamAsync(capture.Item, capture.ClipboardText);
                return;
            }

            if (_overlay is { } open)
            {
                open.Inspect(capture.Item, capture.ClipboardText, capture.X);
                return;
            }

            var overlay = new ItemInspectionViewModel(_docking, _process, _settings, _mouse);
            _overlay = overlay;
            overlay.Deactivated += (_, args) =>
            {
                if (args.WasClosed && _overlay == overlay)
                {
                    _overlay = null;
                }

                return Task.CompletedTask;
            };
            try
            {
                overlay.Inspect(capture.Item, capture.ClipboardText, capture.X);
                await _windowManager.ShowWindowAsync(overlay);
            }
            catch
            {
                overlay.Dismiss();
                _overlay = null;
                await CloseWindowAsync(overlay);
                throw;
            }
        });

    private async Task ShowStreamAsync(PoeItem item = null, string clipboardText = null)
    {
        if (_stream is { } open)
        {
            if (item != null)
            {
                open.Inspection.Inspect(_mouse, item, clipboardText);
            }

            return;
        }

        var stream = new ItemInspectionStreamViewModel();
        _stream = stream;
        stream.Deactivated += (_, args) =>
        {
            if (args.WasClosed && _stream == stream)
            {
                _stream = null;
            }

            return Task.CompletedTask;
        };

        try
        {
            if (item != null)
            {
                stream.Inspection.Inspect(_mouse, item, clipboardText);
            }

            await _windowManager.ShowWindowAsync(stream, settings: new Dictionary<string, object> { [nameof(Window.Owner)] = null });
        }
        catch
        {
            await CloseStreamAsync();
            throw;
        }
    }

    private async Task CloseStreamAsync()
    {
        var stream = _stream;
        _stream = null;
        stream?.Inspection.StopObserving();
        await CloseWindowAsync(stream);
    }

    private static async Task CloseWindowAsync(Screen window)
    {
        try
        {
            if (window is { IsActive: true })
            {
                await window.TryCloseAsync();
            }
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not close an Affix Lens window.");
        }
    }

    private Task RunWindowOperationAsync(Func<Task> operation) => Execute.OnUIThreadAsync(async () =>
    {
        await _windowGate.WaitAsync();
        try
        {
            if (!_disposed)
            {
                await operation();
            }
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not update Affix Lens.");
        }
        finally
        {
            _windowGate.Release();
        }
    });
}
