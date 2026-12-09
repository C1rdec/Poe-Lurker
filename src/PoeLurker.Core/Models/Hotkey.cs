//-----------------------------------------------------------------------
// <copyright file="Hotkey.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Models;

using System;
using Winook;

/// <summary>
/// Represents a hotkey.
/// </summary>
public sealed class Hotkey
{
    #region Fields

    private Action<KeyboardMessageEventArgs> _callback;
    private KeyCode _registeredKeycode;
    private Modifiers _registeredModifier;
    private bool _isHoldHotkey;
    private KeyboardHook _hook;

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the modifier.
    /// </summary>
    public Modifiers Modifier { get; set; }

    /// <summary>
    /// Gets or sets the key code.
    /// </summary>
    public KeyCode KeyCode { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Determines whether this instance is defined.
    /// </summary>
    /// <returns>
    ///   <c>true</c> if this instance is defined; otherwise, <c>false</c>.
    /// </returns>
    public bool IsDefined()
    {
        return KeyCode != KeyCode.None;
    }

    public static bool IsModifierKey(KeyCode key) => key is
        KeyCode.ShiftKey or KeyCode.LShiftKey or KeyCode.RShiftKey or
        KeyCode.ControlKey or KeyCode.LControlKey or KeyCode.RControlKey or
        KeyCode.Menu or KeyCode.LMenu or KeyCode.RMenu or KeyCode.LWin or KeyCode.RWin;

    public static string GetAssignmentError(KeyCode key, Modifiers modifier)
    {
        if (IsModifierKey(key))
        {
            return "Press a regular key with an optional Ctrl, Alt, or Shift modifier.";
        }

        if (modifier is not (Modifiers.None or Modifiers.Control or Modifiers.Alt or Modifiers.Shift))
        {
            return "Use one modifier from Ctrl, Alt, and Shift.";
        }

        if (key == KeyCode.Delete && modifier == Modifiers.None)
        {
            return "Delete by itself is reserved for item deletion.";
        }

        if (!Enum.IsDefined(key) || key is KeyCode.None or KeyCode.Escape or KeyCode.LButton or KeyCode.RButton
            or KeyCode.MButton or KeyCode.XButton1 or KeyCode.XButton2 or KeyCode.ProcessKey or KeyCode.Packet)
        {
            return "Choose a regular keyboard key.";
        }

        return null;
    }

    /// <summary>
    /// Determines whether this instance is hooked.
    /// </summary>
    /// <returns>
    ///   <c>true</c> if this instance is hooked; otherwise, <c>false</c>.
    /// </returns>
    public bool IsHooked()
    {
        return _registeredKeycode != KeyCode.None;
    }

    /// <summary>
    /// Installs the specified hook.
    /// </summary>
    /// <param name="hook">The hook.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="hold">if set to <c>true</c> [hold].</param>
    public void Install(KeyboardHook hook, Action<KeyboardMessageEventArgs> handler, bool hold = false)
    {
        if (!IsDefined() || handler == null)
        {
            return;
        }

        hook.AddHandler(KeyCode, Modifier, KeyDirection.Up, KeyboardHandler);

        if (hold)
        {
            hook.AddHandler(KeyCode, Modifier, KeyDirection.Down, KeyboardHandler);
        }

        _hook = hook;
        _callback = handler;
        _registeredKeycode = KeyCode;
        _registeredModifier = Modifier;
        _isHoldHotkey = hold;
    }

    /// <summary>
    /// Uninstalls the specified hook.
    /// </summary>
    public void Uninstall()
    {
        if (!IsHooked() || _callback == null || _hook == null)
        {
            return;
        }

        _hook.RemoveHandler(_registeredKeycode, _registeredModifier, KeyDirection.Up, KeyboardHandler);

        if (_isHoldHotkey)
        {
            _hook.RemoveHandler(_registeredKeycode, _registeredModifier, KeyDirection.Down, KeyboardHandler);
        }

        _hook = null;
        _callback = null;
        _isHoldHotkey = false;
        _registeredKeycode = KeyCode.None;
        _registeredModifier = Modifiers.None;
    }

    private void KeyboardHandler(object sender, Winook.KeyboardMessageEventArgs e)
    {
        _callback?.Invoke(e);
    }

    #endregion
}
