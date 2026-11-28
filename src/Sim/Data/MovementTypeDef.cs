namespace Rts.Sim.Data
{
    /// <summary>
    /// Způsob pohybu z <c>data/movement.json</c> (např. <c>naval</c> = „Vodní“).
    /// Každá jednotka má jeden způsob pohybu (<see cref="UnitDef.MovementType"/>).
    /// </summary>
    public sealed class MovementTypeDef
    {
        /// <summary>Id způsobu pohybu (snake_case), např. <c>hybrid</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název, např. „Hybridní“.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// True = jednotky hledají cestu po mřížce a pro tento způsob pohybu
        /// se předpočítají oblasti dosažitelnosti. False = letí přímo
        /// (létající jednotky, CLAUDE.md sekce 4).
        /// </summary>
        public bool UsesPathfinding { get; init; }

        /// <summary>Přečte jeden způsob pohybu ze seznamu <c>movement_types</c>.</summary>
        internal static MovementTypeDef Parse(JsonObjectReader reader)
        {
            var movement = new MovementTypeDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                UsesPathfinding = reader.ReadBool("uses_pathfinding"),
            };
            reader.EnsureNoUnknownKeys();
            return movement;
        }
    }
}
