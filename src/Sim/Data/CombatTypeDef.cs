namespace Rts.Sim.Data
{
    /// <summary>
    /// Typ útoku nebo typ brnění z <c>data/combat.json</c>
    /// (např. útok <c>pierce</c> = „Průrazný“, brnění <c>heavy</c> = „Těžké“).
    /// </summary>
    public sealed class CombatTypeDef
    {
        /// <summary>Id typu (snake_case).</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Přečte jeden typ ze seznamu <c>attack_types</c> nebo <c>armor_types</c>.</summary>
        internal static CombatTypeDef Parse(JsonObjectReader reader)
        {
            var type = new CombatTypeDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
            };
            reader.EnsureNoUnknownKeys();
            return type;
        }
    }
}
