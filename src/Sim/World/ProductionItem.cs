using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Jedna položka fronty výroby budovy (úkol 4.4): jaká jednotka se vyrábí.
    /// Cena je už zaplacená (odečítá se při zařazení), populace jen rezervovaná.
    /// </summary>
    /// <remarks>
    /// Položka má vlastní číslo <see cref="Id"/> (jedinečné v rámci budovy),
    /// aby příkaz ke zrušení zasáhl přesně tu, na kterou hráč klikl.
    /// Index ve frontě by nestačil: příkaz se v lockstepu vykoná o pár kroků
    /// později a mezitím se první položka mohla dokončit – index by pak
    /// ukazoval na jinou položku.
    /// </remarks>
    public sealed class ProductionItem
    {
        /// <summary>Vytvoří položku. Volá jen <see cref="Building"/> (zařazení, načtení).</summary>
        internal ProductionItem(int id, UnitDef unitType)
        {
            Id = id;
            UnitType = unitType;
        }

        /// <summary>Číslo položky (roste v rámci budovy, nikdy se neopakuje).</summary>
        public int Id { get; }

        /// <summary>Vyráběná jednotka.</summary>
        public UnitDef UnitType { get; }
    }
}
