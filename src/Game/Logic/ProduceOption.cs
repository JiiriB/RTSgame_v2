using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Tlačítko výroby v panelu budovy (úkol 6.4): jednotka, kterou budova vyrábí,
    /// a její cena. Klik pošle <c>ProduceUnitCommand</c>.
    /// </summary>
    public sealed class ProduceOption
    {
        /// <summary>Id typu jednotky.</summary>
        public string UnitId { get; init; } = string.Empty;

        /// <summary>Název (klíč překladu).</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; init; }

        /// <summary>Cena po surovinách (pořadí z dat jednotky).</summary>
        public IReadOnlyList<ResourceAmount> Cost { get; init; } = new List<ResourceAmount>();

        /// <summary>Čas výroby v sekundách (zaokrouhleno nahoru).</summary>
        public int BuildSeconds { get; init; }

        /// <summary>Populace jednotky.</summary>
        public int Population { get; init; }

        /// <summary>
        /// Má hráč na jednotku suroviny? Jen pro vzhled tlačítka – o výrobě rozhoduje
        /// simulace (příkaz se vykoná o krok později a stav se mezitím může změnit).
        /// </summary>
        public bool CanAfford { get; init; }
    }
}
