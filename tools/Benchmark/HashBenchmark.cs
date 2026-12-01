using System;
using System.Collections.Generic;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření <see cref="World.ComputeHash"/> pro 200 a 1 600 jednotek, které
    /// mají dlouhé cesty z A* (nejhorší případ pro hash – cesty jsou jeho
    /// největší část).
    /// </summary>
    internal static class HashBenchmark
    {
        /// <summary>Počet opakování měření (vrací se medián).</summary>
        private const int Repetitions = 51;

        /// <summary>Velikosti armád: 8 hráčů × 25 a 8 hráčů × 200 jednotek.</summary>
        private static readonly int[] UnitCounts = { 200, 1600 };

        /// <summary>Spustí měření a vypíše tabulku.</summary>
        public static void Run(Map map)
        {
            Console.WriteLine("## Hash stavu (medián z " + Repetitions + " měření)");
            Console.WriteLine();
            Console.WriteLine("| Jednotek | průměrná délka cesty | ms za hash | ms za krok při kontrole každých " + Simulation.DesyncCheckInterval + " kroků |");
            Console.WriteLine("|---:|---:|---:|---:|");

            foreach (int units in UnitCounts)
            {
                Simulation simulation = CreateMarchingArmies(map, units);
                long pathTiles = 0;
                foreach (Entity entity in simulation.World.Entities)
                {
                    pathTiles += entity.Path.Count;
                }

                double ms = BenchTimer.MedianMs(() => simulation.World.ComputeHash(), Repetitions);
                Console.WriteLine("| " + units + " | " + (pathTiles / units) + " | " + ms.ToString("0.000") + " | " + (ms / Simulation.DesyncCheckInterval).ToString("0.000") + " |");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Osm hráčů, každý s <c>units / 8</c> jednotkami u svého startu; každá
        /// jednotka dostane VLASTNÍ rozkaz na protější start (→ vlastní cesta A*).
        /// </summary>
        private static Simulation CreateMarchingArmies(Map map, int units)
        {
            int ground = map.Movement.IndexOfMovement("ground");
            int players = map.PlayerCount;
            int perPlayer = units / players;
            var simulation = new Simulation(1, map);
            var commands = new List<Command>(units);

            for (int p = 0; p < players; p++)
            {
                TileCoord start = map.StartPositions[p];
                TileCoord target = map.StartPositions[(p + players / 2) % players];
                int region = map.Regions.GetRegion(ground, start);
                int placed = 0;
                for (int ring = 0; placed < perPlayer; ring++)
                {
                    for (int y = start.Y - ring; y <= start.Y + ring && placed < perPlayer; y++)
                    {
                        for (int x = start.X - ring; x <= start.X + ring && placed < perPlayer; x++)
                        {
                            bool onRing = Math.Abs(x - start.X) == ring || Math.Abs(y - start.Y) == ring;
                            if (!onRing || !map.IsInside(x, y) || map.Regions.GetRegion(ground, x, y) != region)
                            {
                                continue;
                            }

                            Entity entity = simulation.World.CreateEntity(p, new TileCoord(x, y).Center, Fix.FromFraction(1, 4), ground, Fix.FromFraction(1, 4));
                            commands.Add(new MoveCommand(p, 0, entity.Id, target.Center));
                            placed++;
                        }
                    }
                }
            }

            simulation.Step(commands);
            return simulation;
        }
    }
}
