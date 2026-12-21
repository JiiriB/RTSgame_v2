namespace Rts.Game.Logic
{
    /// <summary>
    /// Jeden slot horní lišty surovin (úkol 6.3): surovina, její ikona a množství.
    /// </summary>
    public readonly struct ResourceSlot
    {
        /// <summary>Vytvoří slot.</summary>
        public ResourceSlot(string id, string name, string? iconPath, int amount)
        {
            Id = id;
            Name = name;
            IconPath = iconPath;
            Amount = amount;
        }

        /// <summary>Id suroviny, např. <c>wood</c>.</summary>
        public string Id { get; }

        /// <summary>Název z dat (český, klíč překladu) – pro tooltip.</summary>
        public string Name { get; }

        /// <summary>Cesta k ikoně (<c>res://…</c>), nebo <c>null</c> = zástupná ikona.</summary>
        public string? IconPath { get; }

        /// <summary>Zásoba hráče.</summary>
        public int Amount { get; }
    }
}
