using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Jedna položka fronty výroby budovy (úkol 4.4): jaká jednotka se vyrábí
    /// a kolik za ni hráč skutečně zaplatil (úkol 4.5). Cena se odečítá při
    /// zařazení, populace je jen rezervovaná.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Položka má vlastní číslo <see cref="Id"/> (jedinečné v rámci budovy),
    /// aby příkaz ke zrušení zasáhl přesně tu, na kterou hráč klikl.
    /// Index ve frontě by nestačil: příkaz se v lockstepu vykoná o pár kroků
    /// později a mezitím se první položka mohla dokončit – index by pak
    /// ukazoval na jinou položku.
    /// </para>
    /// <para>
    /// <see cref="PaidCost"/> je kopie ceny z okamžiku zařazení. Zrušení
    /// i zničení budovy vrací právě ji – ne aktuální cenu z dat (<see cref="CostRecord"/>).
    /// </para>
    /// </remarks>
    public sealed class ProductionItem
    {
        /// <summary>Vytvoří položku. Volá jen <see cref="Building"/> (zařazení, načtení).</summary>
        internal ProductionItem(int id, UnitDef unitType, IReadOnlyList<ResourceAmount> paidCost)
        {
            Id = id;
            UnitType = unitType;
            PaidCost = CostRecord.Copy(paidCost);
        }

        /// <summary>Číslo položky (roste v rámci budovy, nikdy se neopakuje).</summary>
        public int Id { get; }

        /// <summary>Vyráběná jednotka.</summary>
        public UnitDef UnitType { get; }

        /// <summary>Skutečně zaplacená cena (všechny suroviny) – z ní se počítá vracení.</summary>
        public IReadOnlyList<ResourceAmount> PaidCost { get; }
    }
}
