using System;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Povrch terénu z <c>data/surfaces.json</c> (tráva, poušť, sníh…) –
    /// údaj JEN pro prezentaci. Simulace povrchy nezná: „poušť zpomaluje“
    /// by byl nový typ terénu v <c>movement.json</c>, ne povrch (CLAUDE.md, sekce 4).
    /// </summary>
    public sealed class SurfaceDef
    {
        /// <summary>Prefix cest k souborům projektu Godot.</summary>
        private const string GodotResourcePrefix = "res://";

        /// <summary>Id povrchu (snake_case), např. <c>grass</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název, např. „Tráva“.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Znak v sekci <c>[visual.surface]</c> textové mapy.</summary>
        public char Symbol { get; init; }

        /// <summary>
        /// Zástupná barva „#RRGGBB“ – minimapa a vykreslení, dokud nejsou textury.
        /// </summary>
        public string Color { get; init; } = string.Empty;

        /// <summary>Cesta k textuře barvy (<c>res://…</c>) pro splatmap shader.</summary>
        public string AlbedoTexture { get; init; } = string.Empty;

        /// <summary>Volitelná cesta k normálové mapě (<c>res://…</c>), jinak <c>null</c>.</summary>
        public string? NormalTexture { get; init; }

        /// <summary>Přečte jeden povrch ze seznamu <c>surfaces</c>.</summary>
        internal static SurfaceDef Parse(JsonObjectReader reader)
        {
            string id = reader.ReadId("id");
            string name = reader.ReadString("name");
            char symbol = TerrainTypeDef.ReadSymbol(reader, "symbol");
            string color = reader.ReadString("color");
            if (color.Length > 0 && !VisualDef.IsHexColor(color))
            {
                reader.AddError("color", "barva musí mít tvar \"#RRGGBB\" (např. \"#5E9E45\").");
            }

            string albedo = string.Empty;
            string? normal = null;
            JsonObjectReader? textures = reader.ReadObject("textures");
            if (textures != null)
            {
                albedo = ReadTexturePath(textures, "albedo", textures.ReadString("albedo"));
                normal = textures.Has("normal") ? ReadTexturePath(textures, "normal", textures.ReadString("normal")) : null;
                textures.EnsureNoUnknownKeys();
            }

            reader.EnsureNoUnknownKeys();
            return new SurfaceDef
            {
                Id = id,
                Name = name,
                Symbol = symbol,
                Color = color,
                AlbedoTexture = albedo,
                NormalTexture = normal,
            };
        }

        /// <summary>
        /// Ověří, že cesta k textuře míří do projektu Godot (<c>res://</c>).
        /// Sdílí ji i <see cref="ResourceDef"/> (ikona suroviny).
        /// </summary>
        internal static string ReadTexturePath(JsonObjectReader reader, string key, string path)
        {
            if (path.Length > 0 && !path.StartsWith(GodotResourcePrefix, StringComparison.Ordinal))
            {
                reader.AddError(key, "cesta k textuře musí začínat \"res://\".");
            }

            return path;
        }
    }
}
