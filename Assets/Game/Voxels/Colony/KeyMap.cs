using System;
using System.Collections.Generic;
using System.Text;

namespace Hearth.Village
{
    /// <summary>What a key can be set to do.</summary>
    public enum GameAction : byte
    {
        City, Citizens, Build, Place, Zones, Trades, Neighbours, Diary,
        Follow, Chop, Mine, Stockpile, Field, Ladder,
        Pause, Speed1, Speed2, Speed3,
        LayerDown, LayerUp, Surface,
        Names, BuildingView, Rotate,
        CameraForward, CameraBack, CameraLeft, CameraRight, TurnLeft, TurnRight,
        Defense,
        /// <summary>Half speed (0.5x).</summary>
        SpeedHalf,
        /// <summary>H2-1: the camera from the village to each outpost in turn.</summary>
        OutpostCamera,
        /// <summary>EXTRA-4: recolhe e abre o minimapa.</summary>
        Minimap,
    }

    /// <summary>
    /// Which key does what, kept as the Input System's key names ("C", "Digit1", "LeftBracket")
    /// so it can be tested and saved here; the client reads the keys. Changing a key to one in
    /// use swaps the two, and says which action it took the key from.
    /// </summary>
    public sealed class KeyMap
    {
        public static readonly int Count = Enum.GetValues(typeof(GameAction)).Length;

        static readonly Dictionary<GameAction, string> Defaults = new Dictionary<GameAction, string>
        {
            { GameAction.City, "I" }, { GameAction.Citizens, "C" }, { GameAction.Build, "B" }, { GameAction.Place, "P" },
            { GameAction.Zones, "Z" }, { GameAction.Trades, "K" }, { GameAction.Neighbours, "T" }, { GameAction.Diary, "J" },
            { GameAction.Follow, "G" }, { GameAction.Chop, "H" }, { GameAction.Mine, "M" }, { GameAction.Stockpile, "O" },
            { GameAction.Field, "F" }, { GameAction.Ladder, "L" },
            { GameAction.Pause, "Digit1" }, { GameAction.SpeedHalf, "Digit2" }, { GameAction.Speed1, "Digit3" }, { GameAction.Speed2, "Digit4" },
            { GameAction.Speed3, "Digit5" },
            { GameAction.LayerDown, "LeftBracket" }, { GameAction.LayerUp, "RightBracket" }, { GameAction.Surface, "Backslash" },
            { GameAction.Names, "N" }, { GameAction.BuildingView, "V" }, { GameAction.Rotate, "R" },
            { GameAction.CameraForward, "W" }, { GameAction.CameraBack, "S" }, { GameAction.CameraLeft, "A" }, { GameAction.CameraRight, "D" },
            { GameAction.TurnLeft, "Q" }, { GameAction.TurnRight, "E" },
            { GameAction.Defense, "U" },
            { GameAction.OutpostCamera, "F2" },
            { GameAction.Minimap, "X" },
        };

        readonly Dictionary<GameAction, string> _keys = new Dictionary<GameAction, string>(Defaults);

        public static string Label(GameAction action) => action switch
        {
            GameAction.City => "Cidade",
            GameAction.Citizens => "Moradores",
            GameAction.Build => "Construir",
            GameAction.Place => "Colocar",
            GameAction.Zones => "Zonas",
            GameAction.Trades => "Ofícios",
            GameAction.Neighbours => "Vizinhos",
            GameAction.Diary => "Diário",
            GameAction.Follow => "Seguir o aldeão",
            GameAction.Chop => "Cortar árvores",
            GameAction.Mine => "Minerar",
            GameAction.Stockpile => "Estoque",
            GameAction.Field => "Plantação",
            GameAction.Ladder => "Escada",
            GameAction.Pause => "Pausa",
            GameAction.Speed1 => "Velocidade 1×",
            GameAction.Speed2 => "Velocidade 2×",
            GameAction.Speed3 => "Velocidade 3×",
            GameAction.SpeedHalf => "Velocidade 0,5×",
            GameAction.LayerDown => "Descer a camada",
            GameAction.LayerUp => "Subir a camada",
            GameAction.Surface => "Voltar à superfície",
            GameAction.Names => "Mostrar todos os nomes",
            GameAction.BuildingView => "Vista das casas",
            GameAction.Rotate => "Girar o objeto",
            GameAction.CameraForward => "Câmera: frente",
            GameAction.CameraBack => "Câmera: trás",
            GameAction.CameraLeft => "Câmera: esquerda",
            GameAction.CameraRight => "Câmera: direita",
            GameAction.TurnLeft => "Câmera: girar à esquerda",
            GameAction.Defense => "Defesa",
            GameAction.OutpostCamera => "Câmera: vila e postos",
            GameAction.Minimap => "Minimapa",
            _ => "Câmera: girar à direita",
        };

        /// <summary>How a key name shows on a button: "1" for Digit1, "[" for LeftBracket.</summary>
        public static string KeyLabel(string key)
        {
            if (string.IsNullOrEmpty(key)) return "—";
            if (key.StartsWith("Digit", StringComparison.Ordinal)) return key.Substring(5);
            if (key.StartsWith("Numpad", StringComparison.Ordinal)) return "Num " + key.Substring(6);
            return key switch
            {
                "LeftBracket" => "[", "RightBracket" => "]", "Backslash" => "\\", "Slash" => "/", "Semicolon" => ";",
                "Quote" => "'", "Comma" => ",", "Period" => ".", "Minus" => "-", "Equals" => "=", "Backquote" => "`",
                "Space" => "Espaço", "Tab" => "Tab", "Enter" => "Enter", "Backspace" => "Backspace",
                "UpArrow" => "↑", "DownArrow" => "↓", "LeftArrow" => "←", "RightArrow" => "→",
                _ => key,
            };
        }

        public string Get(GameAction action) => _keys.TryGetValue(action, out string k) ? k : Defaults[action];

        public string LabelOf(GameAction action) => KeyLabel(Get(action));

        /// <summary>Set a key. If another action used it, the two swap keys and that action is returned.</summary>
        public GameAction? Set(GameAction action, string key)
        {
            GameAction? taken = null;
            foreach (var pair in _keys)
                if (pair.Key != action && pair.Value == key) { taken = pair.Key; break; }
            if (taken.HasValue) _keys[taken.Value] = Get(action);
            _keys[action] = key;
            return taken;
        }

        public void Reset()
        {
            _keys.Clear();
            foreach (var pair in Defaults) _keys[pair.Key] = pair.Value;
        }

        /// <summary>The changes from the defaults as text, for the preferences ("Citizens=N;Names=C").</summary>
        public string Save()
        {
            var sb = new StringBuilder();
            foreach (var pair in _keys)
            {
                if (Defaults[pair.Key] == pair.Value) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(pair.Key).Append('=').Append(pair.Value);
            }
            return sb.ToString();
        }

        /// <summary>Read the preferences text; anything unknown is left at its default.</summary>
        public static KeyMap Load(string text)
        {
            var map = new KeyMap();
            if (string.IsNullOrEmpty(text)) return map;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0 || eq == part.Length - 1) continue;
                if (Enum.TryParse(part.Substring(0, eq), out GameAction action) && Enum.IsDefined(typeof(GameAction), action))
                    map._keys[action] = part.Substring(eq + 1);
            }
            return map;
        }
    }
}
