using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Jedna sekce textového souboru mapy: název (bez závorek), číslo řádku
    /// hlavičky a řádky obsahu.
    /// </summary>
    internal sealed class MapTextSection
    {
        /// <summary>Vytvoří prázdnou sekci.</summary>
        public MapTextSection(string name, int headerLine)
        {
            Name = name;
            HeaderLine = headerLine;
        }

        /// <summary>Název sekce, např. <c>terrain</c> nebo <c>visual.surface</c>.</summary>
        public string Name { get; }

        /// <summary>Číslo řádku hlavičky <c>[název]</c> (od 1) – pro chybové hlášky.</summary>
        public int HeaderLine { get; }

        /// <summary>Řádky obsahu (bez hlavičky) s čísly řádků v souboru.</summary>
        public List<KeyValuePair<int, string>> Lines { get; } = new List<KeyValuePair<int, string>>();
    }
}
