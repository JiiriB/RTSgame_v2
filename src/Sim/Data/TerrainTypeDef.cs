namespace Rts.Sim.Data
{
    /// <summary>
    /// Typ terénu z <c>data/movement.json</c> (např. <c>land</c> = „Souš“).
    /// Herní vrstva mapy ukládá pro každou dlaždici index typu terénu.
    /// </summary>
    public sealed class TerrainTypeDef
    {
        /// <summary>Id typu terénu (snake_case), např. <c>shallow_water</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název, např. „Mělká voda“.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Znak, kterým se terén zapisuje v sekci <c>[terrain]</c> textové mapy
        /// (pravidla viz <see cref="DataFormat.IsValidMapSymbol"/>).
        /// </summary>
        public char Symbol { get; init; }

        /// <summary>Přečte jeden typ terénu ze seznamu <c>terrain_types</c>.</summary>
        internal static TerrainTypeDef Parse(JsonObjectReader reader)
        {
            var terrain = new TerrainTypeDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Symbol = ReadSymbol(reader, "symbol"),
            };
            reader.EnsureNoUnknownKeys();
            return terrain;
        }

        /// <summary>
        /// Přečte znak pro textovou mapu. Společné pro terén i povrchy
        /// (<see cref="SurfaceDef"/>). Při chybě vrátí <c>'\0'</c>.
        /// </summary>
        internal static char ReadSymbol(JsonObjectReader reader, string key)
        {
            string text = reader.ReadString(key);
            if (text.Length == 0)
            {
                return '\0';
            }

            if (!DataFormat.IsValidMapSymbol(text))
            {
                reader.AddError(key, "znak musí být právě jeden viditelný znak ASCII kromě [ a ], nalezeno \"" + text + "\".");
                return '\0';
            }

            return text[0];
        }
    }
}
