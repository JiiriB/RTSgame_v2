namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice rasy z <c>data/races/&lt;rasa&gt;/race.json</c>.
    /// </summary>
    public sealed class RaceDef
    {
        /// <summary>Soubor, ze kterého definice pochází (relativně k <c>data/</c>).</summary>
        public string SourceFile { get; init; } = string.Empty;

        /// <summary>Id rasy = název složky, např. <c>elves</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Krátký popis charakteru rasy (pro menu výběru rasy).</summary>
        public string Description { get; init; } = string.Empty;

        /// <summary>Id hlavní budovy rasy (sklad surovin, výroba stavitelů).</summary>
        public string MainBuilding { get; init; } = string.Empty;

        /// <summary>Id stavitele rasy.</summary>
        public string Builder { get; init; } = string.Empty;

        /// <summary>Přečte <c>race.json</c>; id musí odpovídat názvu složky.</summary>
        internal static RaceDef Parse(JsonObjectReader reader, string sourceFile, string expectedId)
        {
            var race = new RaceDef
            {
                SourceFile = sourceFile,
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Description = reader.ReadString("description"),
                MainBuilding = reader.ReadId("main_building"),
                Builder = reader.ReadId("builder"),
            };

            if (race.Id.Length > 0 && race.Id != expectedId)
            {
                reader.AddError("id", "id \"" + race.Id + "\" neodpovídá složce \"" + expectedId + "\".");
            }

            reader.EnsureNoUnknownKeys();
            return race;
        }
    }
}
