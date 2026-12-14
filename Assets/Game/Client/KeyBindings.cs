using Hearth.Village;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Hearth.Client
{
    /// <summary>
    /// The player's keys (KeyMap), kept in the preferences, read from the keyboard each frame.
    /// Esc, the arrows, Shift, Ctrl, Alt, Page Up/Down and Home keep their fixed jobs.
    /// </summary>
    public static class KeyBindings
    {
        const string PrefsKey = "aconchego.keys";
        static KeyMap s_map;

        public static KeyMap Map => s_map ??= KeyMap.Load(PlayerPrefs.GetString(PrefsKey, ""));

        public static void Save()
        {
            PlayerPrefs.SetString(PrefsKey, Map.Save());
            PlayerPrefs.Save();
        }

        static KeyControl Control(GameAction action)
        {
            Keyboard k = Keyboard.current;
            if (k == null) return null;
            return System.Enum.TryParse(Map.Get(action), out Key key) && key != Key.None ? k[key] : null;
        }

        /// <summary>(Never while a text box has the keyboard: what is typed is text, not shortcuts.)</summary>
        public static bool Pressed(GameAction action) => !Cozy.Typing && (Control(action)?.wasPressedThisFrame ?? false);

        public static bool Held(GameAction action) => !Cozy.Typing && (Control(action)?.isPressed ?? false);

        /// <summary>The key as shown: "C", "1", "[".</summary>
        public static string Label(GameAction action) => Map.LabelOf(action);

        /// <summary>A key pressed this frame (for changing a binding); Esc and modifiers are left out.</summary>
        public static Key? AnyPressed()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return null;
            foreach (KeyControl c in k.allKeys)
            {
                if (c == null || !c.wasPressedThisFrame) continue;
                Key key = c.keyCode;
                if (key is Key.Escape or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
                    or Key.LeftAlt or Key.RightAlt or Key.LeftMeta or Key.RightMeta) continue;
                return key;
            }
            return null;
        }
    }
}
