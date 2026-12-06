using System;
using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Xunit;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Pomůcka pro testy ekonomiky: zápas elfové (hráč 0) proti nemrtvým
    /// (hráč 1) na malé mapě 128 × 128 s normálními surovinami.
    /// </summary>
    public static class EconomyWorld
    {
        /// <summary>Strana testovací mapy.</summary>
        public const int Size = 128;

        /// <summary>Elfí stavitel.</summary>
        public static UnitDef ElfBuilder => TestMaps.Data.GetUnit("elves_builder");

        /// <summary>Elfí hlavní budova (sklad všech surovin).</summary>
        public static BuildingDef ElfMain => TestMaps.Data.GetBuilding("elves_main_building");

        /// <summary>Nová mapa: souš 128 × 128, start hráče 0 v [1, 1] a hráče 1 v [120, 120].</summary>
        public static MapTextBuilder Map()
        {
            var builder = new MapTextBuilder(Size, Size);
            builder.Starts.Add("1 120 120");
            return builder;
        }

        /// <summary>Simulace zápasu na mapě <paramref name="map"/> (elfové proti nemrtvým).</summary>
        public static Simulation Create(MapTextBuilder map, ulong seed = 1)
        {
            return Create(map, seed, "normal", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
        }

        /// <summary>
        /// Simulace zápasu s volbou startovních surovin (<c>low</c> / <c>normal</c> /
        /// <c>high</c>) a vlastními hráči (tým, rasa). Mapa musí mít dost startů.
        /// </summary>
        public static Simulation Create(MapTextBuilder map, ulong seed, string startingResources, params PlayerSetup[] players)
        {
            Map parsed = TestMaps.Parse(map.Build());
            return new Simulation(seed, parsed, TestMaps.Data, new MatchSettings(players, "normal", startingResources));
        }

        /// <summary>Elfí stavitel hráče 0 na středu dlaždice [x, y].</summary>
        public static Entity Builder(this World world, int x, int y, int owner = 0)
        {
            UnitDef unit = owner == 0 ? ElfBuilder : TestMaps.Data.GetUnit("undead_builder");
            return world.CreateUnit(owner, unit, new TileCoord(x, y).Center);
        }

        /// <summary>Kolik suroviny <paramref name="resourceId"/> má hráč <paramref name="player"/>.</summary>
        public static int Stock(this World world, string resourceId, int player = 0) => world.GetResources(player).Get(resourceId);

        /// <summary>
        /// Krokuje bez příkazů, dokud neplatí <paramref name="condition"/>
        /// (kontroluje se po každém kroku), nejvýš <paramref name="maxTicks"/> kroků.
        /// </summary>
        /// <returns>Počet provedených kroků.</returns>
        public static int RunUntil(this Simulation simulation, Func<bool> condition, int maxTicks, string what)
        {
            for (int tick = 1; tick <= maxTicks; tick++)
            {
                simulation.Step(Array.Empty<Rts.Sim.Commands.Command>());
                if (condition())
                {
                    return tick;
                }
            }

            Assert.Fail("Do " + maxTicks + " kroků nenastalo: " + what);
            return maxTicks;
        }

        /// <summary>Krokuje <paramref name="ticks"/> kroků bez příkazů.</summary>
        public static void Run(this Simulation simulation, int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                simulation.Step(Array.Empty<Rts.Sim.Commands.Command>());
            }
        }

        /// <summary>Provede jeden krok s jediným příkazem (vytvořeným pro aktuální krok).</summary>
        public static void Order(this Simulation simulation, Func<int, Rts.Sim.Commands.Command> command)
        {
            simulation.Step(new List<Rts.Sim.Commands.Command> { command(simulation.World.CurrentTick) });
        }
    }
}
