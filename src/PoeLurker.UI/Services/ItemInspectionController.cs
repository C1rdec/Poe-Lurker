namespace PoeLurker.UI.Services;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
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
    private readonly ItemInspectionWindowService _desktopWindow;
    private readonly ItemInspectionSession _session;
    private readonly SemaphoreSlim _windowGate = new(1);
    private MouseLurker _mouse;
    private KeyboardLurker _keyboard;
    private DockingHelper _docking;
    private ProcessService _process;
    private ItemInspectionViewModel _overlay;
    private bool _disposed;

    public ItemInspectionController(SettingsService settings, IWindowManager windowManager, ItemInspectionWindowService desktopWindow, ItemInspectionSession session)
    {
        _settings = settings;
        _windowManager = windowManager;
        _desktopWindow = desktopWindow;
        _session = session;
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
        _mouse.HasSharedInspectionSession = () => _session.InSession;
        _mouse.ItemInspected += OnItemInspected;
        _mouse.MouseLeftButtonUp += OnDismissRequested;
        _keyboard.EscapePressed += OnDismissRequested;
        _keyboard.ItemInspectorToggled += OnToggleRequested;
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
            _mouse.HasSharedInspectionSession = null;
            _mouse.ItemInspected -= OnItemInspected;
            _mouse.MouseLeftButtonUp -= OnDismissRequested;
            _keyboard.EscapePressed -= OnDismissRequested;
            _keyboard.ItemInspectorToggled -= OnToggleRequested;
        }

        _overlay?.Inspection.StopObserving();
        await _windowGate.WaitAsync();
        try
        {
            try
            {
                await _desktopWindow.CloseAsync();
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not close the Affix Lens desktop window.");
            }

            await CloseWindowAsync(_overlay);
            _overlay = null;
            if (System.Windows.Application.Current is { Dispatcher.HasShutdownStarted: false })
            {
                await _desktopWindow.ShowSessionFallbackAsync();
            }
        }
        finally
        {
            _windowGate.Release();
        }
    }

    private void OnSettingsChanged(object sender, EventArgs e) => _ = RefreshModeAsync();

    private Task RefreshModeAsync() => RunWindowOperationAsync(async () =>
    {
        _overlay?.Inspection.RefreshSessionActions();
        if (!_settings.AffixLensEnabled || IsStreaming)
        {
            _overlay?.Dismiss();
        }

        if (IsStreaming)
        {
            await _desktopWindow.ShowAsync();
        }
        else if (!_session.InSession)
        {
            await _desktopWindow.CloseAsync();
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
            if (!_disposed && _docking.IsWindowInForeground && _overlay?.IsUsingSessionControls != true)
            {
                _overlay?.Dismiss();
            }
        });
    }

    private void OnItemInspected(object sender, (PoeItem Item, string ClipboardText, int X) capture)
        => _ = RunWindowOperationAsync(async () =>
        {
            if (!_settings.AffixLensEnabled && !_session.InSession)
            {
                return;
            }

            if (IsStreaming || (_session.InSession && !_docking.CanShowOverlay))
            {
                _overlay?.Dismiss();
                await _desktopWindow.ShowAsync(_mouse, capture.Item, capture.ClipboardText);
                return;
            }

            await _desktopWindow.CloseAsync();
            if (_overlay is { IsVisible: true } open)
            {
                open.Inspect(capture.Item, capture.ClipboardText, capture.X);
                return;
            }

            // Re-showing a hidden transparent window can briefly display its old rendered frame.
            await CloseWindowAsync(_overlay);
            await OpenOverlayAsync(overlay => overlay.Inspect(capture.Item, capture.ClipboardText, capture.X));
        });

    private void OnToggleRequested(object sender, Hotkey hotkey)
        => _ = RunWindowOperationAsync(async () =>
        {
            if (!_keyboard.IsCurrentItemInspectorHotkey(hotkey) || !_docking.IsWindowInForeground)
            {
                return;
            }

            if (_overlay is { IsVisible: true })
            {
                _overlay.Dismiss();
            }
            else if (IsStreaming)
            {
                await _desktopWindow.ToggleAsync();
            }
            else if (_desktopWindow.IsOpen)
            {
                await _desktopWindow.CloseAsync();
            }
            else if (_settings.AffixLensEnabled || _session.InSession)
            {
                var inspection = _overlay?.Inspection;
                if (_overlay != null)
                {
                    // A hidden layered window can briefly show its previous frame when reopened.
                    await _overlay.TryCloseAsync();
                }

                await OpenOverlayAsync(overlay => overlay.Open(), inspection);
            }
        });

    private async Task OpenOverlayAsync(Action<ItemInspectionViewModel> open, ItemInspectionContent inspection = null)
    {
        var overlay = new ItemInspectionViewModel(_docking, _process, _settings, _mouse, inspection);
        _overlay = overlay;
        overlay.Inspection.AttachSession(_session, _desktopWindow);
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
            open(overlay);
            await _windowManager.ShowWindowAsync(overlay);
        }
        catch
        {
            overlay.Dismiss();
            overlay.Inspection.DetachSession();
            _overlay = null;
            await CloseWindowAsync(overlay);
            throw;
        }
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
