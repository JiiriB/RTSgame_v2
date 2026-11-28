using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Množství jedné suroviny – položka ceny jednotky, budovy nebo schopnosti.
    /// </summary>
    public readonly struct ResourceAmount
    {
        /// <summary>Vytvoří položku „<paramref name="amount"/> × <paramref name="resourceId"/>“.</summary>
        public ResourceAmount(string resourceId, int amount)
        {
            ResourceId = resourceId;
            Amount = amount;
        }

        /// <summary>Id suroviny (odkaz do <c>resources.json</c>).</summary>
        public string ResourceId { get; }

        /// <summary>Množství (kladné celé číslo).</summary>
        public int Amount { get; }

        /// <summary>
        /// Přečte cenu – objekt <c>{"wealth": 100, "food": 2}</c>. Výsledek je
        /// seřazený podle id suroviny. Prázdný objekt <c>{}</c> = zdarma.
        /// Zda suroviny existují, ověří až <see cref="GameDataValidator"/>.
        /// </summary>
        internal static IReadOnlyList<ResourceAmount> ReadCost(JsonObjectReader reader, string key)
        {
            var cost = new List<ResourceAmount>();
            foreach (KeyValuePair<string, int> entry in reader.ReadIntMap(key, 1, DataLimits.MaxResourceAmount))
            {
                cost.Add(new ResourceAmount(entry.Key, entry.Value));
            }

            return cost;
        }
    }
}
