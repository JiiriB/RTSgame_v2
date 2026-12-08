using Rts.Sim.Core;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Společná cílová místa pro jednotky s RŮZNÝMI rozkazy (úkol 4.4 – bod
    /// shromáždění): skupina, počet míst a rozteč šestiúhelníkové mřížky.
    /// </summary>
    /// <remarks>
    /// Rozložení míst se počítá z (střed, počet, rozteč) – aby jednotky jedné
    /// skupiny dostaly stejné rozložení, musí mít stejný počet i rozteč. Proto
    /// je určuje budova pevně (rozteč podle největší vyráběné jednotky, počet
    /// = limit populace), ne podle jednotky, která právě vyšla.
    /// </remarks>
    internal sealed class SharedArrival
    {
        /// <summary>Vytvoří popis společných míst.</summary>
        public SharedArrival(int groupId, int slotCount, Fix spacing)
        {
            GroupId = groupId;
            SlotCount = slotCount;
            Spacing = spacing;
        }

        /// <summary>Skupina cílových míst (<see cref="GameWorld.Entity.ArrivalGroupId"/>).</summary>
        public int GroupId { get; }

        /// <summary>Počet míst mřížky.</summary>
        public int SlotCount { get; }

        /// <summary>Rozteč míst (2 × největší poloměr + mezera).</summary>
        public Fix Spacing { get; }
    }
}
