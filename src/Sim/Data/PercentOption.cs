namespace Rts.Sim.Data
{
    /// <summary>
    /// Jedna volba nastavení zápasu vyjádřená procentem, např. bohatost
    /// surovin „nízká = 50 %“ (<c>data/match.json</c>).
    /// </summary>
    public sealed class PercentOption
    {
        /// <summary>Id volby (snake_case), např. <c>low</c>. Ukládá se do nastavení zápasu.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název (menu).</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Násobitel v procentech (100 = beze změny).</summary>
        public int Percent { get; init; }

        /// <summary>Přečte jednu volbu.</summary>
        internal static PercentOption Parse(JsonObjectReader reader)
        {
            var option = new PercentOption
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Percent = reader.ReadInt("percent", 1, DataLimits.MaxPercent),
            };
            reader.EnsureNoUnknownKeys();
            return option;
        }
    }
}
