using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Jedna ikona v mřížce víc vybraných jednotek (úkol 6.4): portrét a pruh životů.
    /// Klik na ni vybere jen tuto jednotku.
    /// </summary>
    public readonly struct UnitGridEntry
    {
        /// <summary>Vytvoří položku mřížky.</summary>
        public UnitGridEntry(EntityId id, string name, Portrait portrait, float hpFraction)
        {
            Id = id;
            Name = name;
            Portrait = portrait;
            HpFraction = hpFraction;
        }

        /// <summary>Jednotka.</summary>
        public EntityId Id { get; }

        /// <summary>Název typu (klíč překladu) – tooltip.</summary>
        public string Name { get; }

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; }

        /// <summary>Podíl životů 0–1.</summary>
        public float HpFraction { get; }
    }
}
