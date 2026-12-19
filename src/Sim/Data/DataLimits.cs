using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Horní meze hodnot v herních datech. Nejde o herní design, ale o pojistku:
    /// zachytí překlepy (o nulu víc: 70000 místo 7000 životů) a zaručí,
    /// že pozdější výpočty s těmito hodnotami nemohou přetéct.
    /// Když skutečně potřebuješ větší hodnotu, mez tady zvyš.
    /// </summary>
    public static class DataLimits
    {
        /// <summary>Nejdelší doba v krocích (časy výroby, cooldowny, trvání): 1 hodina hry.</summary>
        public const int MaxDurationTicks = 3600 * Simulation.TicksPerSecond;

        /// <summary>Nejvyšší počet životů.</summary>
        public const int MaxHitPoints = 1_000_000;

        /// <summary>Nejvyšší mana jednotky (<c>max_mana</c>, cena schopnosti <c>mana_cost</c>; úkol 5.2).</summary>
        public const int MaxMana = 1_000_000;

        /// <summary>Nejvyšší hodnota brnění a poškození.</summary>
        public const int MaxCombatValue = 100_000;

        /// <summary>Nejvyšší množství suroviny (cena, nosnost).</summary>
        public const int MaxResourceAmount = 1_000_000;

        /// <summary>Nejvyšší populace jedné jednotky = limit populace hráče (CLAUDE.md, sekce 4).</summary>
        public const int MaxPopulation = 200;

        /// <summary>
        /// Nejvyšší limit populace hráče v <c>match.json</c> (<c>population_limit</c>).
        /// Pojistka proti překlepu; skutečný limit (200) je v datech.
        /// </summary>
        public const int MaxPopulationLimit = 10_000;

        /// <summary>
        /// Nejvyšší počet stavitelů na jedné stavbě (<c>max_builders_per_site</c>,
        /// úkol 4.5). NENÍ to jen pojistka: přínos k-tého stavitele je
        /// 60 / k jednotek práce (<see cref="Systems.ConstructionSystem.WorkUnitsPerTick"/>)
        /// a 60 je beze zbytku dělitelné jen čísly 1 až 6. Víc stavitelů by
        /// vyžadovalo jiný základ (nejmenší společný násobek 1…n), jinak by se
        /// dělení zaokrouhlovalo.
        /// </summary>
        public const int MaxBuildersPerSite = 6;

        /// <summary>
        /// Nejdelší fronta výroby budovy v <c>match.json</c> (<c>production_queue_limit</c>).
        /// Pojistka proti překlepu a zahlcení stavu; herní limit (5) je v datech.
        /// </summary>
        public const int MaxProductionQueueLimit = 50;

        /// <summary>Nejvyšší přidaná populace z jedné budovy.</summary>
        public const int MaxPopulationProvided = 200;

        /// <summary>Největší strana budovy v dlaždicích.</summary>
        public const int MaxBuildingSizeTiles = 16;

        /// <summary>Nejvyšší procento (násobitele poškození, buffy).</summary>
        public const int MaxPercent = 1000;

        /// <summary>Nejvyšší počet vyvolaných jednotek jedním efektem.</summary>
        public const int MaxSummonCount = 50;

        /// <summary>Nejvyšší dosah / vidění / poloměr v dlaždicích.</summary>
        public static readonly Fix MaxDistance = Fix.FromInt(64);

        /// <summary>Nejvyšší rychlost v dlaždicích za krok (4 = 40 dlaždic/s).</summary>
        public static readonly Fix MaxSpeed = Fix.FromInt(4);

        /// <summary>Největší poloměr kolize v dlaždicích.</summary>
        public static readonly Fix MaxCollisionRadius = Fix.FromInt(4);

        /// <summary>Nejvyšší regenerace životů za krok.</summary>
        public static readonly Fix MaxRegenPerTick = Fix.FromInt(1000);

        /// <summary>Nejvyšší rychlost těžby (surovin za krok).</summary>
        public static readonly Fix MaxGatherRate = Fix.FromInt(100);
    }
}
