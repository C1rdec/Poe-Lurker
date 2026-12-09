using System.Diagnostics;
using PoeLurker.Core.Models;
using Winook;

namespace PoeLurker.Core.Services;

public class WinookService
{
    private KeyboardHook _hook;

    public Task InstallAsync()
    {
        using var process = Process.GetCurrentProcess();
        _hook = new KeyboardHook(process.Id);
        return _hook.InstallAsync();
    }

    public async Task<(KeyCode Key, Modifiers Modifier, bool HasWindowsModifier)> GetNextKeyAsync(CancellationToken cancellationToken)
    {
        var hook = _hook ?? throw new InvalidOperationException("The settings keyboard hook is unavailable.");
        var completion = new TaskCompletionSource<(KeyCode, Modifiers, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pressedKey = KeyCode.None;
        var pressedModifiers = Modifiers.None;
        var windowsKeyDown = false;
        var hasWindowsModifier = false;

        void Handler(object sender, KeyboardMessageEventArgs e)
        {
            var key = (KeyCode)e.KeyValue;
            if (key is KeyCode.LWin or KeyCode.RWin)
            {
                windowsKeyDown = e.Direction == KeyDirection.Down;
            }

            var modifiers = (e.Control ? Modifiers.Control : Modifiers.None)
                | (e.Alt ? Modifiers.Alt : Modifiers.None)
                | (e.Shift ? Modifiers.Shift : Modifiers.None);

            if (e.Direction == KeyDirection.Down)
            {
                if (pressedKey == KeyCode.None && !Hotkey.IsModifierKey(key))
                {
                    pressedKey = key;
                }

                if (pressedKey != KeyCode.None)
                {
                    pressedModifiers |= modifiers;
                    hasWindowsModifier |= windowsKeyDown;
                }
            }
            else if (key == KeyCode.Escape || pressedKey == KeyCode.None || key == pressedKey)
            {
                completion.TrySetResult((key, pressedModifiers | modifiers, hasWindowsModifier || windowsKeyDown));
            }
        }

        hook.MessageReceived += Handler;
        try
        {
            return await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            hook.MessageReceived -= Handler;
        }
    }
}
