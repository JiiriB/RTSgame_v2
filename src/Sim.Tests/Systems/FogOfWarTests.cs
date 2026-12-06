using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy mlhy války a znalosti týmu (úkol 3.6, CLAUDE.md „Mlha války
    /// a znalost týmu“): viditelnost po týmech, znalost dynamické vrstvy,
    /// hledání cesty nad znalostí, přeplánování jen dotčených jednotek,
    /// hash / snapshot a determinismus.
    /// </summary>
    /// <remarks>
    /// Jako „testovací blokující objekt“ slouží ložisko vytvořené za běhu
    /// (<see cref="World.CreateDeposit"/>) – budovy zatím nejsou. Žilka dračího
    /// skla má 3 × 3 dlaždice, takže ji jednotka musí znatelně obejít.
    /// </remarks>
    public class FogOfWarTests
    {
        /// <summary>Strana testovací mapy (nejmenší povolená).</summary>
        private const int Size = Map.MinSideTiles;

        /// <summary>Řádek, po kterém se v testech chodí.</summary>
        private const int Row = 64;

        /// <summary>Nejvíc kroků na dojití přes mapu (≈ 90 dlaždic rychlostí 3/10 + rezerva).</summary>
        private const int MaxTicks = 1500;

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        private static DepositTypeDef Vein => TestMaps.Data.GetDepositType("gold_mine_large");

        private static DepositTypeDef Tree => TestMaps.Data.GetDepositType("tree");

        /// <summary>Velký zlatý důl 3 × 3 (dříve „žilka“, odtud název) přes řádek <see cref="Row"/> (dlaždice 50–52 × 63–65).</summary>
        private static TileCoord VeinOrigin => new TileCoord(50, Row - 1);

        private static FixVec2 East => new TileCoord(100, Row).Center;

        /// <summary>
        /// HLAVNÍ TEST: jednotka naplánuje cestu přímo přes místo, kde v mlze
        /// stojí překážka (tým o ní neví – pathfinder neví víc než hráč).
        /// Trasu změní PŘESNĚ v kroku, kdy překážku uvidí, ne dřív; do překážky
        /// nikdy nevstoupí a dojde do cíle.
        /// </summary>
        [Fact]
        public void UnitPlansThroughFogObstacle_AndReplansWhenItSeesIt()
        {
            var simulation = new Simulation(1, OpenMap(1));
            Entity unit = simulation.World.CreateUnit(0, Warrior, new TileCoord(10, Row).Center);
            ResourceDeposit vein = simulation.World.CreateDeposit(Vein, VeinOrigin);
            Assert.Empty(simulation.World.Fog.GetKnowledge(0).Objects);

            Move(simulation, 0, East, unit);
            Assert.True(PathCrosses(unit, vein), "Tým o překážce neví – cesta má vést přímo přes ni.");

            bool seen = false;
            for (int tick = 0; tick < MaxTicks && unit.HasMoveTarget; tick++)
            {
                simulation.Step(NoCommands);
                Assert.False(vein.Covers(TileCoord.FromPosition(unit.Position)), "Jednotka vstoupila do překážky.");
                bool visibleNow = IsAnyTileVisible(simulation.World, 0, vein);
                if (!seen && !visibleNow)
                {
                    Assert.True(PathCrosses(unit, vein), $"Krok {tick}: trasa se změnila dřív, než tým překážku uviděl.");
                    Assert.Equal(0, simulation.World.KnowledgeReplanCount);
                    continue;
                }

                if (!seen)
                {
                    seen = true;
                    Assert.Single(simulation.World.Fog.GetKnowledge(0).Objects);
                    Assert.False(PathCrosses(unit, vein), "Po spatření překážky má trasa vést kolem ní.");
                    Assert.Equal(1, simulation.World.KnowledgeReplanCount);
                }
            }

            Assert.True(seen, "Jednotka překážku vůbec neuviděla – scénář nic netestuje.");
            AssertArrived(unit, East);
        }

        /// <summary>
        /// Velká skupina (flow field) v mlze: pole se po spatření překážky
        /// přepočítá z nové znalosti a skupina celá dojde, nikdo neuvízne
        /// a nikdo do překážky nevstoupí.
        /// </summary>
        [Fact]
        public void FlowFieldGroup_DetoursFogObstacle_WhenSeen()
        {
            var simulation = new Simulation(2, OpenMap(1));
            List<Entity> group = SpawnBlock(simulation.World, 0, 8, Row - 1, 4, 3);
            ResourceDeposit vein = simulation.World.CreateDeposit(Vein, VeinOrigin);

            Move(simulation, 0, East, group.ToArray());
            Assert.Equal(MoveMode.FlowField, group[0].MoveMode);

            for (int tick = 0; tick < MaxTicks * 2 && AnyMoving(group); tick++)
            {
                simulation.Step(NoCommands);
                foreach (Entity unit in group)
                {
                    Assert.False(vein.Covers(TileCoord.FromPosition(unit.Position)), $"Jednotka {unit.Id} vstoupila do překážky.");
                }
            }

            Assert.False(AnyMoving(group), "Skupina nedošla.");
            Assert.True(simulation.World.KnowledgeReplanCount >= 1, "Pole skupiny se po spatření překážky nepřepočítalo.");
            foreach (Entity unit in group)
            {
                Assert.True(unit.Position.X > Fix.FromInt(90), $"Jednotka {unit.Id} skončila na {unit.Position}, daleko od cíle.");
            }
        }

        /// <summary>
        /// Dva týmy mají o stejném místě různou znalost: tým 0 viděl, že
        /// žilka zmizela, tým 1 si ji pamatuje dál – a podle toho plánuje
        /// (cesta týmu 1 ji obchází, cesta týmu 0 vede přímo).
        /// </summary>
        [Fact]
        public void TwoTeams_HaveDifferentKnowledgeOfSamePlace()
        {
            var simulation = new Simulation(3, OpenMap(2, "gold_mine_large 50 63"));
            World world = simulation.World;
            Entity watcher = world.CreateUnit(0, Warrior, new TileCoord(46, Row).Center);
            Entity runner0 = world.CreateUnit(0, Warrior, new TileCoord(20, Row).Center);
            Entity runner1 = world.CreateUnit(1, Warrior, new TileCoord(20, Row + 2).Center);
            ResourceDeposit vein = world.Deposits[0];
            Assert.Single(world.Fog.GetKnowledge(1).Objects);

            simulation.Step(NoCommands);
            world.RemoveDeposit(vein.Id);
            simulation.Step(NoCommands);

            Assert.Empty(world.Fog.GetKnowledge(0).Objects);
            Assert.Single(world.Fog.GetKnowledge(1).Objects);
            Assert.Equal(TileVisibility.Visible, world.Fog.GetVisibility(0, new TileCoord(51, Row)));
            Assert.Equal(TileVisibility.Unexplored, world.Fog.GetVisibility(1, new TileCoord(51, Row)));

            // Obě jednotky dostanou rozkaz přes totéž místo.
            int tick = world.CurrentTick;
            simulation.Step(new Command[]
            {
                new MoveCommand(0, tick, runner0.Id, East),
                new MoveCommand(1, tick, runner1.Id, new TileCoord(100, Row + 1).Center),
            });

            Assert.True(PathCrosses(runner0, vein), "Tým 0 ví, že žilka zmizela – má jít přímo.");
            Assert.False(PathCrosses(runner1, vein), "Tým 1 si žilku pamatuje – má ji obejít.");
            Assert.False(watcher.HasMoveTarget);
        }

        /// <summary>
        /// Plánování týmu 1 nad místem, které si pamatuje: rozkaz PŘES zmizelou
        /// žilku vede kolem ní, dokud místo tým neuvidí (překážka odstraněná
        /// v mlze se obchází). Po spatření tým žilku zapomene; uvolněná dlaždice
        /// na trase neleží, takže se žádná vlastní cesta nepřeplánuje.
        /// </summary>
        [Fact]
        public void ObstacleRemovedInFog_IsAvoided_UntilTeamSeesThePlace()
        {
            var simulation = new Simulation(4, OpenMap(1, "gold_mine_large 50 63"));
            World world = simulation.World;
            Entity unit = world.CreateUnit(0, Warrior, new TileCoord(10, Row).Center);
            ResourceDeposit vein = world.Deposits[0];
            TileCoord origin = vein.Origin;
            world.RemoveDeposit(vein.Id);
            Assert.False(world.Obstacles.IsBlocked(origin));
            Assert.Single(world.Fog.GetKnowledge(0).Objects);

            Move(simulation, 0, East, unit);
            Assert.False(PathCrossesFootprint(unit, origin, vein.Width, vein.Height), "Tým si žilku pamatuje – cesta ji má obejít.");

            bool seen = false;
            for (int tick = 0; tick < MaxTicks && unit.HasMoveTarget; tick++)
            {
                simulation.Step(NoCommands);
                // Objekt přes víc dlaždic se pozná, když je vidět aspoň jedna jeho dlaždice.
                bool visible = IsAnyTileVisible(world, 0, vein);
                if (!seen && !visible)
                {
                    Assert.Single(world.Fog.GetKnowledge(0).Objects);
                }

                if (visible)
                {
                    seen = true;
                    Assert.Empty(world.Fog.GetKnowledge(0).Objects);
                }
            }

            Assert.True(seen, "Jednotka místo neuviděla – scénář nic netestuje.");
            Assert.Equal(0, world.KnowledgeReplanCount);
            AssertArrived(unit, East);
        }

        /// <summary>
        /// Sdílený výhled týmu: spoluhráč vidí a zná, co vidí jednotka jeho
        /// spojence (a plánuje podle toho), nepřítel ne.
        /// </summary>
        [Fact]
        public void Ally_SeesWhatTeammateSees_EnemyDoesNot()
        {
            var simulation = new Simulation(5, OpenMap(3), new[] { 0, 0, 1 });
            World world = simulation.World;
            world.CreateUnit(0, Warrior, new TileCoord(46, Row).Center);
            Entity ally = world.CreateUnit(1, Warrior, new TileCoord(10, Row).Center);
            Entity enemy = world.CreateUnit(2, Warrior, new TileCoord(10, Row + 3).Center);
            ResourceDeposit vein = world.CreateDeposit(Vein, VeinOrigin);
            simulation.Step(NoCommands);

            TileCoord probe = new TileCoord(51, Row);
            Assert.Equal(TileVisibility.Visible, world.Fog.GetVisibility(world.TeamOf(1), probe));
            Assert.Equal(TileVisibility.Unexplored, world.Fog.GetVisibility(world.TeamOf(2), probe));
            Assert.Equal(vein.Id, Assert.Single(world.Fog.GetKnowledge(world.TeamOf(1)).Objects).Id);
            Assert.Empty(world.Fog.GetKnowledge(world.TeamOf(2)).Objects);

            // Spojenec sám žilku nikdy neviděl, a přesto ji obejde; nepřítel o ní neví.
            int tick = world.CurrentTick;
            simulation.Step(new Command[]
            {
                new MoveCommand(1, tick, ally.Id, East),
                new MoveCommand(2, tick, enemy.Id, new TileCoord(100, Row + 1).Center),
            });
            Assert.False(PathCrosses(ally, vein), "Spojenec zná žilku od spoluhráče – má ji obejít.");
            Assert.True(PathCrosses(enemy, vein), "Nepřítel o žilce neví – má plánovat přes ni.");
        }

        /// <summary>
        /// Přeplánují se JEN jednotky, jejichž trasa vede přes změněné dlaždice:
        /// v kroku, kdy tým uvidí novou překážku, má nové A* jen jednotka A
        /// (jde přes ni); jednotka B téhož týmu jde jinudy a její cesta zůstane
        /// tatáž (stejný objekt, ne jen stejný obsah).
        /// </summary>
        [Fact]
        public void OnlyUnitsWhosePathCrossesChange_AreReplanned()
        {
            var simulation = new Simulation(6, OpenMap(1));
            World world = simulation.World;
            Entity a = world.CreateUnit(0, Warrior, new TileCoord(10, Row).Center);
            Entity b = world.CreateUnit(0, Warrior, new TileCoord(10, Row + 30).Center);
            Entity c = world.CreateUnit(0, Warrior, new TileCoord(10, Row - 30).Center);
            ResourceDeposit vein = world.CreateDeposit(Vein, VeinOrigin);

            int tick = world.CurrentTick;
            simulation.Step(new Command[]
            {
                new MoveCommand(0, tick, a.Id, East),
                new MoveCommand(0, tick, b.Id, new TileCoord(100, Row + 30).Center),
                new MoveCommand(0, tick, c.Id, new TileCoord(100, Row - 30).Center),
            });

            for (int step = 0; step < MaxTicks && !IsAnyTileVisible(world, 0, vein); step++)
            {
                IReadOnlyList<TileCoord> pathB = b.Path;
                IReadOnlyList<TileCoord> pathC = c.Path;
                IReadOnlyList<TileCoord> pathA = a.Path;
                simulation.Step(NoCommands);
                if (IsAnyTileVisible(world, 0, vein))
                {
                    Assert.Equal(1, world.KnowledgeReplanCount);
                    Assert.NotSame(pathA, a.Path);
                    Assert.Same(pathB, b.Path);
                    Assert.Same(pathC, c.Path);
                }
            }

            Assert.Equal(1, world.KnowledgeReplanCount);
        }

        /// <summary>
        /// Cíl uzavřený známými překážkami (kruh stromů): A* nad znalostí nenajde
        /// cestu až do cíle a jednotka jde na NEJBLIŽŠÍ dosažitelné místo
        /// (CLAUDE.md: „odříznutí cesty budovami / ložisky řeší A*“). Nesmí
        /// zůstat viset s rozkazem ani vstoupit do stromů.
        /// </summary>
        [Fact]
        public void GoalEnclosedByKnownObstacles_UnitGoesToClosestReachablePlace()
        {
            var ring = new List<string>();
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx != 0 || dy != 0)
                    {
                        ring.Add("tree " + (60 + dx) + " " + (Row + dy));
                    }
                }
            }

            var simulation = new Simulation(7, OpenMap(1, ring.ToArray()));
            Entity unit = simulation.World.CreateUnit(0, Warrior, new TileCoord(20, Row).Center);
            FixVec2 goal = new TileCoord(60, Row).Center;
            Move(simulation, 0, goal, unit);
            Assert.True(unit.HasMoveTarget, "Rozkaz se nemá odmítnout – jednotka má jít co nejblíž.");

            for (int tick = 0; tick < MaxTicks && unit.HasMoveTarget; tick++)
            {
                simulation.Step(NoCommands);
                Assert.False(simulation.World.Obstacles.IsBlocked(TileCoord.FromPosition(unit.Position)), "Jednotka vstoupila do stromu.");
            }

            Assert.False(unit.HasMoveTarget, "Jednotka nedošla.");
            Assert.True(FixVec2.Distance(unit.Position, goal) <= Fix.FromInt(2), $"Jednotka skončila na {unit.Position}, ne u kruhu stromů.");
        }

        /// <summary>
        /// Znalost týmu je součást stavu: dva světy se shodnou skutečností
        /// (stejná ložiska se stejnými ID), lišící se JEN tím, že v jednom tým
        /// žilku zná (byla na mapě od začátku) a ve druhém ne (vznikla v mlze),
        /// mají různý hash. Totéž pro prozkoumané dlaždice.
        /// </summary>
        [Fact]
        public void Hash_IncludesKnowledgeAndExploredTiles()
        {
            var known = new World(8, OpenMap(1, "gold_mine_large 50 63"));
            var unknown = new World(8, OpenMap(1));
            unknown.CreateDeposit(Vein, VeinOrigin);
            Assert.Equal(known.Deposits[0].Id, unknown.Deposits[0].Id);
            Assert.NotEqual(known.ComputeHash(), unknown.ComputeHash());

            var explored = new World(8, OpenMap(1));
            var unexplored = new World(8, OpenMap(1));
            explored.CreateUnit(0, Warrior, new TileCoord(10, Row).Center);
            unexplored.CreateUnit(0, Warrior, new TileCoord(10, Row).Center);
            VisionSystem.Step(explored);
            Assert.NotEqual(explored.ComputeHash(), unexplored.ComputeHash());
        }

        /// <summary>
        /// Uložení uprostřed scénáře (část mapy prozkoumaná, žilka odstraněná
        /// v mlze už zapomenutá, nová překážka ještě neviděná, skupina na flow
        /// fieldu): načtený svět má stejný hash, stejnou znalost a pokračuje
        /// krok po kroku stejně jako původní – včetně přeplánování po spatření
        /// (flow fieldy se po načtení spočítají znovu ze znalosti).
        /// </summary>
        [Fact]
        public void Snapshot_PreservesKnowledge_AndContinuesIdentically()
        {
            Map map = OpenMap(2, "gold_mine_large 40 63");
            Simulation original = CreateFogScenario(map, out _);
            for (int tick = 0; tick < 120; tick++)
            {
                original.Step(NoCommands);
            }

            Assert.NotEqual(original.World.Fog.GetKnowledge(0).Objects.Count, original.World.Fog.GetKnowledge(1).Objects.Count);
            var loaded = new Simulation(RoundTrip(original.World, map));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            AssertSameKnowledge(original.World, loaded.World);

            int replansBefore = original.World.KnowledgeReplanCount;
            for (int tick = 0; tick < 600; tick++)
            {
                original.Step(NoCommands);
                loaded.Step(NoCommands);
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }

            Assert.True(original.World.KnowledgeReplanCount > replansBefore, "Po uložení se nic nepřeplánovalo – scénář nic netestuje.");
            Assert.Equal(original.World.KnowledgeReplanCount - replansBefore, loaded.World.KnowledgeReplanCount);
            AssertSameKnowledge(original.World, loaded.World);
            TileCoord tile = new TileCoord(60, Row);
            Assert.Equal(original.World.Fog.GetVisibility(0, tile), loaded.World.Fog.GetVisibility(0, tile));
        }

        /// <summary>
        /// DETERMINISMUS: dvě simulace stejného scénáře s mlhou (dva týmy,
        /// skupiny i jednotlivci, ložiska vznikající a mizející v mlze i na
        /// očích) mají po každém z 1 200 kroků stejný hash.
        /// </summary>
        [Fact]
        public void FogScenario_IsDeterministic()
        {
            Map map = OpenMap(2, "gold_mine_large 40 63");
            Simulation first = CreateFogScenario(map, out ResourceDeposit lateFirst);
            Simulation second = CreateFogScenario(map, out ResourceDeposit lateSecond);
            for (int tick = 0; tick < 1200; tick++)
            {
                if (tick == 300)
                {
                    first.World.RemoveDeposit(lateFirst.Id);
                    second.World.RemoveDeposit(lateSecond.Id);
                }

                first.Step(NoCommands);
                second.Step(NoCommands);
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
            }

            Assert.True(first.World.KnowledgeReplanCount > 0, "Nic se nepřeplánovalo – scénář nic netestuje.");
        }

        /// <summary>
        /// Blokující objekt: vrstva skutečnosti se při vytvoření / odstranění
        /// ložiska změní; překryv s jiným ložiskem, přesah mapy a zakrytí
        /// pozemní jednotky se odmítnou (jednotka by v objektu uvízla).
        /// </summary>
        [Fact]
        public void CreateAndRemoveDeposit_UpdateObstacleLayer_AndRejectInvalidPlacement()
        {
            var world = new World(9, OpenMap(1));
            world.CreateUnit(0, Warrior, new TileCoord(20, 20).Center);
            ResourceDeposit vein = world.CreateDeposit(Vein, VeinOrigin);
            Assert.True(world.Obstacles.IsBlocked(52, 65));
            Assert.False(world.Obstacles.IsBlocked(53, 65));

            Assert.Throws<ArgumentException>(() => world.CreateDeposit(Tree, new TileCoord(52, 65)));
            Assert.Throws<ArgumentException>(() => world.CreateDeposit(Vein, new TileCoord(Size - 2, 10)));
            Assert.Throws<ArgumentException>(() => world.CreateDeposit(Tree, new TileCoord(20, 20)));

            world.RemoveDeposit(vein.Id);
            Assert.False(world.Obstacles.IsBlocked(51, 64));
            Assert.Throws<ArgumentException>(() => world.RemoveDeposit(vein.Id));
        }

        /// <summary>
        /// Scénář pro snapshot a determinismus: tým 0 (skupina 10 jednotek na
        /// flow fieldu + jednotlivec) jde na východ přes mapovou žilku, která
        /// zmizí v mlze, a přes novou žilku vzniklou v mlze; tým 1 jde opačně.
        /// </summary>
        private static Simulation CreateFogScenario(Map map, out ResourceDeposit late)
        {
            var simulation = new Simulation(42, map);
            World world = simulation.World;
            List<Entity> group = SpawnBlock(world, 0, 8, Row - 2, 5, 2);
            Entity single = world.CreateUnit(0, Warrior, new TileCoord(8, Row + 20).Center);
            List<Entity> enemies = SpawnBlock(world, 1, 110, Row + 10, 2, 2);
            world.RemoveDeposit(world.Deposits[0].Id);
            world.CreateDeposit(Vein, new TileCoord(70, Row - 1));
            late = world.CreateDeposit(Tree, new TileCoord(60, Row + 20));

            int tick = world.CurrentTick;
            simulation.Step(new Command[]
            {
                new MoveCommand(0, tick, Ids(group), East),
                new MoveCommand(0, tick, single.Id, new TileCoord(100, Row + 20).Center),
                new MoveCommand(1, tick, Ids(enemies), new TileCoord(10, Row + 10).Center),
            });
            return simulation;
        }

        /// <summary>Volná mapa 128 × 128 s <paramref name="players"/> starty v rozích a danými ložisky.</summary>
        private static Map OpenMap(int players, params string[] deposits)
        {
            var builder = new MapTextBuilder(Size, Size);
            if (players >= 2)
            {
                builder.Starts.Add("1 " + (Size - 2) + " 1");
            }

            if (players >= 3)
            {
                builder.Starts.Add("2 1 " + (Size - 2));
            }

            builder.Deposits.AddRange(deposits);
            return TestMaps.Parse(builder.Build());
        }

        /// <summary>Obdélník jednotek <paramref name="columns"/> × <paramref name="rows"/> s levým horním rohem [x, y].</summary>
        private static List<Entity> SpawnBlock(World world, int owner, int x, int y, int columns, int rows)
        {
            var units = new List<Entity>();
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    units.Add(world.CreateUnit(owner, Warrior, new TileCoord(x + column, y + row).Center));
                }
            }

            return units;
        }

        /// <summary>Vydá jednotkám hráče rozkaz k přesunu a provede jeden krok.</summary>
        private static void Move(Simulation simulation, int player, FixVec2 target, params Entity[] units)
        {
            var ids = new EntityId[units.Length];
            for (int i = 0; i < units.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            simulation.Step(new Command[] { new MoveCommand(player, simulation.World.CurrentTick, ids, target) });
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

        /// <summary>Vede zbytek vlastní cesty jednotky přes dlaždici ložiska (i už odstraněného)?</summary>
        private static bool PathCrosses(Entity unit, ResourceDeposit deposit)
        {
            return PathCrossesFootprint(unit, deposit.Origin, deposit.Width, deposit.Height);
        }

        /// <summary>
        /// Vede zbytek cesty jednotky přes obdélník? Cesta A* je posloupnost
        /// sousedních dlaždic, stačí je projít.
        /// </summary>
        private static bool PathCrossesFootprint(Entity unit, TileCoord origin, int width, int height)
        {
            for (int k = unit.PathIndex; k < unit.Path.Count; k++)
            {
                TileCoord tile = unit.Path[k];
                if (tile.X >= origin.X && tile.X < origin.X + width && tile.Y >= origin.Y && tile.Y < origin.Y + height)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAnyTileVisible(World world, int team, ResourceDeposit deposit)
        {
            for (int y = deposit.Origin.Y; y < deposit.Origin.Y + deposit.Height; y++)
            {
                for (int x = deposit.Origin.X; x < deposit.Origin.X + deposit.Width; x++)
                {
                    if (world.Fog.GetVisibility(team, new TileCoord(x, y)) == TileVisibility.Visible)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool AnyMoving(List<Entity> units)
        {
            foreach (Entity unit in units)
            {
                if (unit.HasMoveTarget)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AssertArrived(Entity unit, FixVec2 target)
        {
            Assert.False(unit.HasMoveTarget, $"Jednotka {unit.Id} nedošla, je na {unit.Position}.");
            Assert.True(FixVec2.Distance(unit.Position, target) <= Fix.One, $"Jednotka {unit.Id} skončila na {unit.Position}, cíl {target}.");
        }

        private static void AssertSameKnowledge(World expected, World actual)
        {
            for (int team = 0; team < FogOfWar.TeamCount; team++)
            {
                IReadOnlyList<KnownObject> a = expected.Fog.GetKnowledge(team).Objects;
                IReadOnlyList<KnownObject> b = actual.Fog.GetKnowledge(team).Objects;
                Assert.Equal(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Equal(a[i].Id, b[i].Id);
                    Assert.Equal(a[i].Origin, b[i].Origin);
                    Assert.Equal(a[i].Amount, b[i].Amount);
                }
            }
        }

        private static World RoundTrip(World world, Map map)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, map);
        }
    }
}
