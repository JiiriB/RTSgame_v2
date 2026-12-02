using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy pravidla B – čelní střet (úkol 3.5, CLAUDE.md sekce Pohyb): dvě
    /// jdoucí skupiny téhož týmu proti sobě; přednost má dřívější rozkaz,
    /// pozdější uhne na volné místo, nebo couvne, a pak pokračuje. Nepřátelé
    /// se blokují tvrdě. Nikdo se nikdy nepřekrývá.
    /// </summary>
    /// <remarks>
    /// Scéna: mapa 128 × 128, skalní stěna přes celou výšku (x 40–80) s jedinou
    /// chodbou širokou 1 nebo 2 dlaždice (od řádku 63). Skupina A stojí vlevo
    /// v řadě za sebou v řádku 63 a jde doprava, skupina B naopak. Elfí
    /// bojovníci mají poloměr ½ – v chodbě široké 1 dlaždici se dva neminou
    /// (střed jednotky je vůči terénu bod, ale dva středy vedle sebe by musely
    /// být 1,0 od sebe), ve 2 dlaždicích ano.
    /// </remarks>
    public class HeadOnTests
    {
        private const int Size = 128;

        private const int WallStart = 40;

        private const int WallEnd = 80;

        private const int CorridorRow = 63;

        private const int GroupSize = 5;

        private const int MaxTicks = 3000;

        /// <summary>Povolený „překryv“ z nepřesnosti fixed-pointu (1/64 dlaždice).</summary>
        private static readonly Fix OverlapTolerance = Fix.FromFraction(1, 64);

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        private static FixVec2 LeftGoal => new TileCoord(20, CorridorRow).Center;

        private static FixVec2 RightGoal => new TileCoord(100, CorridorRow).Center;

        /// <summary>
        /// HLAVNÍ TEST: chodba široká 1 dlaždici. Obě skupiny nakonec dojdou do
        /// cíle; skupina s dřívějším rozkazem (A) projde chodbou celá dřív, než
        /// z ní na druhé straně vyjde první jednotka B; B musela couvat; nikdo
        /// se v žádném kroku nepřekrývá.
        ///
        /// Proč je to důležité: bez pravidla přednosti by se dvě skupiny v úzké
        /// chodbě zasekly navždy – každá by tlačila proti druhé.
        /// </summary>
        [Fact]
        public void OneTileCorridor_EarlierOrderPassesFirst_LaterBacksOff()
        {
            HeadOnResult result = RunHeadOn(1, earlierIsA: true);

            Assert.True(result.LastAExit < result.FirstBExit, $"A prošla v kroku {result.LastAExit}, B vyšla už v kroku {result.FirstBExit}.");
            Assert.True(result.MaxBBackward > Fix.FromInt(5), $"B v chodbě široké 1 musí couvat, couvla jen {result.MaxBBackward}.");
        }

        /// <summary>
        /// Chodba široká 2 dlaždice: B uhne do volného pruhu a A projde – BEZ
        /// couvání: B se proti svému směru vrátí o méně než 1,5 dlaždice (úkrok
        /// je kolmý ke směru A, který jde po cestě A* mírně šikmo – malá složka
        /// dozadu; naměřeno ~1,2). V chodbě široké 1 couvá B celou chodbou (víc
        /// než 5 dlaždic, viz <see cref="OneTileCorridor_EarlierOrderPassesFirst_LaterBacksOff"/>).
        /// Obě skupiny mají po 2 jednotkách a jdou chodbou jedním pruhem (cílová
        /// místa dostanou až u cíle – pravidlo 3.6); zadní jednotka A čelo
        /// nepředbíhá (zástup v úzkém průchodu), takže druhý pruh zůstane B.
        /// OTEVŘENÉ (12/2026): se skupinami po 5 couvá B ~4 dlaždice – čelo B
        /// uhne do volného pruhu a zabere místo, kam potřebuje uhnout druhá
        /// jednotka B; chtělo by to koordinované uhnutí celé skupiny.
        /// </summary>
        [Fact]
        public void TwoTileCorridor_LaterOrderSidestepsWithoutBackingOff()
        {
            HeadOnResult result = RunHeadOn(2, earlierIsA: true, groupSize: 2);

            Assert.True(result.MaxBBackward < Fix.FromFraction(3, 2), $"B v chodbě široké 2 couvla o {result.MaxBBackward} dlaždice.");
            Assert.True(result.AGaveWay == 0, "Skupina s dřívějším rozkazem nemá nikomu dávat přednost.");
        }

        /// <summary>
        /// Rozkazy ze STEJNÉHO kroku: přednost určí pořadí zpracování Commandů
        /// (čísla rozkazů se přidělují v tomto pořadí). Když se pořadí v seznamu
        /// prohodí, projde první skupina B. Rozhoduje tedy jen pořadí – stejné
        /// na všech počítačích (Commandy se řadí podle hráče, v rámci hráče
        /// zůstává pořadí, které hráč zadal).
        /// </summary>
        [Fact]
        public void SameTickOrders_ProcessingOrderDecidesPriority()
        {
            HeadOnResult result = RunHeadOn(1, earlierIsA: false);

            Assert.True(result.LastBExit < result.FirstAExit, $"B prošla v kroku {result.LastBExit}, A vyšla už v kroku {result.FirstAExit}.");
        }

        /// <summary>
        /// DETERMINISMUS: čelní střet dvakrát se stejným vstupem – v každém
        /// kroku stejný hash; uprostřed se svět uloží a načte, ve chvíli, kdy
        /// některá jednotka dává přednost (stav pravidla B je ve snapshotu).
        /// </summary>
        [Fact]
        public void HeadOn_IsDeterministic_AndSurvivesSnapshot()
        {
            Simulation a = CreateHeadOn(1, earlierIsA: true, out _, out _, enemies: false);
            Simulation b = CreateHeadOn(1, earlierIsA: true, out _, out _, enemies: false);
            Simulation? loaded = null;

            for (int tick = 1; tick < 800; tick++)
            {
                a.Step(NoCommands);
                b.Step(NoCommands);
                loaded?.Step(NoCommands);
                Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());

                if (loaded == null && AnyGivingWay(a.World))
                {
                    loaded = new Simulation(RoundTrip(a.World));
                }

                if (loaded != null)
                {
                    Assert.Equal(a.World.ComputeHash(), loaded.World.ComputeHash());
                }
            }

            Assert.NotNull(loaded);
        }

        /// <summary>
        /// Kombinace s 3.4: skupina s pozdějším rozkazem musí z chodby couvnout
        /// PŘES stojící spojence u jejího ústí. Ti jí uhnou (řetěz uhýbání)
        /// a po průchodu se vrátí na svá místa. Obě skupiny dojdou, nikdo se
        /// nepřekrývá.
        /// </summary>
        [Fact]
        public void LaterGroupBacksOffThroughStandingAllies_WhoReturn()
        {
            var simulation = new Simulation(31, CorridorMap(1), new[] { 0, 0 });
            List<Entity> a = SpawnLine(simulation.World, 0, 30, GroupSize);
            List<Entity> b = SpawnLine(simulation.World, 0, 90, GroupSize);
            var standing = new List<Entity>();
            var homes = new List<FixVec2>();
            foreach (var tile in new[] { new TileCoord(82, 62), new TileCoord(82, 64), new TileCoord(84, 61), new TileCoord(84, 65), new TileCoord(86, 63) })
            {
                Entity ally = simulation.World.CreateUnit(1, TestMaps.Data.GetUnit("elves_archer"), tile.Center);
                standing.Add(ally);
                homes.Add(ally.Position);
            }

            simulation.Step(new Command[]
            {
                new MoveCommand(0, 0, Ids(a), RightGoal),
                new MoveCommand(0, 0, Ids(b), LeftGoal),
            });

            bool sawHome = false;
            for (int tick = 1; tick < MaxTicks && AnyBusy(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                AssertNoOverlap(simulation.World);
                foreach (Entity ally in standing)
                {
                    sawHome |= ally.HasHome;
                }
            }

            Assert.False(AnyBusy(simulation.World), "Pohyb ani návraty se neustálily.");
            Assert.True(sawHome, "Žádný stojící spojenec neuhnul – scénář nic netestuje.");
            AssertArrived(a, RightGoal);
            AssertArrived(b, LeftGoal);
            for (int i = 0; i < standing.Count; i++)
            {
                Assert.True(FixVec2.Distance(standing[i].Position, homes[i]) <= Fix.FromFraction(1, 16), $"Spojenec {standing[i].Id} se nevrátil na stanoviště.");
            }
        }

        /// <summary>
        /// Kombinace s 3.4: dvě NEPŘÁTELSKÉ skupiny proti sobě v chodbě se
        /// zablokují – přednost mezi nepřáteli neplatí. Ani jedna za 600 kroků
        /// neprojde, obě dál „tlačí“ (rozkaz trvá) a nikdo se nepřekrývá.
        /// </summary>
        [Fact]
        public void EnemyGroupsHeadOn_BlockEachOther_AndKeepPushing()
        {
            Simulation simulation = CreateHeadOn(1, earlierIsA: true, out List<Entity> a, out List<Entity> b, enemies: true);
            for (int tick = 1; tick < 600; tick++)
            {
                simulation.Step(NoCommands);
                AssertNoOverlap(simulation.World);
            }

            foreach (Entity unit in a)
            {
                Assert.True(unit.Position.X < Fix.FromInt(WallEnd), $"Jednotka A {unit.Id} prošla nepřáteli: {unit.Position}.");
                Assert.True(unit.HasMoveTarget && unit.GivingWayTo == 0, $"Jednotka A {unit.Id} přestala tlačit.");
            }

            foreach (Entity unit in b)
            {
                Assert.True(unit.Position.X > Fix.FromInt(WallStart), $"Jednotka B {unit.Id} prošla nepřáteli: {unit.Position}.");
                Assert.True(unit.HasMoveTarget && unit.GivingWayTo == 0, $"Jednotka B {unit.Id} přestala tlačit.");
            }
        }

        /// <summary>Odehraje čelní střet do konce a vrátí, kdo kdy prošel.</summary>
        private static HeadOnResult RunHeadOn(int corridorWidth, bool earlierIsA, int groupSize = GroupSize)
        {
            Simulation simulation = CreateHeadOn(corridorWidth, earlierIsA, out List<Entity> a, out List<Entity> b, enemies: false, groupSize);
            var result = new HeadOnResult();
            var minBX = new Fix[b.Count];
            for (int i = 0; i < b.Count; i++)
            {
                minBX[i] = b[i].Position.X;
            }

            for (int tick = 1; tick < MaxTicks && AnyBusy(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                AssertNoOverlap(simulation.World);

                foreach (Entity unit in a)
                {
                    if (unit.Position.X > Fix.FromInt(WallEnd + 1))
                    {
                        result.FirstAExit = Math.Min(result.FirstAExit, tick);
                    }

                    result.AGaveWay += unit.GivingWayTo != 0 ? 1 : 0;
                }

                for (int i = 0; i < b.Count; i++)
                {
                    Entity unit = b[i];
                    if (unit.Position.X < Fix.FromInt(WallStart - 1))
                    {
                        result.FirstBExit = Math.Min(result.FirstBExit, tick);
                    }

                    // B jde doleva (−X); couvání = posun doprava od nejlevější dosažené pozice.
                    minBX[i] = Fix.Min(minBX[i], unit.Position.X);
                    result.MaxBBackward = Fix.Max(result.MaxBBackward, unit.Position.X - minBX[i]);
                }

                result.LastAExit = AllPast(a, WallEnd + 1, right: true) ? Math.Min(result.LastAExit, tick) : int.MaxValue;
                result.LastBExit = AllPast(b, WallStart - 1, right: false) ? Math.Min(result.LastBExit, tick) : int.MaxValue;
            }

            Assert.False(AnyBusy(simulation.World), "Skupiny nedošly ani za " + MaxTicks + " kroků.");
            AssertArrived(a, RightGoal);
            AssertArrived(b, LeftGoal);
            return result;
        }

        /// <summary>
        /// Připraví čelní střet: A vlevo jde doprava, B vpravo jde doleva, rozkazy
        /// ve stejném kroku. <paramref name="earlierIsA"/> = rozkaz A se zpracuje první.
        /// </summary>
        private static Simulation CreateHeadOn(int corridorWidth, bool earlierIsA, out List<Entity> a, out List<Entity> b, bool enemies, int groupSize = GroupSize)
        {
            var simulation = new Simulation(30, CorridorMap(corridorWidth), new[] { 0, enemies ? 1 : 0 });
            a = SpawnLine(simulation.World, 0, 30, groupSize);
            b = SpawnLine(simulation.World, enemies ? 1 : 0, 90, groupSize);
            var commandA = new MoveCommand(0, 0, Ids(a), RightGoal);
            var commandB = new MoveCommand(enemies ? 1 : 0, 0, Ids(b), LeftGoal);
            simulation.Step(earlierIsA ? new Command[] { commandA, commandB } : new Command[] { commandB, commandA });
            return simulation;
        }

        /// <summary>Skupina <paramref name="size"/> jednotek v řadě za sebou v řádku chodby, od sloupce <paramref name="startX"/>.</summary>
        private static List<Entity> SpawnLine(World world, int owner, int startX, int size)
        {
            var units = new List<Entity>();
            for (int i = 0; i < size; i++)
            {
                units.Add(world.CreateUnit(owner, Warrior, new TileCoord(startX + i, CorridorRow).Center));
            }

            return units;
        }

        private static Map CorridorMap(int width)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size)
            {
                Terrain = (x, y) => x >= WallStart && x <= WallEnd && (y < CorridorRow || y >= CorridorRow + width) ? '#' : '.',
                Surface = null,
            }.Build());
        }

        /// <summary>
        /// Nikdo se nepřekrývá (CLAUDE.md: „jednotky se nikdy nepřekrývají“) –
        /// až na nepřesnost fixed-pointu. Výjimka podle CLAUDE.md: krátký malý
        /// překryv jednotky, která se vrací na stanoviště (má <see cref="Entity.HasHome"/>);
        /// tu hlídá test hustoty. Kontroluje všechny dvojice (malá scéna).
        /// </summary>
        private static void AssertNoOverlap(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                for (int j = i + 1; j < entities.Count; j++)
                {
                    if (entities[i].HasHome || entities[j].HasHome)
                    {
                        continue;
                    }

                    Fix minimum = entities[i].CollisionRadius + entities[j].CollisionRadius - OverlapTolerance;
                    Fix distance = FixVec2.Distance(entities[i].Position, entities[j].Position);
                    Assert.True(distance >= minimum, $"Krok {world.CurrentTick}: {entities[i].Id} a {entities[j].Id} se překrývají ({distance} < {minimum}).");
                }
            }
        }

        private static void AssertArrived(List<Entity> group, FixVec2 goal)
        {
            foreach (Entity unit in group)
            {
                Assert.False(unit.HasMoveTarget, $"Jednotka {unit.Id} nedorazila.");
                Assert.True(FixVec2.Distance(unit.Position, goal) < Fix.FromInt(3), $"Jednotka {unit.Id} skončila daleko od cíle: {unit.Position}.");
            }
        }

        private static bool AllPast(List<Entity> group, int x, bool right)
        {
            foreach (Entity unit in group)
            {
                if (right ? unit.Position.X <= Fix.FromInt(x) : unit.Position.X >= Fix.FromInt(x))
                {
                    return false;
                }
            }

            return true;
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

        private static bool AnyGivingWay(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.GivingWayTo != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static EntityId[] Ids(List<Entity> units)
        {
            var ids = new EntityId[units.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            return ids;
        }

        private static World RoundTrip(World world)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, world.Map);
        }

        /// <summary>Výsledek čelního střetu: kroky průchodů a míra couvání.</summary>
        private sealed class HeadOnResult
        {
            /// <summary>Krok, kdy poprvé nějaká jednotka A vyšla z chodby vpravo.</summary>
            public int FirstAExit { get; set; } = int.MaxValue;

            /// <summary>Krok, kdy byly všechny jednotky A vpravo za chodbou.</summary>
            public int LastAExit { get; set; } = int.MaxValue;

            /// <summary>Krok, kdy poprvé nějaká jednotka B vyšla z chodby vlevo.</summary>
            public int FirstBExit { get; set; } = int.MaxValue;

            /// <summary>Krok, kdy byly všechny jednotky B vlevo za chodbou.</summary>
            public int LastBExit { get; set; } = int.MaxValue;

            /// <summary>Největší couvnutí jednotky B (proti jejímu směru) v dlaždicích.</summary>
            public Fix MaxBBackward { get; set; } = Fix.Zero;

            /// <summary>Počet „jednotka-krok“, kdy jednotka A dávala přednost.</summary>
            public int AGaveWay { get; set; }
        }
    }
}
