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
    private ItemInspectionViewModel _dismissedOverlay;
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
        StopWatchingDismissedOverlay();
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
            StopWatchingDismissedOverlay();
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
                if (e is MouseMessageEventArgs && _settings.AffixLensEnabled && !IsStreaming
                    && _overlay is { IsVisible: true, Inspection.HasItem: true } overlay)
                {
                    StopWatchingDismissedOverlay();
                    overlay.Dismiss();
                    _dismissedOverlay = overlay;
                    _mouse.InspectionItemSelected += OnDismissedItemSelected;
                    return;
                }

                if (e is not MouseMessageEventArgs)
                {
                    StopWatchingDismissedOverlay();
                }

                _overlay?.Dismiss();
            }
        });
    }

    private void StopWatchingDismissedOverlay()
    {
        if (_dismissedOverlay != null)
        {
            _mouse.InspectionItemSelected -= OnDismissedItemSelected;
            _dismissedOverlay = null;
        }
    }

    private void OnDismissedItemSelected(object sender, MouseLurker.InspectionSelectionEventArgs capture) =>
        Execute.OnUIThread(() =>
        {
            capture.AllowItemIdentified = true;
            if (capture.Handled || _disposed || !_settings.AffixLensEnabled || IsStreaming || !_docking.IsWindowInForeground
                || _dismissedOverlay is not { IsVisible: false } dismissed || dismissed != _overlay
                || !dismissed.Inspection.TryRefreshDismissedItem(capture.Item, capture.ClipboardText))
            {
                return;
            }

            capture.Handled = true;
            _ = RunWindowOperationAsync(async () =>
            {
                if (_dismissedOverlay != dismissed || !_settings.AffixLensEnabled || IsStreaming || !_docking.IsWindowInForeground)
                {
                    return;
                }

                StopWatchingDismissedOverlay();
                await CloseWindowAsync(dismissed);
                await OpenOverlayAsync(overlay => overlay.Open(dismissed.IsOnRight), dismissed.Inspection);
            });
        });

    private void OnItemInspected(object sender, (PoeItem Item, string ClipboardText, int X) capture)
        => _ = RunWindowOperationAsync(async () =>
        {
            StopWatchingDismissedOverlay();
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

            StopWatchingDismissedOverlay();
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
                StopWatchingDismissedOverlay();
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
