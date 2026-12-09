namespace PoeLurker.UI.Services;

using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;
using ProcessLurker;

internal sealed class GameSession : IDisposable
{
    private readonly SimpleContainer _container;
    private readonly int _processId;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    public GameSession(SimpleContainer container, int processId, ItemFilterFiles filterFiles, SettingsService settingsService)
    {
        _container = container;
        _processId = processId;
        Client = new ClientLurker(processId);
        try
        {
            Player = new PlayerService(Client);
            ItemFilter = new ItemFilterService(Player, filterFiles, settingsService, _lifetime.Token);
            _container.RegisterInstance(typeof(PlayerService), null, Player);
            _container.RegisterInstance(typeof(ItemFilterService), null, ItemFilter);
        }
        catch
        {
            Player?.Dispose();
            Client.Dispose();
            _lifetime.Dispose();
            throw;
        }
    }

    public ClientLurker Client { get; }
    public PlayerService Player { get; }
    public ItemFilterService ItemFilter { get; }
    public DockingHelper Docking { get; private set; }
    public KeyboardLurker Keyboard { get; private set; }
    public MouseLurker Mouse { get; private set; }
    private ClipboardLurker Clipboard { get; set; }

    public void Attach(ProcessService process, SettingsService settings, HotkeyService hotkeys)
    {
        Docking = new DockingHelper(_processId, settings);
        var commands = new PoeKeyboardHelper(_processId);
        Keyboard = new KeyboardLurker(_processId, settings, hotkeys, commands);
        Mouse = new MouseLurker(_processId, settings);
        Clipboard = new ClipboardLurker(commands, settings);
        ItemFilter.ApplyInGameAsync = commands.ItemFilter;

        _container.RegisterInstance(typeof(ProcessService), null, process);
        _container.RegisterInstance(typeof(ClientLurker), null, Client);
        _container.RegisterInstance(typeof(DockingHelper), null, Docking);
        _container.RegisterInstance(typeof(PoeKeyboardHelper), null, commands);
        _container.RegisterInstance(typeof(KeyboardLurker), null, Keyboard);
        _container.RegisterInstance(typeof(MouseLurker), null, Mouse);
        _container.RegisterInstance(typeof(ClipboardLurker), null, Clipboard);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
        ItemFilter.ApplyInGameAsync = null;
        _container.UnregisterHandler<ItemFilterService>();
        _container.UnregisterHandler<PlayerService>();
        _container.UnregisterHandler<ProcessService>();
        _container.UnregisterHandler<ClientLurker>();
        _container.UnregisterHandler<DockingHelper>();
        _container.UnregisterHandler<PoeKeyboardHelper>();
        _container.UnregisterHandler<KeyboardLurker>();
        _container.UnregisterHandler<MouseLurker>();
        _container.UnregisterHandler<ClipboardLurker>();

        Clipboard?.Dispose();
        Mouse?.Dispose();
        Keyboard?.Dispose();
        Docking?.Dispose();
        Player.Dispose();
        Client.Dispose();
        _lifetime.Dispose();
    }
}
