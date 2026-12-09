using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Volby nastavení zápasu z <c>data/match.json</c>: bohatost surovin
    /// (násobí zásobu ložisek) a startovní suroviny (násobí startovní částky
    /// rasy). CLAUDE.md, „Nastavení zápasu“.
    /// </summary>
    /// <remarks>
    /// Volby jsou data, ne kód: přidat „velmi vysokou“ bohatost = přidat řádek.
    /// Nekonečné suroviny záměrně nejdou (procento je vždy konečné).
    /// </remarks>
    public sealed class MatchOptions
    {
        /// <summary>Vytvoří volby. Výchozí id musí existovat (ověří <see cref="Parse"/>).</summary>
        internal MatchOptions(
            IReadOnlyList<PercentOption> resourceRichness,
            string defaultResourceRichness,
            IReadOnlyList<PercentOption> startingResources,
            string defaultStartingResources,
            int populationLimit,
            int maxBuildersPerSite,
            int productionQueueLimit)
        {
            PopulationLimit = populationLimit;
            MaxBuildersPerSite = maxBuildersPerSite;
            ProductionQueueLimit = productionQueueLimit;
            ResourceRichness = resourceRichness;
            DefaultResourceRichness = defaultResourceRichness;
            StartingResources = startingResources;
            DefaultStartingResources = defaultStartingResources;
        }

        /// <summary>Volby bohatosti surovin v pořadí ze souboru (pořadí v menu).</summary>
        public IReadOnlyList<PercentOption> ResourceRichness { get; }

        /// <summary>Id výchozí bohatosti surovin.</summary>
        public string DefaultResourceRichness { get; }

        /// <summary>Volby startovních surovin v pořadí ze souboru.</summary>
        public IReadOnlyList<PercentOption> StartingResources { get; }

        /// <summary>Id výchozích startovních surovin.</summary>
        public string DefaultStartingResources { get; }

        /// <summary>
        /// Limit populace jednoho hráče (<c>population_limit</c>, CLAUDE.md:
        /// 200). Součet <c>population</c> všech jednotek hráče ho nesmí
        /// překročit – hlídá ho výroba (úkol 4.4).
        /// </summary>
        public int PopulationLimit { get; }

        /// <summary>
        /// Kolik stavitelů smí na jedné budově stavět současně
        /// (<c>max_builders_per_site</c>, úkol 4.5: 5). Další čekají u stavby.
        /// Nejvýš <see cref="DataLimits.MaxBuildersPerSite"/> (dělitelnost 60).
        /// </summary>
        public int MaxBuildersPerSite { get; }

        /// <summary>
        /// Nejdelší fronta výroby jedné budovy včetně rozpracované položky
        /// (<c>production_queue_limit</c>, úkol 4.5: 5).
        /// </summary>
        public int ProductionQueueLimit { get; }

        /// <summary>Najde volbu bohatosti podle id, nebo null.</summary>
        public PercentOption? FindResourceRichness(string id) => Find(ResourceRichness, id);

        /// <summary>Najde volbu startovních surovin podle id, nebo null.</summary>
        public PercentOption? FindStartingResources(string id) => Find(StartingResources, id);

        /// <summary>
        /// Vynásobí <paramref name="amount"/> procentem CELOČÍSELNĚ: výsledek se
        /// zaokrouhlí dolů (amount · percent / 100).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: jen celočíselné násobení a dělení, žádný float.
        /// Násobí se v <c>long</c> – 1 000 000 × 1000 % by se do <c>int</c> nevešlo
        /// ještě před dělením. Dělení v C# zaokrouhluje k nule; pro nezáporná
        /// čísla je to totéž co dolů, záporná se tu nevyskytují.
        /// Příklad: 5 × 50 % = 2 (ne 2,5 ani 3).
        /// </remarks>
        public static int ApplyPercent(int amount, int percent)
        {
            if (amount < 0 || percent < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Množství i procento musí být nezáporné.");
            }

            return checked((int)(((long)amount * percent) / 100));
        }

        /// <summary>Přečte <c>match.json</c>.</summary>
        internal static MatchOptions Parse(JsonObjectReader reader)
        {
            List<PercentOption> richness = ReadOptions(reader, "resource_richness");
            string defaultRichness = ReadDefault(reader, "default_resource_richness", richness);
            List<PercentOption> starting = ReadOptions(reader, "starting_resources");
            string defaultStarting = ReadDefault(reader, "default_starting_resources", starting);
            int populationLimit = reader.ReadInt("population_limit", 1, DataLimits.MaxPopulationLimit);
            int maxBuilders = reader.ReadInt("max_builders_per_site", 1, DataLimits.MaxBuildersPerSite);
            int queueLimit = reader.ReadInt("production_queue_limit", 1, DataLimits.MaxProductionQueueLimit);
            reader.EnsureNoUnknownKeys();
            return new MatchOptions(richness, defaultRichness, starting, defaultStarting, populationLimit, maxBuilders, queueLimit);
        }

        private static List<PercentOption> ReadOptions(JsonObjectReader reader, string key)
        {
            var options = new List<PercentOption>();
            foreach (JsonObjectReader item in reader.ReadObjectList(key))
            {
                PercentOption option = PercentOption.Parse(item);
                if (Find(options, option.Id) != null)
                {
                    reader.AddError(key, "volba \"" + option.Id + "\" je uvedena dvakrát.");
                    continue;
                }

                options.Add(option);
            }

            if (options.Count == 0 && reader.Has(key))
            {
                reader.AddError(key, "seznam voleb nesmí být prázdný.");
            }

            return options;
        }

        private static string ReadDefault(JsonObjectReader reader, string key, List<PercentOption> options)
        {
            string id = reader.ReadId(key);
            if (id.Length > 0 && options.Count > 0 && Find(options, id) == null)
            {
                reader.AddError(key, "výchozí volba \"" + id + "\" není v seznamu.");
            }

            return id;
        }

        private static PercentOption? Find(IReadOnlyList<PercentOption> options, string id)
        {
            foreach (PercentOption option in options)
            {
                if (string.Equals(option.Id, id, StringComparison.Ordinal))
                {
                    return option;
                }
            }

            return null;
        }
    }
}
