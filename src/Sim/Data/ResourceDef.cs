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

        /// <summary>
        /// Volitelná cesta k ikoně pro HUD (<c>res://…</c>), jinak <c>null</c> –
        /// prezentace pak použije zástupnou ikonu. Údaj JEN pro prezentaci:
        /// simulace ho nepoužívá, není ve stavu ani v hashi.
        /// </summary>
        public string? Icon { get; init; }

        /// <summary>Přečte jednu surovinu ze seznamu <c>resources</c>.</summary>
        internal static ResourceDef Parse(JsonObjectReader reader)
        {
            var resource = new ResourceDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Icon = reader.Has("icon") ? SurfaceDef.ReadTexturePath(reader, "icon", reader.ReadString("icon")) : null,
            };
            reader.EnsureNoUnknownKeys();
            return resource;
        }
    }
}
