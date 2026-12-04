using System;
using System.Collections.Generic;
using UnityEngine;
#if RELIC_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace Devlander.RelicEngine
{
    /// <summary>
    /// How InputBindings' KeyCodes map onto the Input System's keyboard, mouse and standard gamepad. The tables are
    /// plain names, so they compile, and can be tested, in projects without the Input System package.
    /// </summary>
    public static class InputSystemMap
    {
        // The standard gamepad layout behind JoystickButton0-9, matching InputBindings.FormatKey's labels:
        // A, B, X, Y, LB, RB, Back, Start, L3, R3.
        static readonly string[] StandardButtons =
        {
            "South", "East", "West", "North", "LeftShoulder", "RightShoulder", "Select", "Start", "LeftStick", "RightStick",
        };

        /// <summary>
        /// The Input System Key name for a keyboard KeyCode ("A", "Digit1", "LeftShift", "Enter"), or null. Characters
        /// typed with Shift (Exclaim, Plus, Colon...) and a few legacy codes (Clear, Help, SysReq, Break) have no key
        /// of their own.
        /// </summary>
        public static string KeyName(KeyCode key)
        {
            if (key >= KeyCode.A && key <= KeyCode.Z) return key.ToString();
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return "Digit" + (key - KeyCode.Alpha0);
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return "Numpad" + (key - KeyCode.Keypad0);

            switch (key)
            {
                case KeyCode.Space: return "Space";
                case KeyCode.Return: return "Enter";
                case KeyCode.Tab: return "Tab";
                case KeyCode.Backspace: return "Backspace";
                case KeyCode.Escape: return "Escape";
                case KeyCode.Delete: return "Delete";
                case KeyCode.Insert: return "Insert";
                case KeyCode.Home: return "Home";
                case KeyCode.End: return "End";
                case KeyCode.PageUp: return "PageUp";
                case KeyCode.PageDown: return "PageDown";
                case KeyCode.UpArrow: return "UpArrow";
                case KeyCode.DownArrow: return "DownArrow";
                case KeyCode.LeftArrow: return "LeftArrow";
                case KeyCode.RightArrow: return "RightArrow";
                case KeyCode.LeftShift: return "LeftShift";
                case KeyCode.RightShift: return "RightShift";
                case KeyCode.LeftControl: return "LeftCtrl";
                case KeyCode.RightControl: return "RightCtrl";
                case KeyCode.LeftAlt: return "LeftAlt";
                case KeyCode.RightAlt: return "RightAlt";
                case KeyCode.AltGr: return "AltGr";
                case KeyCode.LeftMeta:           // also LeftCommand and LeftApple
                case KeyCode.LeftWindows: return "LeftMeta";
                case KeyCode.RightMeta:          // also RightCommand and RightApple
                case KeyCode.RightWindows: return "RightMeta";
                case KeyCode.Menu: return "ContextMenu";
                case KeyCode.CapsLock: return "CapsLock";
                case KeyCode.Numlock: return "NumLock";
                case KeyCode.ScrollLock: return "ScrollLock";
                case KeyCode.Print: return "PrintScreen";
                case KeyCode.Pause: return "Pause";
                case KeyCode.BackQuote: return "Backquote";
                case KeyCode.Quote: return "Quote";
                case KeyCode.Semicolon: return "Semicolon";
                case KeyCode.Comma: return "Comma";
                case KeyCode.Period: return "Period";
                case KeyCode.Slash: return "Slash";
                case KeyCode.Backslash: return "Backslash";
                case KeyCode.LeftBracket: return "LeftBracket";
                case KeyCode.RightBracket: return "RightBracket";
                case KeyCode.Minus: return "Minus";
                case KeyCode.Equals: return "Equals";
                case KeyCode.KeypadEnter: return "NumpadEnter";
                case KeyCode.KeypadPeriod: return "NumpadPeriod";
                case KeyCode.KeypadPlus: return "NumpadPlus";
                case KeyCode.KeypadMinus: return "NumpadMinus";
                case KeyCode.KeypadMultiply: return "NumpadMultiply";
                case KeyCode.KeypadDivide: return "NumpadDivide";
                case KeyCode.KeypadEquals: return "NumpadEquals";
            }

            // F1 to F24. Input System versions before F13 existed skip the higher ones.
            string name = key.ToString();
            return name.Length >= 2 && name[0] == 'F' && char.IsDigit(name[1]) ? name : null;
        }

        /// <summary>
        /// The Input System GamepadButton name for a joystick button, or null. JoystickButton0-9 mean any gamepad
        /// (gamepad is -1); Joystick1Button0-9 to Joystick8Button0-9 mean gamepad 0 to 7, in Gamepad.all order. Buttons
        /// 10-19 have no standard meaning and map to nothing.
        /// </summary>
        public static string GamepadButtonName(KeyCode key, out int gamepad)
        {
            gamepad = -1;
            if (!InputBindings.IsGamepadKey(key)) return null;

            // "JoystickButton3" or "Joystick2Button3".
            string name = key.ToString();
            int button = name.IndexOf("Button", StringComparison.Ordinal);
            if (button < 0 || !int.TryParse(name.Substring(button + 6), out int index)) return null;
            int pad = -1;
            if (button > 8 && !int.TryParse(name.Substring(8, button - 8), out pad)) return null;
            if (index >= StandardButtons.Length) return null;

            gamepad = pad < 0 ? -1 : pad - 1;
            return StandardButtons[index];
        }

        /// <summary>
        /// "Left", "Right", "Middle", "Back" or "Forward" for Mouse0 to Mouse4, or null.
        /// </summary>
        public static string MouseButtonName(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.Mouse0: return "Left";
                case KeyCode.Mouse1: return "Right";
                case KeyCode.Mouse2: return "Middle";
                case KeyCode.Mouse3: return "Back";
                case KeyCode.Mouse4: return "Forward";
                default: return null;
            }
        }
    }

#if RELIC_INPUT_SYSTEM
    /// <summary>
    /// InputBindings' source for projects that use the Input System package (com.unity.inputsystem), including projects
    /// whose Active Input Handling is the Input System only, where UnityEngine.Input throws. It reads the keyboard, the
    /// mouse and every Gamepad, so devices that exist only in the Input System (on-screen controls, virtual or mirrored
    /// gamepads) work too. KeyCodes map through InputSystemMap. "Horizontal" and "Vertical" read the left stick of
    /// whichever gamepad is pushed furthest; add other axes with SetAxis. Presses and releases count per Input System
    /// update, so keep the default update mode (dynamic update) for per-frame results.
    /// </summary>
    public sealed class InputSystemSource : IInputSource
    {
        enum Phase { Held, Down, Up }

        static Dictionary<KeyCode, Key> keys;
        static Dictionary<KeyCode, (GamepadButton button, int pad)> buttons;

        readonly Dictionary<string, Func<float>> axes = new Dictionary<string, Func<float>>(StringComparer.Ordinal);

        /// <summary>
        /// A source with the Horizontal and Vertical axes on the left stick of whichever gamepad is pushed furthest.
        /// </summary>
        public InputSystemSource()
        {
            SetAxis("Horizontal", () => LeftStick().x);
            SetAxis("Vertical", () => LeftStick().y);
        }

        /// <summary>
        /// Whether the key, mouse button or gamepad button the KeyCode stands for is held.
        /// </summary>
        public bool GetKey(KeyCode key) => Read(key, Phase.Held);
        /// <summary>
        /// Whether it was pressed this update.
        /// </summary>
        public bool GetKeyDown(KeyCode key) => Read(key, Phase.Down);
        /// <summary>
        /// Whether it was released this update.
        /// </summary>
        public bool GetKeyUp(KeyCode key) => Read(key, Phase.Up);

        /// <summary>
        /// An axis this source doesn't have throws ArgumentException, as Input.GetAxisRaw does for an axis missing from
        /// the Input Manager. InputBindings then treats the axis as missing.
        /// </summary>
        public float GetAxisRaw(string axisName)
        {
            if (string.IsNullOrEmpty(axisName)) return 0f;
            if (!axes.TryGetValue(axisName, out var read))
            {
                throw new ArgumentException($"InputSystemSource has no axis named '{axisName}'. Add it with SetAxis.", nameof(axisName));
            }

            return read();
        }

        /// <summary>
        /// Adds or replaces a named axis, since the Input System has no Input Manager axes. A null reader removes it.
        /// </summary>
        public void SetAxis(string axisName, Func<float> read)
        {
            if (string.IsNullOrEmpty(axisName)) throw new ArgumentException("Axis name cannot be null or empty.", nameof(axisName));
            if (read == null) axes.Remove(axisName);
            else axes[axisName] = read;
        }

        /// <summary>
        /// Whether this source has the axis (Horizontal, Vertical, or one added with SetAxis).
        /// </summary>
        public bool HasAxis(string axisName) => !string.IsNullOrEmpty(axisName) && axes.ContainsKey(axisName);

        /// <summary>
        /// The left stick of whichever gamepad is pushed furthest, like the legacy joystick axes that read every
        /// joystick.
        /// </summary>
        public static Vector2 LeftStick()
        {
            var best = Vector2.zero;
            var pads = Gamepad.all;
            for (int i = 0; i < pads.Count; i++)
            {
                var value = pads[i].leftStick.ReadValue();
                if (value.sqrMagnitude > best.sqrMagnitude) best = value;
            }

            return best;
        }

        static bool Read(KeyCode key, Phase phase)
        {
            if (key == KeyCode.None) return false;
            BuildTables();

            if (keys.TryGetValue(key, out var k))
            {
                // A keyboard can have fewer keys than the Key enum (F13 to F24 came later), and its indexer throws past the end.
                var keyboard = Keyboard.current;
                return keyboard != null && (int)k <= keyboard.allKeys.Count && Read(keyboard[k], phase);
            }

            if (buttons.TryGetValue(key, out var b))
            {
                var pads = Gamepad.all;
                if (b.pad >= 0) return b.pad < pads.Count && Read(pads[b.pad][b.button], phase);
                for (int i = 0; i < pads.Count; i++)
                {
                    if (Read(pads[i][b.button], phase)) return true;
                }

                return false;
            }

            var mouse = Mouse.current;
            if (mouse == null) return false;
            switch (InputSystemMap.MouseButtonName(key))
            {
                case "Left": return Read(mouse.leftButton, phase);
                case "Right": return Read(mouse.rightButton, phase);
                case "Middle": return Read(mouse.middleButton, phase);
                case "Back": return Read(mouse.backButton, phase);
                case "Forward": return Read(mouse.forwardButton, phase);
                default: return false;
            }
        }

        static bool Read(ButtonControl control, Phase phase)
        {
            if (control == null) return false;
            switch (phase)
            {
                case Phase.Down: return control.wasPressedThisFrame;
                case Phase.Up: return control.wasReleasedThisFrame;
                default: return control.isPressed;
            }
        }

        // KeyCode to Key and GamepadButton, built once from InputSystemMap. Names this Input System version lacks are skipped.
        static void BuildTables()
        {
            if (keys != null) return;
            var keyTable = new Dictionary<KeyCode, Key>();
            var buttonTable = new Dictionary<KeyCode, (GamepadButton, int)>();
            foreach (KeyCode code in Enum.GetValues(typeof(KeyCode)))
            {
                string keyName = InputSystemMap.KeyName(code);
                if (keyName != null && Enum.TryParse(keyName, out Key key) && key != Key.None) keyTable[code] = key;

                string buttonName = InputSystemMap.GamepadButtonName(code, out int pad);
                if (buttonName != null && Enum.TryParse(buttonName, out GamepadButton button)) buttonTable[code] = (button, pad);
            }

            buttons = buttonTable;
            keys = keyTable;
        }
    }
#endif
}
