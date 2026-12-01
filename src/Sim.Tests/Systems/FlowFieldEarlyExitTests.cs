using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy předčasného ukončení Dijkstry ve flow fieldu (úkol 3.3): pole se
    /// počítá jen do ceny nejvzdálenější jednotky skupiny.
    /// </summary>
    /// <remarks>
    /// Zkrácení je čistě výkonová optimalizace – NESMÍ změnit chování. Proto
    /// hlavní test porovnává zkrácené pole s úplným dlaždici po dlaždici:
    /// kdyby se lišil jediný směr, jednotka by šla ve zkráceném poli jinudy,
    /// než by šla v úplném.
    /// </remarks>
    public class FlowFieldEarlyExitTests
    {
        /// <summary>Strana malé testovací mapy.</summary>
        private const int Size = 128;

        /// <summary>Seed náhodného rozmístění jednotek (test musí být opakovatelný).</summary>
        private const ulong UnitSeed = 2026;

        private static readonly int Ground = TestMaps.Movement("ground");
        private static readonly int Naval = TestMaps.Movement("naval");

        /// <summary>
        /// HLAVNÍ TEST: pro dlaždice ve spočítané oblasti dává zkrácené pole
        /// PŘESNĚ stejné směry a ceny jako úplné. Navíc ověřuje, že spočítaná
        /// oblast je přesně „všechny dlaždice s cenou ≤ CostLimit“ a že
        /// obsahuje dlaždice všech jednotek skupiny.
        ///
        /// Proč je to důležité: (1) jiný směr = jiná trasa než v úplném poli;
        /// (2) definice oblasti cenou je to, na čem stojí přepočet pole po načtení
        /// hry – kdyby oblast záležela na něčem jiném (např. pořadí ve frontě),
        /// přepočet by vyšel jinak a hra by se po načtení rozešla.
        /// Skupiny jsou různě velké a různě daleko, mapa má řeku s brodem
        /// (dražší mělká voda), most a skalní zeď.
        /// </summary>
        [Theory]
        [InlineData(1, 5)]
        [InlineData(8, 20)]
        [InlineData(30, 60)]
        [InlineData(100, 127)]
        public void TruncatedField_InsideComputedArea_MatchesFullField(int units, int spreadTiles)
        {
            Map map = Build(RiverWithFordAndWall);
            var goal = new TileCoord(110, 40);

            // Skupina na druhém břehu řeky – pole musí přes brod nebo most a kolem zdi.
            List<TileCoord> unitTiles = RandomTiles(map, Ground, new TileCoord(20, 64), units, spreadTiles);

            AssertMatchesFullField(map, Ground, goal, unitTiles);
        }

        /// <summary>
        /// Totéž na skutečné testovací mapě pro 2 hráče a pro lodě (jiný graf –
        /// jen voda). Skupina stojí u startu a jde na druhý start.
        /// </summary>
        [Fact]
        public void TruncatedField_OnTwoPlayerMap_MatchesFullField()
        {
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), TestMaps.Data);
            TileCoord start = map.StartPositions[0];
            List<TileCoord> unitTiles = RandomTiles(map, Ground, start, 50, 12);

            AssertMatchesFullField(map, Ground, map.StartPositions[1], unitTiles);
        }

        /// <summary>
        /// Zkrácené pole pro lodě na jezeře s ostrůvkem: i pro jiný způsob
        /// pohybu (jiný graf) platí shoda s úplným polem.
        /// </summary>
        [Fact]
        public void TruncatedField_ForShips_MatchesFullField()
        {
            Map map = Build((x, y) =>
            {
                bool lake = x >= 20 && x <= 107 && y >= 20 && y <= 107;
                bool islet = x >= 55 && x <= 70 && y >= 40 && y <= 90;
                return lake && !islet ? (x < 40 ? '~' : 'W') : '.';
            });
            var goal = new TileCoord(100, 64);
            List<TileCoord> ships = RandomTiles(map, Naval, new TileCoord(30, 30), 20, 10);

            AssertMatchesFullField(map, Naval, goal, ships);
        }

        /// <summary>
        /// Smysl optimalizace: skupina blízko cíle na mapě 512 × 512 spočítá jen
        /// malý zlomek dlaždic, které projde úplné pole (zadání úkolu 3.3).
        /// Kdyby se předčasné ukončení rozbilo (pole by zase počítalo celou mapu),
        /// všechny ostatní testy by dál procházely – jen by hra byla pomalá.
        /// </summary>
        [Fact]
        public void GroupNearGoal_ComputesOnlySmallPartOfMap()
        {
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.EightPlayerMapFile), TestMaps.Data);
            TileCoord start = map.StartPositions[0];
            var goal = new TileCoord(start.X - 20, start.Y);
            List<TileCoord> group = RandomTiles(map, Ground, start, 100, 5);
            var pathfinder = new Pathfinder(map);

            FlowField truncated = pathfinder.BuildFlowField(Ground, goal, group)!;
            FlowField full = pathfinder.BuildFlowField(Ground, goal, group[0])!;

            // Úplné pole projde celou oblast (~246 000 dlaždic), zkrácené jen kruh
            // o poloměru ~30 dlaždic (~3 000). Hranice 5 % je s velkou rezervou.
            Assert.True(
                truncated.SettledCount * 20 < full.SettledCount,
                $"Zkrácené pole spočítalo {truncated.SettledCount} z {full.SettledCount} dlaždic.");
        }

        /// <summary>
        /// Jednotky v jiné oblasti dosažitelnosti (ostrov) zkrácení neprodlouží:
        /// na ně se nečeká (pole by je nikdy nevybralo a prošlo by celou oblast).
        /// Výsledek je stejný, jako kdyby skupina ostrovní jednotku neměla.
        /// </summary>
        [Fact]
        public void UnitInOtherRegion_DoesNotExtendComputation()
        {
            Map map = Build(RiverWithFordAndWall);
            var goal = new TileCoord(110, 40);
            var near = new List<TileCoord> { new TileCoord(100, 40), new TileCoord(105, 45) };
            var withIslander = new List<TileCoord>(near) { new TileCoord(54, 6) }; // ostrůvek v řece
            var pathfinder = new Pathfinder(map);

            FlowField a = pathfinder.BuildFlowField(Ground, goal, near)!;
            FlowField b = pathfinder.BuildFlowField(Ground, goal, withIslander)!;

            Assert.Equal(a.CostLimit, b.CostLimit);
            Assert.Equal(a.SettledCount, b.SettledCount);
            Assert.False(b.HasRoute(new TileCoord(54, 6)));
        }

        /// <summary>
        /// ZÁLOŽNÍ A*: jednotka, která se ocitne MIMO spočítanou oblast pole,
        /// přejde na vlastní cestu A* a dojde do cíle.
        ///
        /// Jak se jednotka dostane ven (testy nesmí měnit stav přímo): 12 jednotek
        /// skupiny stojí v JEDNOM bodě u zadního okraje dlaždice (od cíle odvráceného).
        /// Pole sahá přesně po tuto dlaždici; odpuzování jednotky rozstrčí do všech
        /// stran a část z nich skončí na dlaždici za okrajem – mimo pole.
        /// Test ověří, že (1) se to opravdu stalo, (2) tyto jednotky přešly na A*
        /// (režim Path se stejným rozkazem), (3) všechny dojdou k cíli a nikdo
        /// neuvízne, (4) druhý běh má v každém kroku stejný hash.
        /// </summary>
        [Fact]
        public void UnitPushedOutsideField_ReachesGoalViaFallbackAStar()
        {
            List<ulong> first = RunPushedOutScenario(out bool sawOutside, out bool sawFallback);
            List<ulong> second = RunPushedOutScenario(out _, out _);

            Assert.True(sawOutside, "Žádná jednotka se neocitla mimo spočítanou oblast – scénář nic netestuje.");
            Assert.True(sawFallback, "Jednotka mimo pole nepřešla na záložní A*.");
            Assert.Equal(first, second);
        }

        /// <summary>Scénář pro <see cref="UnitPushedOutsideField_ReachesGoalViaFallbackAStar"/>.</summary>
        /// <returns>Hash po každém kroku.</returns>
        private static List<ulong> RunPushedOutScenario(out bool sawOutside, out bool sawFallback)
        {
            const int UnitCount = 12;
            const int MaxTicks = 2000;
            const int ArrivalRadiusTiles = 4;

            var simulation = new Simulation(5, TestMaps.OpenLand);
            World world = simulation.World;
            var goalTile = new TileCoord(40, 50);

            // Bod 1000/1024 dlaždice od levého okraje dlaždice [60; 50] – cíl je
            // vlevo, takže je to zadní okraj. Odstrčení doprava o víc než 24/1024
            // dlaždice = dlaždice [61; 50], která už ve spočítaném poli není.
            var spot = new FixVec2(Fix.FromRaw((60L * Fix.Scale) + 1000), new TileCoord(60, 50).Center.Y);
            var ids = new EntityId[UnitCount];
            for (int i = 0; i < UnitCount; i++)
            {
                // Pomalé jednotky: odpuzování (až 1/4 dlaždice za krok) je přetlačí.
                ids[i] = world.CreateEntity(0, spot, Fix.FromFraction(1, 16), Ground, Fix.FromFraction(2, 5)).Id;
            }

            var hashes = new List<ulong>();
            simulation.Step(new Command[] { new MoveCommand(0, 0, ids, goalTile.Center) });
            hashes.Add(world.ComputeHash());

            MoveGroup group = Assert.Single(world.MoveGroups);
            int order = world.GetEntity(ids[0]).MoveOrderId;
            FlowField full = new Pathfinder(world.Map).BuildFlowField(Ground, goalTile, goalTile)!;

            sawOutside = false;
            sawFallback = false;
            for (int tick = 0; tick < MaxTicks && AnyMoving(world); tick++)
            {
                foreach (Entity unit in world.Entities)
                {
                    // Jednotka na poli, ale na dlaždici dražší než limit = mimo oblast.
                    if (unit.MoveMode == MoveMode.FlowField
                        && full.GetCost(TileCoord.FromPosition(unit.Position)) > group.CostLimit)
                    {
                        sawOutside = true;
                    }
                }

                simulation.Step(Array.Empty<Command>());
                hashes.Add(world.ComputeHash());

                foreach (Entity unit in world.Entities)
                {
                    // Z pole na vlastní cestu se stejným rozkazem jde jen záložní A*.
                    if (unit.MoveMode == MoveMode.Path && unit.MoveOrderId == order)
                    {
                        sawFallback = true;
                    }

                    TileCoord tile = TileCoord.FromPosition(unit.Position);
                    Assert.True(world.Map.IsPassable(Ground, tile.X, tile.Y), $"Jednotka {unit.Id} uvízla v překážce.");
                }
            }

            Assert.False(AnyMoving(world), "Některé jednotky nedošly ani za " + MaxTicks + " kroků.");
            foreach (Entity unit in world.Entities)
            {
                Assert.True(
                    FixVec2.Distance(unit.Position, goalTile.Center) <= Fix.FromInt(ArrivalRadiusTiles),
                    $"Jednotka {unit.Id} skončila daleko od cíle: {unit.Position}.");
            }

            return hashes;
        }

        /// <summary>
        /// Společná kontrola: zkrácené pole (podle jednotek) proti úplnému.
        /// </summary>
        private static void AssertMatchesFullField(Map map, int movement, TileCoord goal, List<TileCoord> unitTiles)
        {
            var pathfinder = new Pathfinder(map);
            FlowField truncated = pathfinder.BuildFlowField(movement, goal, unitTiles)!;
            FlowField full = pathfinder.BuildFlowField(movement, goal, unitTiles[0])!;

            Assert.Equal(full.Goal, truncated.Goal);
            Assert.True(truncated.SettledCount <= full.SettledCount);

            int inside = 0;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    var tile = new TileCoord(x, y);
                    long fullCost = full.GetCost(tile);
                    bool shouldBeInside = fullCost != FlowField.Unreachable && fullCost <= truncated.CostLimit;
                    Assert.True(shouldBeInside == truncated.HasRoute(tile), "Dlaždice " + tile + ": spočítaná oblast není přesně „cena ≤ limit“.");

                    if (truncated.HasRoute(tile))
                    {
                        Assert.Equal(fullCost, truncated.GetCost(tile));
                        Assert.True(full.GetDirection(tile) == truncated.GetDirection(tile), "Dlaždice " + tile + " má jiný směr než v úplném poli.");
                        inside++;
                    }
                }
            }

            Assert.Equal(inside, truncated.SettledCount);

            // Každá jednotka ze stejné oblasti jako cíl má na poli cestu.
            foreach (TileCoord unit in unitTiles)
            {
                if (map.Regions.AreConnected(movement, unit, truncated.Goal))
                {
                    Assert.True(truncated.HasRoute(unit), "Jednotka na " + unit + " nemá na zkráceném poli cestu.");
                }
            }
        }

        /// <summary>
        /// Náhodné (opakovatelné) průchozí dlaždice do vzdálenosti
        /// <paramref name="spread"/> od středu; první je vždy střed (referenční jednotka).
        /// </summary>
        private static List<TileCoord> RandomTiles(Map map, int movement, TileCoord center, int count, int spread)
        {
            SimRandom random = SimRandom.FromSeed(UnitSeed + (ulong)count);
            var tiles = new List<TileCoord> { center };
            while (tiles.Count < count)
            {
                int x = center.X + random.NextInt(-spread, spread + 1);
                int y = center.Y + random.NextInt(-spread, spread + 1);
                if (map.IsInside(x, y) && map.IsPassable(movement, x, y))
                {
                    tiles.Add(new TileCoord(x, y));
                }
            }

            return tiles;
        }

        private static bool AnyMoving(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Stejná mapa jako ve <see cref="FlowFieldTests"/>: hluboká řeka x 50–59
        /// s brodem (řádky 30–33) a mostem (řádky 90–93), skalní zeď x = 85
        /// s mezerou v řádcích 60–62, ostrůvek v řece (y 5–8) jako samostatná oblast.
        /// </summary>
        private static char RiverWithFordAndWall(int x, int y)
        {
            if (x >= 50 && x <= 59)
            {
                if (y >= 30 && y <= 33)
                {
                    return '~';
                }

                if ((y >= 90 && y <= 93) || (x >= 53 && x <= 56 && y >= 5 && y <= 8))
                {
                    return '.';
                }

                return 'W';
            }

            return x == 85 && (y < 60 || y > 62) ? '#' : '.';
        }

        private static Map Build(Func<int, int, char> terrain)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size) { Terrain = terrain, Surface = null }.Build());
        }
    }
}
