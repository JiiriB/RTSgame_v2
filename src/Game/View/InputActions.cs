using Godot;

namespace Rts.Game.View
{
    /// <summary>
    /// Vstupní akce prezentace (kamera, ladicí panel) a jejich výchozí klávesy.
    /// </summary>
    /// <remarks>
    /// Kód se ptá na AKCE („camera_left“), ne na klávesy („A“) – Godot InputMap
    /// mezi nimi překládá. Přemapování kláves (úkol 6.7) pak jen změní, které
    /// klávesy k akci patří, a kód kamery se nemění.
    /// Výchozí klávesy se přidávají v kódu, ne v <c>project.godot</c>: zápis
    /// událostí kláves v project.godot je dlouhý a nečitelný a takhle jsou
    /// výchozí hodnoty na jednom místě s komentářem.
    /// WASD jsou FYZICKÉ klávesy (<see cref="InputEventKey.PhysicalKeycode"/>) – na české
    /// klávesnici (QWERTZ) i jinde jsou na stejném místě.
    /// </remarks>
    public static class InputActions
    {
        /// <summary>Posun kamery doleva (A, šipka vlevo).</summary>
        public const string CameraLeft = "camera_left";

        /// <summary>Posun kamery doprava (D, šipka vpravo).</summary>
        public const string CameraRight = "camera_right";

        /// <summary>Posun kamery nahoru = na sever (W, šipka nahoru).</summary>
        public const string CameraUp = "camera_up";

        /// <summary>Posun kamery dolů = na jih (S, šipka dolů).</summary>
        public const string CameraDown = "camera_down";

        /// <summary>Zobrazit / skrýt ladicí panel (F3).</summary>
        public const string DebugPanel = "debug_panel";

        /// <summary>Zaregistruje akce, které v InputMap ještě nejsou (volá se jednou při startu).</summary>
        public static void EnsureDefaults()
        {
            Add(CameraLeft, Key.A, Key.Left);
            Add(CameraRight, Key.D, Key.Right);
            Add(CameraUp, Key.W, Key.Up);
            Add(CameraDown, Key.S, Key.Down);
            Add(DebugPanel, Key.F3);
        }

        private static void Add(string action, params Key[] keys)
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
    }
}
