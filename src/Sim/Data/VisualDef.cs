using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Vzhled jednotky nebo budovy – údaj JEN pro prezentaci (Godot).
    /// Simulace ho nečte; načítá se tu jen proto, aby se validoval spolu
    /// s ostatními daty (překlep v barvě se ukáže při startu, ne až ve hře).
    /// </summary>
    public sealed class VisualDef
    {
        /// <summary>Povolené zástupné tvary (Godot je vykreslí jako primitivní mesh).</summary>
        public static readonly IReadOnlyList<string> AllowedShapes = new[] { "box", "capsule", "cylinder", "sphere" };

        /// <summary>Prefix cest k souborům projektu Godot.</summary>
        private const string GodotResourcePrefix = "res://";

        /// <summary>Délka zápisu barvy „#RRGGBB“.</summary>
        private const int ColorTextLength = 7;

        /// <summary>Nejdelší zkratka na zástupném portrétu (víc se do malé ikony nevejde).</summary>
        public const int MaxLabelLength = 3;

        /// <summary>Zástupný tvar: <c>box</c>, <c>capsule</c>, <c>cylinder</c> nebo <c>sphere</c>.</summary>
        public string Shape { get; init; } = string.Empty;

        /// <summary>Barva zástupného tvaru ve tvaru „#RRGGBB“.</summary>
        public string Color { get; init; } = string.Empty;

        /// <summary>
        /// Volitelná cesta ke scéně modelu (<c>res://…</c>). Když chybí,
        /// zobrazí se zástupný tvar.
        /// </summary>
        public string? Scene { get; init; }

        /// <summary>
        /// Volitelná zkratka na zástupném portrétu v HUD (úkol 6.4), nejvýš
        /// <see cref="MaxLabelLength"/> znaky, např. „Stř“. Když chybí, prezentace
        /// použije iniciály názvu. Z názvu se zkratka spolehlivě odvodit nedá
        /// („Elfí střelec“ i „Elfí stavitel“ = „ES“), proto je v datech.
        /// </summary>
        public string? Label { get; init; }

        /// <summary>Přečte objekt <c>visual</c>.</summary>
        internal static VisualDef Parse(JsonObjectReader reader)
        {
            var visual = new VisualDef
            {
                Shape = reader.ReadString("shape"),
                Color = reader.ReadString("color"),
                Scene = reader.ReadOptionalString("scene"),
                Label = reader.ReadOptionalString("label"),
            };

            if (visual.Label != null && (visual.Label.Length == 0 || visual.Label.Length > MaxLabelLength))
            {
                reader.AddError("label", "zkratka portrétu musí mít 1 až " + MaxLabelLength + " znaky.");
            }

            bool shapeKnown = false;
            foreach (string shape in AllowedShapes)
            {
                shapeKnown |= string.Equals(shape, visual.Shape, StringComparison.Ordinal);
            }

            if (visual.Shape.Length > 0 && !shapeKnown)
            {
                reader.AddError("shape", "neznámý tvar \"" + visual.Shape + "\", povoleno: " + string.Join(", ", AllowedShapes) + ".");
            }

            if (visual.Color.Length > 0 && !IsHexColor(visual.Color))
            {
                reader.AddError("color", "barva musí mít tvar \"#RRGGBB\" (např. \"#3A8F3A\").");
            }

            if (visual.Scene != null && !visual.Scene.StartsWith(GodotResourcePrefix, StringComparison.Ordinal))
            {
                reader.AddError("scene", "cesta ke scéně musí začínat \"res://\".");
            }

            reader.EnsureNoUnknownKeys();
            return visual;
        }

        /// <summary>True, pokud je text barva ve tvaru „#RRGGBB“ (šestnáctkově). Používá i <see cref="SurfaceDef"/>.</summary>
        internal static bool IsHexColor(string text)
        {
            if (text.Length != ColorTextLength || text[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < text.Length; i++)
            {
                char c = text[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
