using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria
{
    public enum GameAction
    {
        Primary, Core, Skill1, Skill2, Skill3, Dodge, Potion, Interact, PvPToggle, Chat,
        Inventory, Talents, Map, Season, Settings
    }

    /// <summary>
    /// Rebindable input layer on top of the Input System (GDD Table 2.1). Keyboard keys are stored as Key enum values,
    /// mouse buttons as codes 1000+ (1000 = LMB, 1001 = RMB, 1002 = MMB). Gamepad has a fixed twin-stick layout.
    /// </summary>
    public static class InputMap
    {
        public const int MouseBase = 1000;
        public static bool Blocked;          // true when chat/text field focused
        public static bool MenuOpen;         // true when a modal panel is open (blocks combat input, not movement)

        public static Dictionary<GameAction, int> DefaultBindings()
        {
            return new Dictionary<GameAction, int>
            {
                { GameAction.Primary, MouseBase + 0 },
                { GameAction.Core, MouseBase + 1 },
                { GameAction.Skill1, (int)Key.Q },
                { GameAction.Skill2, (int)Key.E },
                { GameAction.Skill3, (int)Key.R },
                { GameAction.Dodge, (int)Key.Space },
                { GameAction.Potion, (int)Key.F },
                { GameAction.Interact, (int)Key.G },
                { GameAction.PvPToggle, (int)Key.P },
                { GameAction.Chat, (int)Key.Enter },
                { GameAction.Inventory, (int)Key.I },
                { GameAction.Talents, (int)Key.K },
                { GameAction.Map, (int)Key.M },
                { GameAction.Season, (int)Key.J },
                { GameAction.Settings, (int)Key.Escape },
            };
        }

        public static string ActionLabel(GameAction a)
        {
            switch (a)
            {
                case GameAction.Primary: return "Primary Attack";
                case GameAction.Core: return "Core Skill";
                case GameAction.Skill1: return "Active Skill 1";
                case GameAction.Skill2: return "Active Skill 2";
                case GameAction.Skill3: return "Hybrid Skill";
                case GameAction.Dodge: return "Dodge / Dash";
                case GameAction.Potion: return "Health Potion";
                case GameAction.Interact: return "Interact / Loot";
                case GameAction.PvPToggle: return "PvP Flag (Alt + key)";
                case GameAction.Chat: return "Open / Send Chat";
                case GameAction.Inventory: return "Inventory";
                case GameAction.Talents: return "Skill Tree";
                case GameAction.Map: return "Map";
                case GameAction.Season: return "Faction & Season";
                case GameAction.Settings: return "Settings";
            }
            return a.ToString();
        }

        public static string CodeName(int code)
        {
            if (code >= MouseBase)
            {
                int b = code - MouseBase;
                return b == 0 ? "LMB" : b == 1 ? "RMB" : "MMB";
            }
            var k = (Key)code;
            switch (k)
            {
                case Key.Space: return "Space";
                case Key.Enter: return "Enter";
                case Key.Escape: return "ESC";
                case Key.LeftShift: return "LShift";
                case Key.Digit1: return "1";
                case Key.Digit2: return "2";
                case Key.Digit3: return "3";
                case Key.Digit4: return "4";
            }
            return k.ToString();
        }

        static int Code(GameAction a)
        {
            var s = Game.I != null ? Game.I.settings : null;
            if (s == null) return DefaultBindings()[a];
            return s.GetBinding(a);
        }

        static bool CodeHeld(int code)
        {
            if (code >= MouseBase)
            {
                var m = Mouse.current;
                int b = code - MouseBase;
                if (b == 0 && Pointer.current != null && Pointer.current.press.isPressed) return true; // pen / touch / mouse
                if (m == null) return false;
                return b == 0 ? m.leftButton.isPressed : b == 1 ? m.rightButton.isPressed : m.middleButton.isPressed;
            }
            var kb = Keyboard.current;
            if (kb == null || code <= 0) return false;
            var kc = kb[(Key)code];
            return kc != null && kc.isPressed;
        }

        static bool CodeDown(int code)
        {
            if (code >= MouseBase)
            {
                var m = Mouse.current;
                int b = code - MouseBase;
                if (b == 0 && Pointer.current != null && Pointer.current.press.wasPressedThisFrame) return true;
                if (m == null) return false;
                return b == 0 ? m.leftButton.wasPressedThisFrame : b == 1 ? m.rightButton.wasPressedThisFrame : m.middleButton.wasPressedThisFrame;
            }
            var kb = Keyboard.current;
            if (kb == null || code <= 0) return false;
            var kc = kb[(Key)code];
            return kc != null && kc.wasPressedThisFrame;
        }

        static ButtonControlRef PadButton(GameAction a)
        {
            var g = Gamepad.current;
            if (g == null) return null;
            switch (a)
            {
                case GameAction.Primary: return new ButtonControlRef(g.rightTrigger);
                case GameAction.Core: return new ButtonControlRef(g.leftTrigger);
                case GameAction.Skill1: return new ButtonControlRef(g.buttonWest);
                case GameAction.Skill2: return new ButtonControlRef(g.buttonNorth);
                case GameAction.Skill3: return new ButtonControlRef(g.buttonEast);
                case GameAction.Dodge: return new ButtonControlRef(g.buttonSouth);
                case GameAction.Potion: return new ButtonControlRef(g.dpad.up);
                case GameAction.Interact: return new ButtonControlRef(g.dpad.down);
                case GameAction.PvPToggle: return new ButtonControlRef(g.selectButton);
                case GameAction.Settings: return new ButtonControlRef(g.startButton);
            }
            return null;
        }

        class ButtonControlRef
        {
            public readonly UnityEngine.InputSystem.Controls.ButtonControl c;
            public ButtonControlRef(UnityEngine.InputSystem.Controls.ButtonControl b) { c = b; }
        }

        static bool AltHeld()
        {
            var kb = Keyboard.current;
            return kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
        }

        public static bool Held(GameAction a)
        {
            if (Blocked) return false;
            if (CodeHeld(Code(a))) return a != GameAction.PvPToggle || AltHeld();
            var p = PadButton(a);
            return p != null && p.c.isPressed;
        }

        public static bool Down(GameAction a)
        {
            if (Blocked && a != GameAction.Chat && a != GameAction.Settings) return false;
            int code = Code(a);
            if (CodeDown(code))
            {
                if (a == GameAction.PvPToggle) return AltHeld();
                return true;
            }
            // GDD: "1 / F" for potion - Digit1 is a fixed secondary binding.
            if (a == GameAction.Potion && CodeDown((int)Key.Digit1)) return true;
            var p = PadButton(a);
            return p != null && p.c.wasPressedThisFrame;
        }

        public static bool KeyDown(Key k)
        {
            var kb = Keyboard.current;
            return kb != null && kb[k].wasPressedThisFrame;
        }

        /// <summary>8-directional normalized movement vector (WASD or left stick with deadzone).</summary>
        public static Vector2 Move()
        {
            if (Blocked) return Vector2.zero;
            Vector2 v = Vector2.zero;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1;
            }
            var g = Gamepad.current;
            if (g != null && v == Vector2.zero)
            {
                var s = g.leftStick.ReadValue();
                float dz = Game.I != null ? Game.I.settings.deadzone : 0.15f;
                if (s.magnitude > dz) v = s;
            }
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }

        public static bool UsingGamepadAim(out Vector2 aim)
        {
            aim = Vector2.zero;
            var g = Gamepad.current;
            if (g == null) return false;
            var s = g.rightStick.ReadValue();
            float dz = Game.I != null ? Game.I.settings.deadzone : 0.15f;
            if (s.magnitude <= dz) return false;
            aim = s;
            return true;
        }

        public static Vector2 MouseScreen()
        {
            var pt = Pointer.current;
            if (pt != null) return pt.position.ReadValue();
            var m = Mouse.current;
            return m != null ? m.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        /// <summary>Polls for any key/mouse press, used by the rebind UI. Returns -1 if nothing pressed.</summary>
        public static int PollAnyCode()
        {
            var m = Mouse.current;
            if (m != null)
            {
                if (m.leftButton.wasPressedThisFrame) return MouseBase;
                if (m.rightButton.wasPressedThisFrame) return MouseBase + 1;
                if (m.middleButton.wasPressedThisFrame) return MouseBase + 2;
            }
            var kb = Keyboard.current;
            if (kb == null) return -1;
            foreach (var k in kb.allKeys)
            {
                if (k != null && k.wasPressedThisFrame) return (int)k.keyCode;
            }
            return -1;
        }
    }
}
