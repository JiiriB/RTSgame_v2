using System.Globalization;
using Godot;

namespace Rts.Game.View
{
    /// <summary>
    /// Vstupní akce prezentace (kamera, ovládání, ladicí panel) a jejich výchozí klávesy.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kód se ptá na AKCE („attack_move“), ne na klávesy („A“) – Godot InputMap
    /// mezi nimi překládá. Přemapování kláves (úkol 6.7) pak jen změní, které
    /// klávesy k akci patří, a kód ovládání se nemění. I tlačítka myši jsou akce.
    /// Výchozí klávesy se přidávají v kódu, ne v <c>project.godot</c>: zápis
    /// událostí kláves v project.godot je dlouhý a nečitelný a takhle jsou
    /// výchozí hodnoty na jednom místě s komentářem.
    /// </para>
    /// <para>
    /// Klávesy jsou FYZICKÉ (<see cref="InputEventKey.PhysicalKeycode"/>) – na české
    /// klávesnici (QWERTZ) jsou na stejném místě jako na anglické; i číslice 1–9
    /// tak fungují bez Shiftu (na české klávesnici jsou na horní řadě „+ěščřžýáí“).
    /// </para>
    /// <para>
    /// Kamera se posouvá jen šipkami (rozhodnuto 12/2026): WASD jsou volné pro příkazy –
    /// A = útok za pohybu (6.2), později S stop apod.
    /// </para>
    /// </remarks>
    public static class InputActions
    {
        /// <summary>Posun kamery doleva (šipka vlevo).</summary>
        public const string CameraLeft = "camera_left";

        /// <summary>Posun kamery doprava (šipka vpravo).</summary>
        public const string CameraRight = "camera_right";

        /// <summary>Posun kamery nahoru = na sever (šipka nahoru).</summary>
        public const string CameraUp = "camera_up";

        /// <summary>Posun kamery dolů = na jih (šipka dolů).</summary>
        public const string CameraDown = "camera_down";

        /// <summary>Zobrazit / skrýt ladicí panel (F3).</summary>
        public const string DebugPanel = "debug_panel";

        /// <summary>Výběr – klik, obdélník, dvojklik (levé tlačítko myši).</summary>
        public const string Select = "select";

        /// <summary>Kontextový příkaz (pravé tlačítko myši).</summary>
        public const string Command = "command";

        /// <summary>Modifikátor „přidat k výběru / odebrat“ (Shift).</summary>
        public const string SelectionAdd = "selection_add";

        /// <summary>Modifikátor „uložit skupinu“ (Ctrl + číslo).</summary>
        public const string GroupAssign = "group_assign";

        /// <summary>Režim útoku za pohybu (A, pak levé tlačítko).</summary>
        public const string AttackMove = "attack_move";

        /// <summary>Režim stavby kasáren (B, pak levé tlačítko). PROVIZORNÍ do nabídky staveb v HUD (6.4).</summary>
        public const string BuildBarracks = "build_barracks";

        /// <summary>Zrušit režim (útok za pohybu, stavba) (Esc).</summary>
        public const string Cancel = "cancel";

        /// <summary>Předpona akcí skupin: „group_1“ až „group_9“.</summary>
        private const string GroupPrefix = "group_";

        /// <summary>Název akce skupiny <paramref name="group"/> (1–9).</summary>
        public static string Group(int group) => GroupPrefix + group.ToString(CultureInfo.InvariantCulture);

        /// <summary>Zaregistruje akce, které v InputMap ještě nejsou (volá se jednou při startu).</summary>
        public static void EnsureDefaults()
        {
            AddKeys(CameraLeft, Key.Left);
            AddKeys(CameraRight, Key.Right);
            AddKeys(CameraUp, Key.Up);
            AddKeys(CameraDown, Key.Down);
            AddKeys(DebugPanel, Key.F3);
            AddMouse(Select, MouseButton.Left);
            AddMouse(Command, MouseButton.Right);
            AddKeys(SelectionAdd, Key.Shift);
            AddKeys(GroupAssign, Key.Ctrl);
            AddKeys(AttackMove, Key.A);
            AddKeys(BuildBarracks, Key.B);
            AddKeys(Cancel, Key.Escape);
            for (int group = 1; group <= Logic.ControlGroups.GroupCount; group++)
            {
                AddKeys(Group(group), Key.Key0 + group);
            }
        }

        private static void AddKeys(string action, params Key[] keys)
        {
            if (InputMap.HasAction(action))
            {
                return;
            }

            InputMap.AddAction(action);
            foreach (Key key in keys)
            {
                InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
            }
        }

        private static void AddMouse(string action, MouseButton button)
        {
            if (InputMap.HasAction(action))
            {
                return;
            }

            InputMap.AddAction(action);
            InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
        }
    }
}
