using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice rasy z <c>data/races/&lt;rasa&gt;/race.json</c>.
    /// </summary>
    public sealed class RaceDef
    {
        /// <summary>
        /// Počet surovin každé rasy = počet slotů v HUD (CLAUDE.md, „Suroviny“).
        /// Pevné pravidlo hry, ne vyvažovací číslo – proto konstanta v kódu.
        /// </summary>
        public const int ResourceSlotCount = 6;

        /// <summary>Soubor, ze kterého definice pochází (relativně k <c>data/</c>).</summary>
        public string SourceFile { get; init; } = string.Empty;

        /// <summary>Id rasy = název složky, např. <c>elves</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Krátký popis charakteru rasy (pro menu výběru rasy).</summary>
        public string Description { get; init; } = string.Empty;

        /// <summary>Id hlavní budovy rasy (sklad surovin, výroba stavitelů).</summary>
        public string MainBuilding { get; init; } = string.Empty;

        /// <summary>Id stavitele rasy.</summary>
        public string Builder { get; init; } = string.Empty;

        /// <summary>
        /// Sada surovin rasy – přesně <see cref="ResourceSlotCount"/> id
        /// z <c>resources.json</c> v pořadí slotů HUD. Kód nesmí předpokládat
        /// pevný seznam surovin: jiná rasa může mít jinou sadu.
        /// </summary>
        public IReadOnlyList<string> Resources { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Startovní suroviny při volbě „normální“ – pro každou surovinu sady
        /// právě jedna položka (i nulová), v pořadí <see cref="Resources"/>.
        /// Nízké / vysoké startovní suroviny je násobí procentem z <c>match.json</c>.
        /// </summary>
        public IReadOnlyList<ResourceAmount> StartingResources { get; init; } = Array.Empty<ResourceAmount>();

        /// <summary>Startovní částka (normální) suroviny <paramref name="resourceId"/>, 0 když v sadě není.</summary>
        public int GetStartingAmount(string resourceId)
        {
            foreach (ResourceAmount item in StartingResources)
            {
                if (string.Equals(item.ResourceId, resourceId, StringComparison.Ordinal))
                {
                    return item.Amount;
                }
            }

            return 0;
        }

        /// <summary>Přečte <c>race.json</c>; id musí odpovídat názvu složky.</summary>
        internal static RaceDef Parse(JsonObjectReader reader, string sourceFile, string expectedId)
        {
            IReadOnlyList<string> resources = reader.ReadIdList("resources");
            IReadOnlyList<KeyValuePair<string, int>> starting = reader.ReadIntMap("starting_resources", 0, DataLimits.MaxResourceAmount);
            var race = new RaceDef
            {
                SourceFile = sourceFile,
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Description = reader.ReadString("description"),
                MainBuilding = reader.ReadId("main_building"),
                Builder = reader.ReadId("builder"),
                Resources = resources,
                StartingResources = OrderLikeResources(resources, starting),
            };

            if (race.Id.Length > 0 && race.Id != expectedId)
            {
                reader.AddError("id", "id \"" + race.Id + "\" neodpovídá složce \"" + expectedId + "\".");
            }

            if (reader.Has("resources") && resources.Count != ResourceSlotCount)
            {
                reader.AddError("resources", "rasa musí mít přesně " + ResourceSlotCount + " surovin (má " + resources.Count + ").");
            }

            if (reader.Has("starting_resources"))
            {
                // Každá surovina sady má startovní částku (i 0) a nic navíc –
                // chybějící položka by byla tichá nula, cizí surovina překlep.
                foreach (string resourceId in resources)
                {
                    if (!ContainsKey(starting, resourceId))
                    {
                        reader.AddError("starting_resources", "chybí surovina \"" + resourceId + "\" (uveď i nulu).");
                    }
                }

                foreach (KeyValuePair<string, int> entry in starting)
                {
                    if (!Contains(resources, entry.Key))
                    {
                        reader.AddError("starting_resources", "surovina \"" + entry.Key + "\" není v sadě surovin rasy (resources).");
                    }
                }
            }

            reader.EnsureNoUnknownKeys();
            return race;
        }

        /// <summary>Seřadí startovní částky podle pořadí sady surovin (pořadí slotů HUD).</summary>
        private static List<ResourceAmount> OrderLikeResources(IReadOnlyList<string> resources, IReadOnlyList<KeyValuePair<string, int>> starting)
        {
            var result = new List<ResourceAmount>();
            foreach (string resourceId in resources)
            {
                foreach (KeyValuePair<string, int> entry in starting)
                {
                    if (string.Equals(entry.Key, resourceId, StringComparison.Ordinal))
                    {
                        result.Add(new ResourceAmount(entry.Key, entry.Value));
                    }
                }
            }

            return result;
        }

        private static bool ContainsKey(IReadOnlyList<KeyValuePair<string, int>> entries, string key)
        {
            foreach (KeyValuePair<string, int> entry in entries)
            {
                if (string.Equals(entry.Key, key, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Contains(IReadOnlyList<string> ids, string id)
        {
            foreach (string item in ids)
            {
                if (string.Equals(item, id, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
