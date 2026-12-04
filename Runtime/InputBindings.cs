using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Abstracts Unity's Input polling so gameplay and UI bindings can be tested deterministically or driven by
    /// hardware.
    /// </summary>
    public interface IInputSource
    {
        /// <summary>
        /// Whether the key or button is down this frame.
        /// </summary>
        bool GetKey(KeyCode key);
        /// <summary>
        /// Whether the key or button went down this frame.
        /// </summary>
        bool GetKeyDown(KeyCode key);
        /// <summary>
        /// Whether the key or button came up this frame.
        /// </summary>
        bool GetKeyUp(KeyCode key);
        /// <summary>
        /// An axis value from -1 to 1, with no smoothing.
        /// </summary>
        float GetAxisRaw(string axisName);
    }

    /// <summary>
    /// Unity's legacy Input Manager (UnityEngine.Input). It throws when Active Input Handling is the Input System
    /// package only; InputSystemSource covers that case.
    /// </summary>
    public sealed class UnityInputSource : IInputSource
    {
        /// <summary>
        /// The one instance: the legacy Input Manager has no state of its own.
        /// </summary>
        public static readonly UnityInputSource Instance = new UnityInputSource();

        UnityInputSource() { }

        /// <summary>
        /// Input.GetKey; false for KeyCode.None.
        /// </summary>
        public bool GetKey(KeyCode key) => key != KeyCode.None && Input.GetKey(key);
        /// <summary>
        /// Input.GetKeyDown; false for KeyCode.None.
        /// </summary>
        public bool GetKeyDown(KeyCode key) => key != KeyCode.None && Input.GetKeyDown(key);
        /// <summary>
        /// Input.GetKeyUp; false for KeyCode.None.
        /// </summary>
        public bool GetKeyUp(KeyCode key) => key != KeyCode.None && Input.GetKeyUp(key);
        /// <summary>
        /// Input.GetAxisRaw; 0 for an empty name. It throws for an axis the Input Manager doesn't define, as Input
        /// does.
        /// </summary>
        public float GetAxisRaw(string axisName) => string.IsNullOrEmpty(axisName) ? 0f : Input.GetAxisRaw(axisName);
    }

    /// <summary>
    /// One logical action mapped to primary/secondary keyboard keys, an optional gamepad button, and an optional axis.
    /// </summary>
    [Serializable]
    public sealed class InputActionBinding
    {
        /// <summary>
        /// The action's name, such as "Interact".
        /// </summary>
        public string action = "";
        /// <summary>
        /// The main keyboard key.
        /// </summary>
        public KeyCode primary = KeyCode.None;
        /// <summary>
        /// A second keyboard key, or KeyCode.None.
        /// </summary>
        public KeyCode secondary = KeyCode.None;
        /// <summary>
        /// A gamepad button (a JoystickButton KeyCode), or KeyCode.None.
        /// </summary>
        public KeyCode gamepadButton = KeyCode.None;
        /// <summary>
        /// An axis that also triggers the action past axisThreshold, such as "Vertical". Empty for none.
        /// </summary>
        public string gamepadAxis = "";
        /// <summary>
        /// How far the axis must go to count. Negative thresholds trigger below it, for the axis's negative side.
        /// </summary>
        public float axisThreshold = 0.5f;
        /// <summary>
        /// A HUD label that replaces the one made from the keys. Empty to use the keys.
        /// </summary>
        public string customLabel = "";

        /// <summary>
        /// A copy of this binding.
        /// </summary>
        public InputActionBinding Clone() => new InputActionBinding
        {
            action = action,
            primary = primary,
            secondary = secondary,
            gamepadButton = gamepadButton,
            gamepadAxis = gamepadAxis,
            axisThreshold = axisThreshold,
            customLabel = customLabel,
        };

        /// <summary>
        /// Whether another binding maps the same action to the same keys, button, axis and label.
        /// </summary>
        public bool Matches(InputActionBinding other) =>
            other != null
            && action == other.action
            && primary == other.primary
            && secondary == other.secondary
            && gamepadButton == other.gamepadButton
            && (gamepadAxis ?? "") == (other.gamepadAxis ?? "")
            && Mathf.Approximately(axisThreshold, other.axisThreshold)
            && (customLabel ?? "") == (other.customLabel ?? "");
    }

    /// <summary>
    /// The saved form of a binding table (InputBindings.ToJson and LoadFromJson).
    /// </summary>
    [Serializable]
    public sealed class InputBindingSnapshot
    {
        /// <summary>
        /// Every binding in the table.
        /// </summary>
        public List<InputActionBinding> bindings = new List<InputActionBinding>();
    }

    /// <summary>
    /// Remappable action-to-input table supporting keyboard keys, gamepad buttons, analog axes, and dynamic HUD labels.
    /// </summary>
    public sealed class InputBindings
    {
        struct AxisEdgeState
        {
            /// <summary>
            /// The frame the axis state was last stepped.
            /// </summary>
            public int frame;
            /// <summary>
            /// Whether the axis was past its threshold the frame before.
            /// </summary>
            public bool previous;
            /// <summary>
            /// Whether the axis is past its threshold now.
            /// </summary>
            public bool current;
        }

        static readonly KeyCode[] AllKeyCodes = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        readonly Dictionary<string, InputActionBinding> defaults = new Dictionary<string, InputActionBinding>(StringComparer.Ordinal);
        readonly Dictionary<string, InputActionBinding> active = new Dictionary<string, InputActionBinding>(StringComparer.Ordinal);
        readonly Dictionary<string, AxisEdgeState> axisEdges = new Dictionary<string, AxisEdgeState>(StringComparer.Ordinal);
        readonly HashSet<string> missingAxes = new HashSet<string>(StringComparer.Ordinal);
        IInputSource source;

        /// <summary>
        /// Without a source, uses CreateDefaultSource().
        /// </summary>
        public InputBindings(IInputSource source = null)
        {
            this.source = source ?? CreateDefaultSource();
        }

        /// <summary>
        /// Where key and axis reads come from. Setting null uses CreateDefaultSource(); setting it forgets axis edges
        /// and missing axes.
        /// </summary>
        public IInputSource Source
        {
            get => source;
            set
            {
                source = value ?? CreateDefaultSource();
                axisEdges.Clear();
                missingAxes.Clear();
            }
        }

        /// <summary>
        /// The source for bindings made without one: legacy Input while the project's Active Input Handling includes
        /// the Input Manager ("Input Manager (Old)" or "Both"), otherwise the Input System package's InputSystemSource.
        /// </summary>
        public static IInputSource CreateDefaultSource()
        {
#if ENABLE_LEGACY_INPUT_MANAGER || !RELIC_INPUT_SYSTEM
            return UnityInputSource.Instance;
#else
            return new InputSystemSource();
#endif
        }

        /// <summary>
        /// Raised when a binding changes: bound, rebound, cleared, reset or loaded.
        /// </summary>
        public event Action Changed;

        /// <summary>
        /// Every action's current binding.
        /// </summary>
        public IEnumerable<InputActionBinding> All
        {
            get
            {
                foreach (var pair in active)
                {
                    yield return pair.Value;
                }
            }
        }

        /// <summary>
        /// Registers the baseline default for an action and populates the active table if not already present.
        /// </summary>
        public InputActionBinding RegisterDefault(
            string action,
            KeyCode primary,
            KeyCode secondary = KeyCode.None,
            KeyCode gamepadButton = KeyCode.None,
            string gamepadAxis = null,
            float axisThreshold = 0.5f,
            string customLabel = null)
        {
            if (string.IsNullOrEmpty(action))
            {
                throw new ArgumentException("Action name cannot be null or empty.", nameof(action));
            }

            var def = new InputActionBinding
            {
                action = action,
                primary = primary,
                secondary = secondary,
                gamepadButton = gamepadButton,
                gamepadAxis = gamepadAxis ?? "",
                axisThreshold = Mathf.Approximately(axisThreshold, 0f) ? 0.5f : axisThreshold,
                customLabel = customLabel ?? "",
            };
            defaults[action] = def;
            if (!active.ContainsKey(action))
            {
                active[action] = def.Clone();
            }

            return active[action];
        }

        /// <summary>
        /// Sets an action's current binding outright, replacing the one it had. Defaults (RegisterDefault) stay as they
        /// were.
        /// </summary>
        /// <param name="action">The action's name; it can't be empty.</param>
        /// <param name="primary">The main keyboard key.</param>
        /// <param name="secondary">A second keyboard key.</param>
        /// <param name="gamepadButton">A gamepad button.</param>
        /// <param name="gamepadAxis">An axis that also triggers the action.</param>
        /// <param name="axisThreshold">How far the axis must go; 0 means the default 0.5.</param>
        /// <param name="customLabel">A HUD label to show instead of the keys.</param>
        public void Bind(
            string action,
            KeyCode primary,
            KeyCode secondary = KeyCode.None,
            KeyCode gamepadButton = KeyCode.None,
            string gamepadAxis = null,
            float axisThreshold = 0.5f,
            string customLabel = null)
        {
            if (string.IsNullOrEmpty(action))
            {
                throw new ArgumentException("Action name cannot be null or empty.", nameof(action));
            }

            active[action] = new InputActionBinding
            {
                action = action,
                primary = primary,
                secondary = secondary,
                gamepadButton = gamepadButton,
                gamepadAxis = gamepadAxis ?? "",
                axisThreshold = Mathf.Approximately(axisThreshold, 0f) ? 0.5f : axisThreshold,
                customLabel = customLabel ?? "",
            };
            axisEdges.Remove(action);
            Changed?.Invoke();
        }

        /// <summary>
        /// Changes an action's main key. False if there is no such action.
        /// </summary>
        public bool RebindPrimary(string action, KeyCode key)
        {
            if (!TryGetMutable(action, out var binding)) return false;
            binding.primary = key;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Changes an action's second key. False if there is no such action.
        /// </summary>
        public bool RebindSecondary(string action, KeyCode key)
        {
            if (!TryGetMutable(action, out var binding)) return false;
            binding.secondary = key;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Changes an action's gamepad button. False if there is no such action.
        /// </summary>
        public bool RebindGamepad(string action, KeyCode gamepadButton)
        {
            if (!TryGetMutable(action, out var binding)) return false;
            binding.gamepadButton = gamepadButton;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Changes the axis that triggers an action and how far it must go. False if there is no such action.
        /// </summary>
        public bool RebindGamepadAxis(string action, string axisName, float threshold = 0.5f)
        {
            if (!TryGetMutable(action, out var binding)) return false;
            binding.gamepadAxis = axisName ?? "";
            binding.axisThreshold = Mathf.Approximately(threshold, 0f) ? 0.5f : threshold;
            axisEdges.Remove(action);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Unbinds an action's keys, button and axis, keeping the action. False if there is no such action.
        /// </summary>
        public bool ClearBinding(string action)
        {
            if (!TryGetMutable(action, out var binding)) return false;
            binding.primary = KeyCode.None;
            binding.secondary = KeyCode.None;
            binding.gamepadButton = KeyCode.None;
            binding.gamepadAxis = "";
            axisEdges.Remove(action);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Puts every action back to its default binding (RegisterDefault). Actions without a default are dropped.
        /// </summary>
        public void ResetToDefaults()
        {
            active.Clear();
            axisEdges.Clear();
            foreach (var pair in defaults)
            {
                active[pair.Key] = pair.Value.Clone();
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// An action's current binding. False, with null, for an empty name or an unknown action.
        /// </summary>
        public bool TryGet(string action, out InputActionBinding binding)
        {
            if (string.IsNullOrEmpty(action))
            {
                binding = null;
                return false;
            }

            return active.TryGetValue(action, out binding);
        }

        /// <summary>
        /// Whether an action's binding differs from its default (or it has no default).
        /// </summary>
        public bool IsCustomized(string action)
        {
            if (string.IsNullOrEmpty(action) || !active.TryGetValue(action, out var current)) return false;
            return !defaults.TryGetValue(action, out var def) || !current.Matches(def);
        }

        /// <summary>
        /// Whether any of the action's keys, its gamepad button or its axis is held this frame.
        /// </summary>
        public bool IsHeld(string action)
        {
            if (!TryGet(action, out var b)) return false;
            return source.GetKey(b.primary)
                   || source.GetKey(b.secondary)
                   || source.GetKey(b.gamepadButton)
                   || IsAxisActive(b);
        }

        /// <summary>
        /// Whether the action started this frame: a key or button went down, or its axis crossed the threshold.
        /// </summary>
        public bool WasPressed(string action)
        {
            if (!TryGet(action, out var b)) return false;
            if (source.GetKeyDown(b.primary) || source.GetKeyDown(b.secondary) || source.GetKeyDown(b.gamepadButton))
            {
                return true;
            }

            return StepAxisEdge(b, out bool prev, out bool curr) && !prev && curr;
        }

        /// <summary>
        /// Whether the action ended this frame: a key or button came up, or its axis fell back past the threshold.
        /// </summary>
        public bool WasReleased(string action)
        {
            if (!TryGet(action, out var b)) return false;
            if (source.GetKeyUp(b.primary) || source.GetKeyUp(b.secondary) || source.GetKeyUp(b.gamepadButton))
            {
                return true;
            }

            return StepAxisEdge(b, out bool prev, out bool curr) && prev && !curr;
        }

        /// <summary>
        /// Whether any of the actions is held.
        /// </summary>
        public bool AnyHeld(params string[] actions)
        {
            if (actions == null) return false;
            for (int i = 0; i < actions.Length; i++)
            {
                if (IsHeld(actions[i])) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether any of the actions was pressed this frame.
        /// </summary>
        public bool AnyPressed(params string[] actions)
        {
            if (actions == null) return false;
            for (int i = 0; i < actions.Length; i++)
            {
                if (WasPressed(actions[i])) return true;
            }

            return false;
        }

        /// <summary>
        /// Forces axis edge tracking to advance immediately (useful when a test mutates a mock input source within one
        /// frame).
        /// </summary>
        public void StepAxisEdges()
        {
            foreach (var pair in active)
            {
                var b = pair.Value;
                if (string.IsNullOrEmpty(b.gamepadAxis)) continue;
                bool activeNow = IsAxisActive(b);
                axisEdges.TryGetValue(b.action, out var state);
                axisEdges[b.action] = new AxisEdgeState
                {
                    frame = Time.frameCount,
                    previous = state.current,
                    current = activeNow,
                };
            }
        }

        /// <summary>
        /// Reads 2D movement from directional bindings, falling back to Unity's Horizontal/Vertical axes (gamepad stick
        /// &amp; default WASD/Arrows) unless any movement direction has been remapped away from its default.
        /// </summary>
        public Vector2 GetMoveVector(
            string leftAction,
            string rightAction,
            string downAction,
            string upAction,
            string horizontalAxis = "Horizontal",
            string verticalAxis = "Vertical",
            float deadzone = 0.2f)
        {
            float dx = (IsHeld(rightAction) ? 1f : 0f) - (IsHeld(leftAction) ? 1f : 0f);
            float dy = (IsHeld(upAction) ? 1f : 0f) - (IsHeld(downAction) ? 1f : 0f);

            bool customMove = IsCustomized(leftAction) || IsCustomized(rightAction)
                              || IsCustomized(downAction) || IsCustomized(upAction);

            if (!customMove)
            {
                if (Mathf.Abs(dx) < 0.01f)
                {
                    float ax = SafeGetAxisRaw(horizontalAxis);
                    if (Mathf.Abs(ax) >= deadzone) dx = ax;
                }

                if (Mathf.Abs(dy) < 0.01f)
                {
                    float ay = SafeGetAxisRaw(verticalAxis);
                    if (Mathf.Abs(ay) >= deadzone) dy = ay;
                }
            }

            return new Vector2(Mathf.Clamp(dx, -1f, 1f), Mathf.Clamp(dy, -1f, 1f));
        }

        /// <summary>
        /// The action's HUD label: its custom label, else its main key, second key, gamepad button or axis name, in
        /// that order (the gamepad button first with preferGamepad). Empty for an unknown action.
        /// </summary>
        public string GetLabel(string action, bool preferGamepad = false)
        {
            if (!TryGet(action, out var b)) return "";
            if (!string.IsNullOrEmpty(b.customLabel)) return b.customLabel;
            if (preferGamepad && b.gamepadButton != KeyCode.None) return FormatKey(b.gamepadButton);
            if (b.primary != KeyCode.None) return FormatKey(b.primary);
            if (b.secondary != KeyCode.None) return FormatKey(b.secondary);
            if (b.gamepadButton != KeyCode.None) return FormatKey(b.gamepadButton);
            return string.IsNullOrEmpty(b.gamepadAxis) ? "" : b.gamepadAxis;
        }

        /// <summary>
        /// Every key of the action, such as "E / Space" (and the gamepad button with includeGamepad), or its custom
        /// label.
        /// </summary>
        public string GetCombinedLabel(string action, string separator = " / ", bool includeGamepad = false)
        {
            if (!TryGet(action, out var b)) return "";
            if (!string.IsNullOrEmpty(b.customLabel)) return b.customLabel;

            var parts = new List<string>(3);
            AddUniqueLabel(parts, FormatKey(b.primary));
            AddUniqueLabel(parts, FormatKey(b.secondary));
            if (includeGamepad)
            {
                AddUniqueLabel(parts, FormatKey(b.gamepadButton));
            }

            return string.Join(separator ?? " / ", parts);
        }

        /// <summary>
        /// A label for four movement actions: "WASD" for the default keys, otherwise their four labels joined by
        /// slashes.
        /// </summary>
        public string GetMoveLabel(string upAction, string downAction, string leftAction, string rightAction)
        {
            string u = GetLabel(upAction);
            string l = GetLabel(leftAction);
            string d = GetLabel(downAction);
            string r = GetLabel(rightAction);
            if (u == "W" && l == "A" && d == "S" && r == "D")
            {
                return "WASD";
            }

            return $"{u}/{l}/{d}/{r}";
        }

        /// <summary>
        /// Captures the next pressed key (for interactive rebinding screens).
        /// </summary>
        public bool TryCaptureNextKey(out KeyCode key, bool includeGamepad = true, bool includeMouse = false)
        {
            for (int i = 0; i < AllKeyCodes.Length; i++)
            {
                var candidate = AllKeyCodes[i];
                if (candidate == KeyCode.None) continue;
                if (!includeMouse && candidate >= KeyCode.Mouse0 && candidate <= KeyCode.Mouse6) continue;
                if (!includeGamepad && IsGamepadKey(candidate)) continue;
                if (source.GetKeyDown(candidate))
                {
                    key = candidate;
                    return true;
                }
            }

            key = KeyCode.None;
            return false;
        }

        /// <summary>
        /// Captures the next pressed key or gamepad button and rebinds the action (or cancels on cancelKey). Returns
        /// true once a key press has been handled (either rebound or cancelled).
        /// </summary>
        public bool TryRebindFromNextKey(
            string action,
            out KeyCode captured,
            out bool cancelled,
            KeyCode cancelKey = KeyCode.Escape,
            bool includeGamepad = true,
            bool includeMouse = false)
        {
            cancelled = false;
            if (string.IsNullOrEmpty(action) || !TryCaptureNextKey(out captured, includeGamepad, includeMouse))
            {
                captured = KeyCode.None;
                return false;
            }

            if (cancelKey != KeyCode.None && captured == cancelKey)
            {
                cancelled = true;
                return true;
            }

            if (IsGamepadKey(captured))
            {
                RebindGamepad(action, captured);
            }
            else
            {
                RebindPrimary(action, captured);
            }

            return true;
        }

        /// <summary>
        /// The current bindings as JSON (an InputBindingSnapshot), for saving.
        /// </summary>
        public string ToJson(bool prettyPrint = true)
        {
            var snapshot = new InputBindingSnapshot();
            foreach (var pair in active)
            {
                snapshot.bindings.Add(pair.Value.Clone());
            }

            return JsonUtility.ToJson(snapshot, prettyPrint);
        }

        /// <summary>
        /// Replaces the bindings of the actions a saved snapshot lists, leaving the others. False, with a warning for
        /// bad JSON, when nothing was loaded.
        /// </summary>
        public bool LoadFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                var snapshot = JsonUtility.FromJson<InputBindingSnapshot>(json);
                if (snapshot == null || snapshot.bindings == null) return false;
                for (int i = 0; i < snapshot.bindings.Count; i++)
                {
                    var b = snapshot.bindings[i];
                    if (b == null || string.IsNullOrEmpty(b.action)) continue;
                    active[b.action] = b.Clone();
                }

                axisEdges.Clear();
                Changed?.Invoke();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"InputBindings: couldn't parse bindings JSON: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Whether a KeyCode is a gamepad button (JoystickButton0 to Joystick8Button19).
        /// </summary>
        public static bool IsGamepadKey(KeyCode key) =>
            key >= KeyCode.JoystickButton0 && key <= KeyCode.Joystick8Button19;

        /// <summary>
        /// A short HUD name for a key, such as "Shift", "Space" or "A". Empty for KeyCode.None.
        /// </summary>
        public static string FormatKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.None: return "";
                case KeyCode.LeftShift:
                case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftControl:
                case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt: return "Alt";
                case KeyCode.Return:
                case KeyCode.KeypadEnter: return "Enter";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Space: return "Space";
                case KeyCode.Tab: return "Tab";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.JoystickButton0: return "A";
                case KeyCode.JoystickButton1: return "B";
                case KeyCode.JoystickButton2: return "X";
                case KeyCode.JoystickButton3: return "Y";
                case KeyCode.JoystickButton4: return "LB";
                case KeyCode.JoystickButton5: return "RB";
                case KeyCode.JoystickButton6: return "Back";
                case KeyCode.JoystickButton7: return "Start";
                case KeyCode.JoystickButton8: return "L3";
                case KeyCode.JoystickButton9: return "R3";
            }

            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
            {
                return ((int)(key - KeyCode.Alpha0)).ToString();
            }

            return key.ToString();
        }

        bool TryGetMutable(string action, out InputActionBinding binding)
        {
            if (string.IsNullOrEmpty(action))
            {
                binding = null;
                return false;
            }

            if (!active.TryGetValue(action, out binding))
            {
                binding = new InputActionBinding { action = action };
                active[action] = binding;
            }

            return true;
        }

        bool IsAxisActive(InputActionBinding b)
        {
            if (string.IsNullOrEmpty(b.gamepadAxis)) return false;
            float value = SafeGetAxisRaw(b.gamepadAxis);
            return b.axisThreshold >= 0f ? value >= b.axisThreshold : value <= b.axisThreshold;
        }

        bool StepAxisEdge(InputActionBinding b, out bool previous, out bool current)
        {
            if (string.IsNullOrEmpty(b.gamepadAxis))
            {
                previous = false;
                current = false;
                return false;
            }

            int frame = Time.frameCount;
            if (axisEdges.TryGetValue(b.action, out var state) && state.frame == frame)
            {
                previous = state.previous;
                current = state.current;
                return true;
            }

            bool activeNow = IsAxisActive(b);
            previous = state.current;
            current = activeNow;
            axisEdges[b.action] = new AxisEdgeState
            {
                frame = frame,
                previous = previous,
                current = current,
            };
            return true;
        }

        float SafeGetAxisRaw(string axisName)
        {
            if (string.IsNullOrEmpty(axisName) || missingAxes.Contains(axisName)) return 0f;
            try
            {
                return source.GetAxisRaw(axisName);
            }
            catch (ArgumentException)
            {
                missingAxes.Add(axisName);
                return 0f;
            }
        }

        static void AddUniqueLabel(List<string> list, string label)
        {
            if (!string.IsNullOrEmpty(label) && !list.Contains(label))
            {
                list.Add(label);
            }
        }
    }
}
