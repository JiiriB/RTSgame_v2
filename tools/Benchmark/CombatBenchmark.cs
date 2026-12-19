using System;
using System.Collections.Generic;
using System.Diagnostics;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření souboje (úkol 5.1): 8 hráčů × 200 skutečných bojových jednotek
    /// (bojovníci a střelci z dat) na mapě 512 × 512.
    /// </summary>
    /// <remarks>
    /// Scény: <b>klid</b> – armády stojí u svých startů, souboj jen hledá cíle
    /// (nikoho nenajde); <b>bitva</b> – všechny armády dostanou rozkaz na střed
    /// mapy a po příchodu se samy pustí do sebe. Hlásí medián a nejhorší krok
    /// celé simulace (cíl CLAUDE.md: krok pod 20 ms).
    /// </remarks>
    internal static class CombatBenchmark
    {
        /// <summary>Jednotek na hráče.</summary>
        private const int UnitsPerPlayer = 200;

        /// <summary>Počet kroků scény klidu.</summary>
        private const int IdleTicks = 100;

        /// <summary>Počet kroků bitvy (pochod ke středu a boj).</summary>
        private const int BattleTicks = 2500;

        /// <summary>Počet milisekund v sekundě (převod tiků Stopwatch na ms).</summary>
        private const double MillisecondsPerSecond = 1000.0;

        /// <summary>Spustí měření a vypíše tabulku.</summary>
        public static void Run(GameData data, Map map)
        {
            Console.WriteLine("## Souboj – " + map.PlayerCount + " hráčů × " + UnitsPerPlayer + " bojových jednotek");
            Console.WriteLine();
            Console.WriteLine("| Scéna | kroků | medián ms | 99. percentil ms | nejhorší ms | jednotek na konci |");
            Console.WriteLine("|---|---:|---:|---:|---:|---:|");

            // Zahřátí (JIT, viz BenchTimer): celá bitva jednou naprázdno, jinak by
            // „nejhorší krok“ změřil překlad metod, ne simulaci.
            Measure(data, map, null, BattleTicks, march: true);
            Measure(data, map, "klid (armády u startů)", IdleTicks, march: false);
            Measure(data, map, "bitva ve středu mapy", BattleTicks, march: true);
            Console.WriteLine();
        }

        /// <summary>Spustí scénu a vypíše řádek tabulky (<paramref name="name"/> null = jen zahřátí, nic nevypíše).</summary>
        private static void Measure(GameData data, Map map, string? name, int ticks, bool march)
        {
            Simulation simulation = CreateArmies(data, map, out List<Command> orders);
            simulation.Step(march ? orders : new List<Command>());
            var samples = new double[ticks];
            for (int i = 0; i < ticks; i++)
            {
                long start = Stopwatch.GetTimestamp();
                simulation.Step(Array.Empty<Command>());
                samples[i] = (Stopwatch.GetTimestamp() - start) * MillisecondsPerSecond / Stopwatch.Frequency;
            }

            if (name == null)
            {
                return;
            }

            Array.Sort(samples);
            int percentile99 = (ticks * 99) / 100;
            Console.WriteLine("| " + name + " | " + ticks + " | " + samples[ticks / 2].ToString("0.000") + " | " + samples[percentile99].ToString("0.000") + " | " + samples[ticks - 1].ToString("0.000") + " | " + simulation.World.Entities.Count + " |");
        }

        /// <summary>
        /// Každý hráč má kolem startu <see cref="UnitsPerPlayer"/> jednotek (střídavě
        /// bojovník a střelec své rasy; sudí hráči elfové, lichí nemrtví) a rozkaz
        /// na střed mapy. Týmy: každý hráč sám za sebe (všichni proti všem).
        /// </summary>
        private static Simulation CreateArmies(GameData data, Map map, out List<Command> orders)
        {
            int ground = map.Movement.IndexOfMovement("ground");
            var simulation = new Simulation(1, map);
            World world = simulation.World;
            orders = new List<Command>();
            var center = new TileCoord(map.Width / 2, map.Height / 2);
            for (int p = 0; p < map.PlayerCount; p++)
            {
                string race = p % 2 == 0 ? "elves" : "undead";
                UnitDef warrior = data.GetUnit(race + "_warrior");
                UnitDef archer = data.GetUnit(race + "_archer");
                TileCoord start = map.StartPositions[p];
                int region = map.Regions.GetRegion(ground, start);
                var ids = new List<EntityId>();
                for (int ring = 0; ids.Count < UnitsPerPlayer; ring++)
                {
                    for (int y = start.Y - ring; y <= start.Y + ring && ids.Count < UnitsPerPlayer; y++)
                    {
                        for (int x = start.X - ring; x <= start.X + ring && ids.Count < UnitsPerPlayer; x++)
                        {
                            bool onRing = Math.Abs(x - start.X) == ring || Math.Abs(y - start.Y) == ring;
                            if (!onRing || !map.IsInside(x, y) || map.Regions.GetRegion(ground, x, y) != region || world.Obstacles.IsBlocked(x, y))
                            {
                                continue;
                            }

                            ids.Add(world.CreateUnit(p, ids.Count % 2 == 0 ? warrior : archer, new TileCoord(x, y).Center).Id);
                        }
                    }
                }

                orders.Add(new MoveCommand(p, 0, ids, center.Center));
            }

            return simulation;
        }
    }
}
