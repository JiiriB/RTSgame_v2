using System;
using System.Collections.Generic;
using System.Text;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření příchodu skupin (úkol 3.5, „Cílová místa a příchod skupiny“)
    /// a průchodu ohybem (úkol 5.0): scény a pro každou tabulka – doba do
    /// ustálení, medián a maximum vzdálenosti od cíle a počet „jednotka-kroků“,
    /// kdy jednotka s rozkazem stála zablokovaná.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nástroj simulaci jen krokuje a čte její stav – nic v ní nemění. Výsledek
    /// je deterministický (stejná čísla na každém počítači), měří se chování,
    /// ne rychlost, takže na Debug/Release nezáleží.
    /// </para>
    /// <para>
    /// Srovnání „před / po“ změně algoritmu: spustit nástroj na starém kódu
    /// (např. <c>git stash</c>) a na novém a porovnat tabulky.
    /// </para>
    /// </remarks>
    internal static class ArrivalBenchmark
    {
        /// <summary>Nejvýš kroků na scénu (5 minut hry) – co se neustálí, má v tabulce „&gt;“.</summary>
        private const int MaxTicks = 6000;

        /// <summary>Jednotka „stojí zablokovaná“, když za krok postoupila o méně než 1/N své rychlosti.</summary>
        private const int BlockedSpeedDivisor = 4;


        /// <summary>Velikost davu ve scénách s mapou (jako testy davu).</summary>
        private const int CrowdSize = 200;

        /// <summary>
        /// Spustí scény a vypíše tabulku.
        /// </summary>
        /// <param name="data">Herní data.</param>
        /// <param name="mapsDirectory">Složka <c>data/maps</c>.</param>
        /// <param name="extraCrowdMap">Nepovinná další mapa pro 2 hráče, přes kterou se pustí dav
        /// (srovnání variant mapy, např. Brody před úpravou a po ní), nebo null.</param>
        public static void Run(GameData data, string mapsDirectory, string? extraCrowdMap)
        {
            Console.WriteLine("## Příchod skupin (úkol 3.5)");
            Console.WriteLine();
            Console.WriteLine("| scéna | ustálení (kroky) | medián vzdál. od cíle | max vzdál. od cíle | zablokované jednotka-kroky |");
            Console.WriteLine("|---|---|---|---|---|");

            Print("dav 200 přes mapu 2p", Crowd(data, System.IO.Path.Combine(mapsDirectory, "test_2p_256.map")));
            if (extraCrowdMap != null)
            {
                Print("dav 200 přes " + System.IO.Path.GetFileName(extraCrowdMap), Crowd(data, extraCrowdMap));
            }

            Print("esíčko Brody (výřez), dav 200", SBend(data, mapsDirectory));
            Print("chodba š. 2, 20 proti 20", Corridor(data));
            Print("hustota 200 střelců", Density(data));
            Console.WriteLine();
        }

        /// <summary>Dav 200 bojovníků z jednoho startu mapy pro 2 hráče na druhý (jako test davu).</summary>
        private static Result Crowd(GameData data, string mapPath)
        {
            Map map = MapLoader.Load(mapPath, data);
            var simulation = new Simulation(42, map);
            List<Entity> units = SpawnCrowd(simulation, data.GetUnit("elves_warrior"), map.StartPositions[0]);
            var targets = new Dictionary<EntityId, FixVec2>();
            FixVec2 target = map.StartPositions[1].Center;
            var first = new List<Command> { Order(0, 0, units, target, targets) };
            return Measure(simulation, first, null, targets);
        }

        /// <summary>
        /// Dav 200 bojovníků přes lomený průchod („esíčko“) na výřezu PŮVODNÍ mapy
        /// Brody – stejná scéna jako test <c>SBendTests</c> (start, cíl, seed).
        /// </summary>
        private static Result SBend(GameData data, string mapsDirectory)
        {
            string path = System.IO.Path.Combine(mapsDirectory, "..", "..", "src", "Sim.Tests", "Maps", "s_bend_brody.map");
            Map map = MapLoader.Load(path, data);
            var simulation = new Simulation(42, map);
            List<Entity> units = SpawnCrowd(simulation, data.GetUnit("elves_warrior"), new TileCoord(30, 90));
            var targets = new Dictionary<EntityId, FixVec2>();
            var first = new List<Command> { Order(0, 0, units, new TileCoord(95, 60).Center, targets) };
            return Measure(simulation, first, null, targets);
        }

        /// <summary>Rozestaví dav na středy průchozích dlaždic po čtvercových prstencích kolem <paramref name="center"/>.</summary>
        private static List<Entity> SpawnCrowd(Simulation simulation, UnitDef unit, TileCoord center)
        {
            Map map = simulation.World.Map;
            int movement = map.Movement.IndexOfMovement(unit.MovementType);
            var units = new List<Entity>();
            for (int r = 0; units.Count < CrowdSize; r++)
            {
                for (int dy = -r; dy <= r && units.Count < CrowdSize; dy++)
                {
                    for (int dx = -r; dx <= r && units.Count < CrowdSize; dx++)
                    {
                        int x = center.X + dx;
                        int y = center.Y + dy;
                        if ((Math.Abs(dx) == r || Math.Abs(dy) == r) && map.IsInside(x, y) && map.IsPassable(movement, x, y))
                        {
                            units.Add(simulation.World.CreateUnit(0, unit, new TileCoord(x, y).Center));
                        }
                    }
                }
            }

            return units;
        }

        /// <summary>
        /// Chodba široká 2 dlaždice (stěna x 40–80, řádky 63–64), dvě skupiny
        /// po 20 bojovnících téhož hráče proti sobě, rozkazy ve stejném kroku.
        /// </summary>
        private static Result Corridor(GameData data)
        {
            const int Size = 128;
            Map map = MapLoader.Parse(BuildMap(Size, (x, y) => x >= 40 && x <= 80 && (y < 63 || y > 64) ? '#' : '.'), "corridor.map", data);
            var simulation = new Simulation(30, map);
            UnitDef warrior = data.GetUnit("elves_warrior");
            var left = new List<Entity>();
            var right = new List<Entity>();
            for (int i = 0; i < 20; i++)
            {
                left.Add(simulation.World.CreateUnit(0, warrior, new TileCoord(26 + (i % 5), 61 + (i / 5)).Center));
                right.Add(simulation.World.CreateUnit(0, warrior, new TileCoord(90 + (i % 5), 61 + (i / 5)).Center));
            }

            var targets = new Dictionary<EntityId, FixVec2>();
            var first = new List<Command>
            {
                Order(0, 0, left, new TileCoord(100, 63).Center, targets),
                Order(0, 0, right, new TileCoord(20, 63).Center, targets),
            };
            return Measure(simulation, first, null, targets);
        }

        /// <summary>
        /// Scéna hustoty pro seedy rozkazů <paramref name="fromSeed"/> až <paramref name="toSeed"/>:
        /// doba ustálení pro každý seed a souhrn (průměr, maximum, kolik se neustálilo).
        /// </summary>
        /// <remarks>
        /// Proč: doba ustálení husté scény je chaotická – malá změna pravidel pohybu
        /// změní celý průběh. Jeden seed (test hustoty) tak neříká, jestli se pohyb
        /// zlepšil, nebo zhoršil; srovnání „před / po“ má smysl jen přes mnoho seedů
        /// (úkol 5.0: 100 seedů). Hlavně ukáže seedy, které se neustálí vůbec.
        /// </remarks>
        public static void DensitySeeds(GameData data, ulong fromSeed, ulong toSeed)
        {
            Console.WriteLine("## Hustota 200 střelců – seedy " + fromSeed + "–" + toSeed);
            Console.WriteLine();
            long sum = 0;
            int settledCount = 0;
            int max = 0;
            int unsettled = 0;
            for (ulong seed = fromSeed; seed <= toSeed; seed++)
            {
                Result r = Density(data, seed);
                Console.WriteLine("seed " + seed + ": " + Ticks(r.SettledTick));
                if (r.SettledTick < 0)
                {
                    unsettled++;
                }
                else
                {
                    sum += r.SettledTick;
                    settledCount++;
                    max = Math.Max(max, r.SettledTick);
                }
            }

            Console.WriteLine();
            Console.WriteLine("průměr " + (settledCount > 0 ? sum / settledCount : 0) + ", maximum " + max + ", neustálilo se " + unsettled);
            Console.WriteLine();
        }

        /// <summary>Scéna testu hustoty: 200 střelců, 200 náhodných rozkazů do čtverce 8 × 8 (rozkazy podle seedu <paramref name="orderSeed"/>).</summary>
        private static Result Density(GameData data, ulong orderSeed = 35)
        {
            const int AreaOrigin = 60;
            const int AreaSize = 8;
            Map map = MapLoader.Parse(BuildMap(128, (x, y) => '.'), "open.map", data);
            var simulation = new Simulation(9, map);
            UnitDef archer = data.GetUnit("elves_archer");
            var units = new List<Entity>();
            for (int i = 0; i < 200; i++)
            {
                units.Add(simulation.World.CreateUnit(0, archer, new TileCoord(50 + (i % 20), 50 + (i / 20)).Center));
            }

            var targets = new Dictionary<EntityId, FixVec2>();
            SimRandom random = SimRandom.FromSeed(orderSeed);
            Func<int, List<Command>> orders = tick =>
            {
                var commands = new List<Command>();
                if (tick >= 200)
                {
                    return commands;
                }

                if (tick % 5 == 0)
                {
                    commands.Add(Order(0, tick, Subset(random, units), new TileCoord(AreaOrigin, AreaOrigin + (AreaSize / 2)).Center, targets));
                    commands.Add(Order(0, tick, Subset(random, units), new TileCoord(AreaOrigin + AreaSize, AreaOrigin + (AreaSize / 2)).Center, targets));
                }
                else
                {
                    var point = new FixVec2(
                        Fix.FromRaw((AreaOrigin * Fix.Scale) + random.NextInt(AreaSize * (int)Fix.Scale)),
                        Fix.FromRaw((AreaOrigin * Fix.Scale) + random.NextInt(AreaSize * (int)Fix.Scale)));
                    commands.Add(Order(0, tick, Subset(random, units), point, targets));
                }

                return commands;
            };

            return Measure(simulation, orders(0), orders, targets);
        }

        /// <summary>
        /// Odkrokuje scénu do ustálení a sbírá čísla.
        /// </summary>
        /// <param name="simulation">Simulace.</param>
        /// <param name="first">Commandy prvního kroku.</param>
        /// <param name="later">Commandy dalších kroků podle čísla kroku (nebo null).</param>
        /// <param name="targets">Cíl posledního rozkazu každé jednotky (plní <see cref="Order"/>).</param>
        private static Result Measure(Simulation simulation, List<Command> first, Func<int, List<Command>>? later, Dictionary<EntityId, FixVec2> targets)
        {
            World world = simulation.World;
            int count = world.Entities.Count;
            var before = new FixVec2[count];
            var wasMoving = new bool[count];
            long blocked = 0;
            int tick = 0;
            int settled = -1;
            IReadOnlyList<Command> commands = first;
            while (tick < MaxTicks)
            {
                for (int i = 0; i < count; i++)
                {
                    before[i] = world.Entities[i].Position;
                    wasMoving[i] = world.Entities[i].HasMoveTarget;
                }

                simulation.Step(commands);
                tick++;
                commands = later != null ? later(tick) : Array.Empty<Command>();

                for (int i = 0; i < count; i++)
                {
                    Entity unit = world.Entities[i];
                    if (wasMoving[i] && unit.HasMoveTarget)
                    {
                        Fix moved = FixVec2.Distance(before[i], unit.Position);
                        if (moved * BlockedSpeedDivisor < unit.MoveSpeed)
                        {
                            blocked++;
                        }
                    }
                }

                if (commands.Count == 0 && !AnyBusy(world))
                {
                    settled = tick;
                    break;
                }
            }

            var distances = new List<long>();
            foreach (Entity unit in world.Entities)
            {
                if (targets.TryGetValue(unit.Id, out FixVec2 target))
                {
                    distances.Add(FixVec2.Distance(unit.Position, target).Raw);
                }
            }

            distances.Sort();
            return new Result(settled, distances[distances.Count / 2], distances[distances.Count - 1], blocked);
        }

        /// <summary>Vytvoří rozkaz a zapamatuje si cíl každé jeho jednotky.</summary>
        private static MoveCommand Order(int player, int tick, List<Entity> units, FixVec2 target, Dictionary<EntityId, FixVec2> targets)
        {
            var ids = new List<EntityId>(units.Count);
            foreach (Entity unit in units)
            {
                ids.Add(unit.Id);
                targets[unit.Id] = target;
            }

            return new MoveCommand(player, tick, ids, target);
        }

        /// <summary>Náhodná podmnožina 1–40 jednotek seřazená podle ID (jako test hustoty).</summary>
        private static List<Entity> Subset(SimRandom random, List<Entity> units)
        {
            int size = random.NextInt(1, 41);
            var chosen = new SortedSet<int>();
            while (chosen.Count < size)
            {
                chosen.Add(random.NextInt(units.Count));
            }

            var result = new List<Entity>(size);
            foreach (int index in chosen)
            {
                result.Add(units[index]);
            }

            return result;
        }

        private static bool AnyBusy(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget || entity.HasHome)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Textová mapa size × size s terénem podle funkce (formát jako testovací mapy).</summary>
        private static string BuildMap(int size, Func<int, int, char> terrain)
        {
            var text = new StringBuilder();
            text.Append("[map]\nname = mereni\nwidth = ").Append(size).Append("\nheight = ").Append(size).Append("\nplayers = 1\n");
            text.Append("\n[starts]\n0 1 1\n\n[deposits]\n\n[terrain]\n");
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    text.Append(terrain(x, y));
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        /// <summary>Doba ustálení pro výpis („&gt; 6000“, když se scéna neustálila).</summary>
        private static string Ticks(int settledTick) => settledTick < 0 ? "> " + MaxTicks : settledTick.ToString();

        /// <summary>Vypíše řádek tabulky scény.</summary>
        private static void Print(string name, Result result)
        {
            string settled = Ticks(result.SettledTick);
            Console.WriteLine("| " + name + " | " + settled + " | " + Tiles(result.MedianRaw) + " | " + Tiles(result.MaxRaw) + " | " + result.BlockedUnitTicks + " |");
        }

        /// <summary>Surová hodnota Fix → dlaždice se dvěma desetinnými místy (jen pro výpis).</summary>
        private static string Tiles(long raw)
        {
            long hundredths = (raw * 100) / Fix.Scale;
            return (hundredths / 100) + "," + (hundredths % 100).ToString("00");
        }

        /// <summary>Výsledek jedné scény.</summary>
        private readonly struct Result
        {
            public Result(int settledTick, long medianRaw, long maxRaw, long blockedUnitTicks)
            {
                SettledTick = settledTick;
                MedianRaw = medianRaw;
                MaxRaw = maxRaw;
                BlockedUnitTicks = blockedUnitTicks;
            }

            /// <summary>Krok ustálení, nebo −1.</summary>
            public int SettledTick { get; }

            public long MedianRaw { get; }

            public long MaxRaw { get; }

            public long BlockedUnitTicks { get; }
        }
    }
}
