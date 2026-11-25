using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    public class InputBindingsTests
    {
        // Keys and axes the test sets. An axis that isn't set throws, as Unity's Input does for an axis it doesn't have.
        sealed class FakeInput : IInputSource
        {
            public readonly HashSet<KeyCode> Held = new HashSet<KeyCode>();
            public readonly HashSet<KeyCode> Down = new HashSet<KeyCode>();
            public readonly HashSet<KeyCode> Up = new HashSet<KeyCode>();
            public readonly Dictionary<string, float> Axes = new Dictionary<string, float>();
            public int AxisReads;

            public bool GetKey(KeyCode key) => Held.Contains(key);
            public bool GetKeyDown(KeyCode key) => Down.Contains(key);
            public bool GetKeyUp(KeyCode key) => Up.Contains(key);

            public float GetAxisRaw(string axisName)
            {
                AxisReads++;
                if (Axes.TryGetValue(axisName, out float value)) return value;
                throw new ArgumentException($"Input Axis {axisName} is not setup.");
            }
        }

        FakeInput input;
        InputBindings bindings;

        [SetUp]
        public void SetUp()
        {
            input = new FakeInput();
            input.Axes["Horizontal"] = 0f;
            input.Axes["Vertical"] = 0f;
            bindings = new InputBindings(input);
            bindings.RegisterDefault("Left", KeyCode.A, KeyCode.LeftArrow);
            bindings.RegisterDefault("Right", KeyCode.D, KeyCode.RightArrow);
            bindings.RegisterDefault("Down", KeyCode.S, KeyCode.DownArrow);
            bindings.RegisterDefault("Up", KeyCode.W, KeyCode.UpArrow);
            bindings.RegisterDefault("Attack", KeyCode.J, gamepadButton: KeyCode.JoystickButton2);
            bindings.RegisterDefault("Fire", KeyCode.None, gamepadAxis: "Trigger", axisThreshold: 0.5f);
            bindings.RegisterDefault("Duck", KeyCode.None, gamepadAxis: "Vertical", axisThreshold: -0.5f);
        }

        Vector2 Move() => bindings.GetMoveVector("Left", "Right", "Down", "Up");

        [Test]
        public void AnyBoundKeyOrButtonDrivesTheAction()
        {
            Assert.IsFalse(bindings.IsHeld("Attack"));
            input.Held.Add(KeyCode.JoystickButton2);
            Assert.IsTrue(bindings.IsHeld("Attack"), "gamepad button");
            input.Held.Clear();
            input.Held.Add(KeyCode.J);
            Assert.IsTrue(bindings.IsHeld("Attack"), "keyboard key");
            Assert.IsTrue(bindings.AnyHeld("Left", "Attack"));

            input.Down.Add(KeyCode.LeftArrow);
            Assert.IsTrue(bindings.WasPressed("Left"), "the secondary key counts");
            Assert.IsTrue(bindings.AnyPressed("Attack", "Left"));
            input.Up.Add(KeyCode.J);
            Assert.IsTrue(bindings.WasReleased("Attack"));

            Assert.IsFalse(bindings.IsHeld("NoSuchAction"));
            Assert.IsFalse(bindings.WasPressed(null));
        }

        [Test]
        public void AxisBindingsUseTheirThresholdAndReportEdges()
        {
            input.Axes["Trigger"] = 0f;
            bindings.StepAxisEdges();
            Assert.IsFalse(bindings.IsHeld("Fire"));

            input.Axes["Trigger"] = 0.8f;
            bindings.StepAxisEdges();
            Assert.IsTrue(bindings.IsHeld("Fire"));
            Assert.IsTrue(bindings.WasPressed("Fire"));
            Assert.IsFalse(bindings.WasReleased("Fire"));

            input.Axes["Trigger"] = 0.1f;
            bindings.StepAxisEdges();
            Assert.IsTrue(bindings.WasReleased("Fire"));
            Assert.IsFalse(bindings.WasPressed("Fire"));

            input.Axes["Vertical"] = -0.7f;
            Assert.IsTrue(bindings.IsHeld("Duck"), "a negative threshold means at or below it");
            input.Axes["Vertical"] = -0.2f;
            Assert.IsFalse(bindings.IsHeld("Duck"));
        }

        [Test]
        public void AMissingAxisReadsAsZeroAndIsOnlyTriedOnce()
        {
            bindings.RegisterDefault("Brake", KeyCode.None, gamepadAxis: "NoSuchAxis");
            Assert.IsFalse(bindings.IsHeld("Brake"));
            int reads = input.AxisReads;
            Assert.IsFalse(bindings.IsHeld("Brake"));
            Assert.AreEqual(reads, input.AxisReads, "a missing axis isn't asked for again");
        }

        [Test]
        public void MovementUsesKeysThenTheDefaultAxesUntilMovementIsRemapped()
        {
            input.Held.Add(KeyCode.D);
            Assert.AreEqual(new Vector2(1f, 0f), Move());
            input.Held.Add(KeyCode.W);
            Assert.AreEqual(new Vector2(1f, 1f), Move());
            input.Held.Clear();

            input.Axes["Horizontal"] = -0.7f;
            input.Axes["Vertical"] = 0.1f;
            Assert.AreEqual(new Vector2(-0.7f, 0f), Move(), "the stick fills in; inside the deadzone counts as zero");

            bindings.RebindPrimary("Left", KeyCode.H);
            Assert.AreEqual(Vector2.zero, Move(), "once movement is remapped, the default axes no longer move the hero");
            input.Held.Add(KeyCode.H);
            Assert.AreEqual(new Vector2(-1f, 0f), Move());
        }

        [Test]
        public void RebindingResettingAndClearing()
        {
            int changes = 0;
            bindings.Changed += () => changes++;
            Assert.IsFalse(bindings.IsCustomized("Attack"));

            bindings.RebindGamepad("Attack", KeyCode.JoystickButton0);
            Assert.IsTrue(bindings.IsCustomized("Attack"));
            bindings.ResetToDefaults();
            Assert.IsFalse(bindings.IsCustomized("Attack"));
            Assert.AreEqual(2, changes, "rebinding and resetting both raise Changed");

            bindings.ClearBinding("Attack");
            input.Held.Add(KeyCode.J);
            Assert.IsFalse(bindings.IsHeld("Attack"), "a cleared action listens to nothing");
            Assert.IsTrue(bindings.IsCustomized("Attack"));
        }

        [Test]
        public void BindingsRoundTripThroughJson()
        {
            bindings.RebindPrimary("Attack", KeyCode.K);
            bindings.RebindGamepadAxis("Fire", "RightTrigger", 0.3f);
            string json = bindings.ToJson();

            var restored = new InputBindings(input);
            restored.RegisterDefault("Attack", KeyCode.J, gamepadButton: KeyCode.JoystickButton2);
            restored.RegisterDefault("Fire", KeyCode.None, gamepadAxis: "Trigger", axisThreshold: 0.5f);
            Assert.IsTrue(restored.LoadFromJson(json));
            Assert.IsTrue(restored.TryGet("Attack", out var attack));
            Assert.AreEqual(KeyCode.K, attack.primary);
            Assert.AreEqual(KeyCode.JoystickButton2, attack.gamepadButton);
            Assert.IsTrue(restored.TryGet("Fire", out var fire));
            Assert.AreEqual("RightTrigger", fire.gamepadAxis);
            Assert.AreEqual(0.3f, fire.axisThreshold, 1e-5f);
            Assert.IsTrue(restored.IsCustomized("Attack"));

            Assert.IsFalse(restored.LoadFromJson(""));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("couldn't parse"));
            Assert.IsFalse(restored.LoadFromJson("{ not json"));
            Assert.IsTrue(restored.TryGet("Attack", out attack));
            Assert.AreEqual(KeyCode.K, attack.primary, "a failed load leaves the bindings alone");
        }

        [Test]
        public void LabelsForHudHints()
        {
            Assert.AreEqual("3", InputBindings.FormatKey(KeyCode.Alpha3));
            Assert.AreEqual("Shift", InputBindings.FormatKey(KeyCode.RightShift));
            Assert.AreEqual("A", InputBindings.FormatKey(KeyCode.JoystickButton0));
            Assert.AreEqual("F", InputBindings.FormatKey(KeyCode.F));
            Assert.AreEqual("", InputBindings.FormatKey(KeyCode.None));
            Assert.IsTrue(InputBindings.IsGamepadKey(KeyCode.Joystick2Button5));
            Assert.IsFalse(InputBindings.IsGamepadKey(KeyCode.Space));

            Assert.AreEqual("J", bindings.GetLabel("Attack"));
            Assert.AreEqual("X", bindings.GetLabel("Attack", preferGamepad: true));
            Assert.AreEqual("A / Left", bindings.GetCombinedLabel("Left"));
            Assert.AreEqual("J / X", bindings.GetCombinedLabel("Attack", includeGamepad: true));
            Assert.AreEqual("WASD", bindings.GetMoveLabel("Up", "Down", "Left", "Right"));
            Assert.AreEqual("Trigger", bindings.GetLabel("Fire"), "an axis-only action shows the axis name");
            Assert.AreEqual("", bindings.GetLabel("NoSuchAction"));

            bindings.Bind("Attack", KeyCode.J, customLabel: "Swing");
            Assert.AreEqual("Swing", bindings.GetLabel("Attack"));
            Assert.AreEqual("Swing", bindings.GetCombinedLabel("Attack"));
        }

        [Test]
        public void ANewSourceGetsAnotherTryAtAxesTheOldOneLacked()
        {
            bindings.RegisterDefault("Turbo", KeyCode.None, gamepadAxis: "Turbo");
            Assert.IsFalse(bindings.IsHeld("Turbo"), "the fake source has no Turbo axis");

            var other = new FakeInput();
            other.Axes["Turbo"] = 1f;
            bindings.Source = other;
            Assert.IsTrue(bindings.IsHeld("Turbo"));

#if ENABLE_LEGACY_INPUT_MANAGER
            bindings.Source = null;
            Assert.AreSame(UnityInputSource.Instance, bindings.Source, "no source means the default one");
#endif
        }

        [Test]
        public void TheDefaultSourceFollowsActiveInputHandling()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            // The Input Manager is on ("Input Manager (Old)" or "Both"), so legacy Input stays the default.
            Assert.AreSame(UnityInputSource.Instance, InputBindings.CreateDefaultSource());
            Assert.AreSame(UnityInputSource.Instance, new InputBindings().Source);
#else
            // The Input System-only case is covered by Devlander.RelicEngine.Tests.InputSystem.
            Assert.AreNotSame(UnityInputSource.Instance, InputBindings.CreateDefaultSource());
#endif
        }

        [Test]
        public void InputSystemMapNamesKeyboardKeys()
        {
            var expected = new Dictionary<KeyCode, string>
            {
                [KeyCode.A] = "A", [KeyCode.F] = "F", [KeyCode.Z] = "Z",
                [KeyCode.Alpha0] = "Digit0", [KeyCode.Alpha9] = "Digit9", [KeyCode.Keypad5] = "Numpad5",
                [KeyCode.Space] = "Space", [KeyCode.Return] = "Enter", [KeyCode.KeypadEnter] = "NumpadEnter",
                [KeyCode.Escape] = "Escape", [KeyCode.Tab] = "Tab", [KeyCode.Backspace] = "Backspace",
                [KeyCode.UpArrow] = "UpArrow", [KeyCode.LeftArrow] = "LeftArrow",
                [KeyCode.LeftShift] = "LeftShift", [KeyCode.RightControl] = "RightCtrl", [KeyCode.LeftAlt] = "LeftAlt",
                [KeyCode.AltGr] = "AltGr", [KeyCode.LeftCommand] = "LeftMeta", [KeyCode.LeftWindows] = "LeftMeta",
                [KeyCode.RightApple] = "RightMeta", [KeyCode.RightWindows] = "RightMeta", [KeyCode.Menu] = "ContextMenu",
                [KeyCode.Numlock] = "NumLock", [KeyCode.Print] = "PrintScreen", [KeyCode.BackQuote] = "Backquote",
                [KeyCode.LeftBracket] = "LeftBracket", [KeyCode.Equals] = "Equals", [KeyCode.KeypadDivide] = "NumpadDivide",
                [KeyCode.F1] = "F1", [KeyCode.F12] = "F12", [KeyCode.F15] = "F15", [KeyCode.F24] = "F24",
            };
            foreach (var pair in expected)
            {
                Assert.AreEqual(pair.Value, InputSystemMap.KeyName(pair.Key), pair.Key.ToString());
            }

            // Shifted characters and a few legacy codes have no key of their own; mouse and joystick codes aren't keys.
            foreach (var key in new[]
                     {
                         KeyCode.None, KeyCode.Exclaim, KeyCode.Plus, KeyCode.Colon, KeyCode.Tilde, KeyCode.Clear,
                         KeyCode.Help, KeyCode.SysReq, KeyCode.Break, KeyCode.WheelUp, KeyCode.Mouse0, KeyCode.JoystickButton0,
                         KeyCode.Joystick3Button1,
                     })
            {
                Assert.IsNull(InputSystemMap.KeyName(key), key.ToString());
            }

            // A typical game's keys all map.
            foreach (var key in new[]
                     {
                         KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow,
                         KeyCode.RightArrow, KeyCode.Space, KeyCode.Return, KeyCode.Escape, KeyCode.Tab, KeyCode.LeftShift,
                     })
            {
                Assert.IsNotNull(InputSystemMap.KeyName(key), key.ToString());
            }

            // Only the Windows and Meta keys share a name; every other mapped key has its own.
            var byName = new Dictionary<string, HashSet<int>>();
            foreach (KeyCode code in Enum.GetValues(typeof(KeyCode)))
            {
                string name = InputSystemMap.KeyName(code);
                if (name == null) continue;
                if (!byName.TryGetValue(name, out var codes)) byName[name] = codes = new HashSet<int>();
                codes.Add((int)code);
            }

            foreach (var pair in byName)
            {
                int allowed = pair.Key == "LeftMeta" || pair.Key == "RightMeta" ? 2 : 1;
                Assert.AreEqual(allowed, pair.Value.Count, $"keys named {pair.Key}");
            }
        }

        [Test]
        public void InputSystemMapNamesStandardGamepadButtons()
        {
            string[] standard = { "South", "East", "West", "North", "LeftShoulder", "RightShoulder", "Select", "Start", "LeftStick", "RightStick" };
            string[] labels = { "A", "B", "X", "Y", "LB", "RB", "Back", "Start", "L3", "R3" };
            for (int button = 0; button < 10; button++)
            {
                var any = (KeyCode)Enum.Parse(typeof(KeyCode), $"JoystickButton{button}");
                Assert.AreEqual(standard[button], InputSystemMap.GamepadButtonName(any, out int pad), any.ToString());
                Assert.AreEqual(-1, pad, "JoystickButton codes mean any gamepad");
                Assert.AreEqual(labels[button], InputBindings.FormatKey(any), "HUD labels don't change");

                for (int joystick = 1; joystick <= 8; joystick++)
                {
                    var one = (KeyCode)Enum.Parse(typeof(KeyCode), $"Joystick{joystick}Button{button}");
                    Assert.AreEqual(standard[button], InputSystemMap.GamepadButtonName(one, out pad), one.ToString());
                    Assert.AreEqual(joystick - 1, pad, one.ToString());
                }
            }

            foreach (var key in new[] { KeyCode.JoystickButton10, KeyCode.JoystickButton19, KeyCode.Joystick3Button12, KeyCode.Space, KeyCode.Mouse0 })
            {
                Assert.IsNull(InputSystemMap.GamepadButtonName(key, out int pad), key.ToString());
                Assert.AreEqual(-1, pad);
            }
        }

        [Test]
        public void InputSystemMapNamesMouseButtons()
        {
            Assert.AreEqual("Left", InputSystemMap.MouseButtonName(KeyCode.Mouse0));
            Assert.AreEqual("Right", InputSystemMap.MouseButtonName(KeyCode.Mouse1));
            Assert.AreEqual("Middle", InputSystemMap.MouseButtonName(KeyCode.Mouse2));
            Assert.AreEqual("Back", InputSystemMap.MouseButtonName(KeyCode.Mouse3));
            Assert.AreEqual("Forward", InputSystemMap.MouseButtonName(KeyCode.Mouse4));
            Assert.IsNull(InputSystemMap.MouseButtonName(KeyCode.Mouse5));
            Assert.IsNull(InputSystemMap.MouseButtonName(KeyCode.Mouse6));
            Assert.IsNull(InputSystemMap.MouseButtonName(KeyCode.A));
        }
    }
}
