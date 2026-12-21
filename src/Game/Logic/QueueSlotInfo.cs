namespace Rts.Game.Logic
{
    /// <summary>
    /// Položka fronty výroby v panelu budovy (úkol 6.4). Klik ji zruší
    /// (<c>CancelProductionCommand</c>, vrací 100 % zaplacené ceny).
    /// </summary>
    public readonly struct QueueSlotInfo
    {
        /// <summary>Vytvoří položku.</summary>
        public QueueSlotInfo(int itemId, string unitName, Portrait portrait, float progress)
        {
            ItemId = itemId;
            UnitName = unitName;
            Portrait = portrait;
            Progress = progress;
        }

        /// <summary>
        /// Číslo položky (<c>ProductionItem.Id</c>) – příkaz ke zrušení určuje položku
        /// číslem, ne pořadím (v lockstepu se mezitím první položka mohla dokončit).
        /// </summary>
        public int ItemId { get; }

        /// <summary>Název jednotky (klíč překladu).</summary>
        public string UnitName { get; }

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; }

        /// <summary>Průběh výroby 0–1 (jen první položka, ostatní 0).</summary>
        public float Progress { get; }
    }
}
