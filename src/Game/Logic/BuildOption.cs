using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Game.Logic
{
    /// <summary>Položka nabídky staveb stavitele v panelu výběru (úkol 6.4).</summary>
    public sealed class BuildOption
    {
        /// <summary>Id budovy.</summary>
        public string BuildingId { get; init; } = string.Empty;

        /// <summary>Název budovy.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; init; }

        /// <summary>Cena.</summary>
        public IReadOnlyList<ResourceAmount> Cost { get; init; } = new List<ResourceAmount>();

        /// <summary>Doba stavby jedním stavitelem (s, nahoru).</summary>
        public int BuildSeconds { get; init; }

        /// <summary>Má hráč teď na cenu? (Jen vzhled – rozhodne simulace.)</summary>
        public bool CanAfford { get; init; }

        /// <summary>Staví ji i klávesová zkratka (B)?</summary>
        public bool HasShortcut { get; init; }
    }
}
