namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice suroviny z <c>data/resources.json</c> (např. <c>wood</c> = „Dřevo“).
    /// </summary>
    public sealed class ResourceDef
    {
        /// <summary>Id suroviny (snake_case), např. <c>dragonglass</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název, např. „Dračí sklo“.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Přečte jednu surovinu ze seznamu <c>resources</c>.</summary>
        internal static ResourceDef Parse(JsonObjectReader reader)
        {
            var resource = new ResourceDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
            };
            reader.EnsureNoUnknownKeys();
            return resource;
        }
    }
}
