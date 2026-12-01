using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření výpočtu flow fieldu (úkol 3.3) ve čtyřech scénářích:
    /// skupina blízko cíle, skupina ~150 dlaždic od cíle, skupina rozptýlená
    /// po celé mapě a 8 hráčů, kteří vydají rozkaz ve stejném kroku.
    /// </summary>
    internal static class FlowFieldBenchmark
    {
        /// <summary>Jednotek ve skupině: 100 elfů × populace 2 = plná populace 200.</summary>
        private const int UnitsPerGroup = 100;

        /// <summary>Počet opakování měření (vrací se medián).</summary>
        private const int Repetitions = 9;

        /// <summary>Vzdálenost cíle ve scénáři „blízko“ (dlaždice).</summary>
        private const int NearDistance = 20;

        /// <summary>Vzdálenost cíle ve scénáři „střední vzdálenost“ (dlaždice).</summary>
        private const int MiddleDistance = 150;

        /// <summary>Seed rozmístění rozptýlené skupiny (měření musí být opakovatelné).</summary>
        private const ulong ScatterSeed = 33;

        /// <summary>Cena rovného kroku po souši (2 × 100 × 70) – převod ceny na „dlaždice“.</summary>
        private const long StraightLandStepCost = 2L * PathCostTable.FullSpeedTileCost * PathCostTable.StraightFactor;

        /// <summary>Spustí všechny scénáře a vypíše tabulku.</summary>
        public static void Run(Map map)
        {
            int ground = map.Movement.IndexOfMovement("ground");
            var pathfinder = new Pathfinder(map);
            TileCoord start0 = map.StartPositions[0];

            Console.WriteLine("## Flow field (" + UnitsPerGroup + " jednotek ve skupině, medián z " + Repetitions + " měření)");
            Console.WriteLine();
            Console.WriteLine("| Scénář | ms za výpočet | zpracované dlaždice | nejvzdálenější jednotka (dlaždic) |");
            Console.WriteLine("|---|---:|---:|---:|");

            List<TileCoord> cluster0 = Cluster(map, ground, start0, UnitsPerGroup);
            Measure(map, pathfinder, ground, "Blízko cíle (~" + NearDistance + ")", cluster0, new TileCoord(start0.X - NearDistance, start0.Y));
            Measure(map, pathfinder, ground, "Střední vzdálenost (~" + MiddleDistance + ")", cluster0, new TileCoord(start0.X - MiddleDistance, start0.Y));
            Measure(map, pathfinder, ground, "Rozptýlená po celé mapě", Scatter(map, ground, start0, UnitsPerGroup), start0);

            MeasureEightPlayers(map, pathfinder, ground, "8 hráčů → sousední start", 1);
            MeasureEightPlayers(map, pathfinder, ground, "8 hráčů → protější start", map.PlayerCount / 2);
            Console.WriteLine();
        }

        /// <summary>Změří jeden flow field a vypíše řádek tabulky.</summary>
        private static void Measure(Map map, Pathfinder pathfinder, int ground, string name, List<TileCoord> units, TileCoord goal)
        {
            FlowField field = Build(pathfinder, ground, goal, units);
            double ms = BenchTimer.MedianMs(() => Build(pathfinder, ground, goal, units), Repetitions);
            Console.WriteLine("| " + name + " | " + ms.ToString("0.00") + " | " + Processed(field) + " | " + FarthestTiles(field, units) + " |");
        }

        /// <summary>
        /// Osm hráčů ve stejném kroku: každý pošle svou skupinu ze startu na start
        /// hráče o <paramref name="offset"/> dál po kružnici. Čas je SOUČET všech osmi polí –
        /// to je to, co padne do jednoho kroku simulace.
        /// </summary>
        private static void MeasureEightPlayers(Map map, Pathfinder pathfinder, int ground, string name, int offset)
        {
            int players = map.PlayerCount;
            var groups = new List<TileCoord>[players];
            var goals = new TileCoord[players];
            for (int p = 0; p < players; p++)
            {
                groups[p] = Cluster(map, ground, map.StartPositions[p], UnitsPerGroup);
                goals[p] = map.StartPositions[(p + offset) % players];
            }

            long processed = 0;
            int farthest = 0;
            for (int p = 0; p < players; p++)
            {
                FlowField field = Build(pathfinder, ground, goals[p], groups[p]);
                processed += Processed(field);
                farthest = Math.Max(farthest, FarthestTiles(field, groups[p]));
            }

            double ms = BenchTimer.MedianMs(
                () =>
                {
                    for (int p = 0; p < players; p++)
                    {
                        Build(pathfinder, ground, goals[p], groups[p]);
                    }
                },
                Repetitions);

            Console.WriteLine("| " + name + " (součet 8 polí) | " + ms.ToString("0.00") + " | " + processed + " | " + farthest + " |");
        }

        /// <summary>Vlastní výpočet pole – jediné místo, které závisí na API flow fieldu.</summary>
        private static FlowField Build(Pathfinder pathfinder, int ground, TileCoord goal, List<TileCoord> units)
        {
            return pathfinder.BuildFlowField(ground, goal, units)
                ?? throw new InvalidOperationException("Flow field nejde spočítat.");
        }

        /// <summary>Počet dlaždic zpracovaných (vybraných z fronty) Dijkstrou.</summary>
        private static int Processed(FlowField field) => field.SettledCount;

        /// <summary>Cena cesty nejvzdálenější jednotky převedená na „rovné kroky po souši“.</summary>
        private static int FarthestTiles(FlowField field, List<TileCoord> units)
        {
            long max = 0;
            foreach (TileCoord unit in units)
            {
                long cost = field.GetCost(unit);
                if (cost != FlowField.Unreachable)
                {
                    max = Math.Max(max, cost);
                }
            }

            return (int)(max / StraightLandStepCost);
        }

        /// <summary>
        /// Hustý shluk jednotek kolem středu: průchozí dlaždice ve stejné oblasti
        /// dosažitelnosti, po čtvercových „prstencích“ od středu ven.
        /// </summary>
        private static List<TileCoord> Cluster(Map map, int ground, TileCoord center, int count)
        {
            var tiles = new List<TileCoord>(count);
            int region = map.Regions.GetRegion(ground, center);
            for (int ring = 0; tiles.Count < count; ring++)
            {
                for (int y = center.Y - ring; y <= center.Y + ring && tiles.Count < count; y++)
                {
                    for (int x = center.X - ring; x <= center.X + ring && tiles.Count < count; x++)
                    {
                        bool onRing = Math.Abs(x - center.X) == ring || Math.Abs(y - center.Y) == ring;
                        if (onRing && map.IsInside(x, y) && map.Regions.GetRegion(ground, x, y) == region)
                        {
                            tiles.Add(new TileCoord(x, y));
                        }
                    }
                }
            }

            return tiles;
        }

        /// <summary>Jednotky rozházené náhodně (ale opakovatelně) po celé oblasti cíle.</summary>
        private static List<TileCoord> Scatter(Map map, int ground, TileCoord goal, int count)
        {
            var tiles = new List<TileCoord>(count);
            int region = map.Regions.GetRegion(ground, goal);
            SimRandom random = SimRandom.FromSeed(ScatterSeed);
            while (tiles.Count < count)
            {
                int x = random.NextInt(map.Width);
                int y = random.NextInt(map.Height);
                if (map.Regions.GetRegion(ground, x, y) == region)
                {
                    tiles.Add(new TileCoord(x, y));
                }
            }

            return tiles;
        }
    }
}
