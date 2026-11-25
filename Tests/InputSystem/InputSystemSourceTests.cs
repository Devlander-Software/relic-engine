using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Devlander.RelicEngine.Tests
{
    // InputSystemSource against simulated devices. This assembly compiles only where com.unity.inputsystem is installed.
    public sealed class InputSystemSourceTests : InputTestFixture
    {
        Keyboard keyboard;
        Mouse mouse;
        Gamepad pad;
        InputSystemSource source;

        public override void Setup()
        {
            base.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            pad = InputSystem.AddDevice<Gamepad>();
            source = new InputSystemSource();
        }

        [Test]
        public void EveryMappedNameExistsInThisInputSystemVersion()
        {
            int keys = 0, buttons = 0;
            foreach (KeyCode code in Enum.GetValues(typeof(KeyCode)))
            {
                string keyName = InputSystemMap.KeyName(code);
                if (keyName != null)
                {
                    Assert.IsTrue(Enum.TryParse(keyName, out Key key) && key != Key.None, $"{code} maps to {keyName}, which isn't a Key");
                    Assert.DoesNotThrow(() => source.GetKey(code), $"{code} ({key})");
                    keys++;
                }

                string buttonName = InputSystemMap.GamepadButtonName(code, out _);
                if (buttonName != null)
                {
                    Assert.IsTrue(Enum.TryParse(buttonName, out GamepadButton _), $"{code} maps to {buttonName}, which isn't a GamepadButton");
                    buttons++;
                }
            }

            Assert.Greater(keys, 100);
            Assert.AreEqual(90, buttons, "JoystickButton0-9, and Button0-9 of Joystick1 to Joystick8");
        }

        [Test]
        public void KeysFollowTheKeyboard()
        {
            Assert.IsFalse(source.GetKey(KeyCode.Space));
            Press(keyboard.spaceKey);
            Assert.IsTrue(source.GetKey(KeyCode.Space));
            Assert.IsTrue(source.GetKeyDown(KeyCode.Space));
            Assert.IsFalse(source.GetKeyUp(KeyCode.Space));

            InputSystem.Update();
            Assert.IsTrue(source.GetKey(KeyCode.Space), "still held an update later");
            Assert.IsFalse(source.GetKeyDown(KeyCode.Space), "but no longer just pressed");

            Release(keyboard.spaceKey);
            Assert.IsFalse(source.GetKey(KeyCode.Space));
            Assert.IsTrue(source.GetKeyUp(KeyCode.Space));

            Press(keyboard[Key.LeftMeta]);
            Assert.IsTrue(source.GetKey(KeyCode.LeftCommand) && source.GetKey(KeyCode.LeftWindows), "one Meta key for Command and Windows");
            Press(keyboard[Key.Digit1]);
            Assert.IsTrue(source.GetKey(KeyCode.Alpha1));
            Press(keyboard[Key.NumpadEnter]);
            Assert.IsTrue(source.GetKey(KeyCode.KeypadEnter));
            Assert.IsFalse(source.GetKey(KeyCode.Return), "Enter and the keypad's Enter are different keys");
            Assert.IsFalse(source.GetKey(KeyCode.None));
            Assert.IsFalse(source.GetKey(KeyCode.Exclaim), "no key of its own");
        }

        [Test]
        public void JoystickButtonsFollowTheStandardGamepadLayout()
        {
            Press(pad.buttonSouth);
            Assert.IsTrue(source.GetKeyDown(KeyCode.JoystickButton0), "A on any gamepad");
            Assert.IsTrue(source.GetKey(KeyCode.Joystick1Button0), "A on the first gamepad");
            Assert.IsFalse(source.GetKey(KeyCode.Joystick2Button0), "there is no second gamepad");
            Assert.IsFalse(source.GetKey(KeyCode.JoystickButton1));

            var second = InputSystem.AddDevice<Gamepad>();
            Press(second.buttonEast);
            Assert.IsTrue(source.GetKey(KeyCode.JoystickButton1));
            Assert.IsTrue(source.GetKey(KeyCode.Joystick2Button1));
            Assert.IsFalse(source.GetKey(KeyCode.Joystick1Button1));

            var layout = new (ButtonControl control, KeyCode key)[]
            {
                (pad.buttonWest, KeyCode.JoystickButton2), (pad.buttonNorth, KeyCode.JoystickButton3),
                (pad.leftShoulder, KeyCode.JoystickButton4), (pad.rightShoulder, KeyCode.JoystickButton5),
                (pad.selectButton, KeyCode.JoystickButton6), (pad.startButton, KeyCode.JoystickButton7),
                (pad.leftStickButton, KeyCode.JoystickButton8), (pad.rightStickButton, KeyCode.JoystickButton9),
            };
            foreach (var (control, key) in layout)
            {
                Assert.IsFalse(source.GetKey(key), key.ToString());
                Press(control);
                Assert.IsTrue(source.GetKeyDown(key), key.ToString());
                Release(control);
                Assert.IsTrue(source.GetKeyUp(key), key.ToString());
            }

            Assert.IsFalse(source.GetKey(KeyCode.JoystickButton10), "no standard meaning");
        }

        [Test]
        public void MouseButtonsMap()
        {
            Press(mouse.leftButton);
            Assert.IsTrue(source.GetKey(KeyCode.Mouse0));
            Press(mouse.backButton);
            Assert.IsTrue(source.GetKey(KeyCode.Mouse3));
            Assert.IsFalse(source.GetKey(KeyCode.Mouse1));
        }

        [Test]
        public void HorizontalAndVerticalReadTheLeftStickPushedFurthest()
        {
            Assert.AreEqual(0f, source.GetAxisRaw("Horizontal"));
            Set(pad.leftStick, new Vector2(0.8f, -0.6f));
            Assert.AreEqual(pad.leftStick.ReadValue().x, source.GetAxisRaw("Horizontal"), 1e-5f);
            Assert.AreEqual(pad.leftStick.ReadValue().y, source.GetAxisRaw("Vertical"), 1e-5f);
            Assert.Less(source.GetAxisRaw("Vertical"), -0.5f, "down is negative, as with the legacy axis");

            var second = InputSystem.AddDevice<Gamepad>();
            Set(second.leftStick, new Vector2(0.3f, 0f));
            Assert.AreEqual(pad.leftStick.ReadValue().x, source.GetAxisRaw("Horizontal"), 1e-5f, "the first stick is pushed further");
            Set(pad.leftStick, Vector2.zero);
            Assert.AreEqual(second.leftStick.ReadValue().x, source.GetAxisRaw("Horizontal"), 1e-5f);
            Assert.Greater(source.GetAxisRaw("Horizontal"), 0f);
        }

        [Test]
        public void OtherAxesAreAddedWithSetAxis()
        {
            Assert.Throws<ArgumentException>(() => source.GetAxisRaw("RightTrigger"), "like a missing Input Manager axis");
            Assert.AreEqual(0f, source.GetAxisRaw(""));

            source.SetAxis("RightTrigger", () => pad.rightTrigger.ReadValue());
            Assert.IsTrue(source.HasAxis("RightTrigger"));
            Set(pad.rightTrigger, 1f);
            Assert.AreEqual(1f, source.GetAxisRaw("RightTrigger"), 1e-5f);

            source.SetAxis("RightTrigger", null);
            Assert.IsFalse(source.HasAxis("RightTrigger"));
            Assert.Throws<ArgumentException>(() => source.GetAxisRaw("RightTrigger"));
        }

        [Test]
        public void InputBindingsWorkThroughIt()
        {
            var bindings = new InputBindings(source);
            bindings.RegisterDefault("Left", KeyCode.A, KeyCode.LeftArrow);
            bindings.RegisterDefault("Right", KeyCode.D, KeyCode.RightArrow);
            bindings.RegisterDefault("Down", KeyCode.S, KeyCode.DownArrow);
            bindings.RegisterDefault("Up", KeyCode.W, KeyCode.UpArrow);
            bindings.RegisterDefault("Attack", KeyCode.J, gamepadButton: KeyCode.JoystickButton2);
            bindings.RegisterDefault("Fire", KeyCode.None, gamepadAxis: "Trigger");

            Press(pad.buttonWest);
            Assert.IsTrue(bindings.WasPressed("Attack"), "X on the gamepad");
            Release(pad.buttonWest);
            Press(keyboard.jKey);
            Assert.IsTrue(bindings.IsHeld("Attack"), "J on the keyboard");

            Press(keyboard.dKey);
            Assert.AreEqual(new Vector2(1f, 0f), bindings.GetMoveVector("Left", "Right", "Down", "Up"));
            Release(keyboard.dKey);
            Set(pad.leftStick, new Vector2(-1f, 0f));
            Assert.AreEqual(-1f, bindings.GetMoveVector("Left", "Right", "Down", "Up").x, 1e-3f, "the stick moves too");
            Assert.IsFalse(bindings.IsHeld("Fire"), "an axis the source doesn't have counts as missing");

            InputSystem.Update();
            Press(keyboard.kKey);
            Assert.IsTrue(bindings.TryCaptureNextKey(out var captured));
            Assert.AreEqual(KeyCode.K, captured);

            InputSystem.Update();
            Press(pad.buttonNorth);
            Assert.IsTrue(bindings.TryCaptureNextKey(out captured));
            Assert.AreEqual(KeyCode.JoystickButton3, captured, "a gamepad button is captured as the any-gamepad code");
        }

        // Like unity-kit's mirrored gamepad: a Gamepad that exists only in the Input System, fed by state events.
        [Test]
        public void AGamepadThatExistsOnlyInTheInputSystemCounts()
        {
            InputSystem.RemoveDevice(pad);
            var mirror = InputSystem.AddDevice<Gamepad>("Mirrored Pad");
            InputSystem.QueueStateEvent(mirror, new GamepadState(GamepadButton.South) { leftStick = new Vector2(0f, 1f) });
            InputSystem.Update();

            Assert.IsTrue(source.GetKeyDown(KeyCode.JoystickButton0));
            Assert.Greater(source.GetAxisRaw("Vertical"), 0.9f);
        }

        [Test]
        public void BindingsMadeWithoutASourceReadTheInputSystemWhenTheInputManagerIsOff()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            Assert.AreSame(UnityInputSource.Instance, InputBindings.CreateDefaultSource(), "with Both, legacy Input stays the default");
#else
            var bindings = new InputBindings();
            Assert.IsInstanceOf<InputSystemSource>(bindings.Source);
            bindings.RegisterDefault("Jump", KeyCode.Space);
            Press(keyboard.spaceKey);
            Assert.IsTrue(bindings.WasPressed("Jump"));
#endif
        }
    }
}
