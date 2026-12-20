using System;
using System.Collections.Generic;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy kontextového příkazu (pravé tlačítko podle cíle), útoku za pohybu a stavby
    /// (úkol 6.2): kliknutí se musí přeložit na správné Commandy – a ty se pak opravdu
    /// vykonají až po zpoždění.
    /// </summary>
    public class OrderResolverTests
    {
        private const int Me = 0;
        private const int Foe = 1;

        private static GameSession CreateSession() => new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 3, Me);

        /// <summary>Zem → pohyb všech vybraných; značka v místě kliknutí.</summary>
        [Fact]
        public void Ground_IsMove()
        {
            GameSession session = CreateSession();
            Selection selection = Select(Soldiers(session, Me));
            FixVec2 ground = new TileCoord(60, 60).Center;

            IssuedOrder order = Resolve(session, selection, PickTarget.None, ground);

            Assert.Equal(OrderKind.Move, order.Kind);
            Assert.Equal(ground, order.Marker);
            MoveCommand move = Assert.IsType<MoveCommand>(Assert.Single(order.Commands));
            Assert.Equal(session.CommandTick, move.Tick);
        }

        /// <summary>
        /// Zpoždění příkazů (rozhodnuto 12/2026): příkaz zadaný teď se vykoná až
        /// v kroku „aktuální + 1“ – po prvním kroku jednotka ještě stojí, po druhém jde.
        /// Stejná cesta jako v multiplayeru, kde se čeká na doručení po síti.
        /// </summary>
        [Fact]
        public void Command_ExecutesAfterDelay()
        {
            GameSession session = CreateSession();
            Entity soldier = Soldiers(session, Me)[0];
            session.Issue(Resolve(session, Select(new List<Entity> { soldier }), PickTarget.None, new TileCoord(60, 60).Center));

            session.RunTick();
            Assert.False(soldier.HasMoveTarget, "Příkaz se vykonal bez zpoždění.");
            session.RunTick();
            Assert.True(soldier.HasMoveTarget, "Příkaz se po zpoždění nevykonal.");
            Assert.Equal(0, session.Scheduler.PendingCount);
        }

        /// <summary>Nepřátelská jednotka nebo budova → útok.</summary>
        [Fact]
        public void Enemy_IsAttack()
        {
            GameSession session = CreateSession();
            Selection selection = Select(Soldiers(session, Me));
            Entity enemy = Soldiers(session, Foe)[0];

            Assert.IsType<AttackCommand>(Assert.Single(Resolve(session, selection, PickTarget.ForUnit(enemy), FixVec2.Zero).Commands));

            Building enemyBase = BuildingOf(session, Foe);
            IssuedOrder order = Resolve(session, selection, PickTarget.ForStatic(StaticInfo(session, enemyBase.Id)), FixVec2.Zero);
            Assert.Equal(OrderKind.Attack, order.Kind);
            Assert.IsType<AttackCommand>(Assert.Single(order.Commands));
        }

        /// <summary>Vlastní jednotka → následuj (5.5).</summary>
        [Fact]
        public void FriendlyUnit_IsFollow()
        {
            GameSession session = CreateSession();
            List<Entity> soldiers = Soldiers(session, Me);
            IssuedOrder order = Resolve(session, Select(soldiers.GetRange(0, 3)), PickTarget.ForUnit(soldiers[5]), FixVec2.Zero);
            Assert.Equal(OrderKind.Follow, order.Kind);
            Assert.IsType<FollowCommand>(Assert.Single(order.Commands));
        }

        /// <summary>
        /// Ložisko: stavitelé těží, ostatní jen dojdou. Smíšený výběr dá dva příkazy;
        /// po vykonání stavitel opravdu těží a bojovník jde.
        /// </summary>
        [Fact]
        public void Deposit_BuildersGather_OthersMove()
        {
            GameSession session = CreateSession();
            Entity builder = Builders(session, Me)[0];
            Entity soldier = Soldiers(session, Me)[0];
            ResourceDeposit deposit = NearestDeposit(session.World, builder.Position);
            FixVec2 ground = deposit.Origin.Center;

            IssuedOrder order = Resolve(session, Select(new List<Entity> { builder, soldier }), PickTarget.ForStatic(StaticInfo(session, deposit.Id)), ground);

            Assert.Equal(OrderKind.Gather, order.Kind);
            Assert.Equal(2, order.Commands.Count);
            Assert.IsType<GatherCommand>(order.Commands[0]);
            Assert.IsType<MoveCommand>(order.Commands[1]);

            session.Issue(order);
            session.RunTick();
            session.RunTick();
            Assert.NotNull(builder.Gatherer);
            Assert.True(soldier.HasMoveTarget);
        }

        /// <summary>Ložisko bez stavitelů ve výběru = obyčejný pohyb.</summary>
        [Fact]
        public void Deposit_WithoutBuilders_IsMove()
        {
            GameSession session = CreateSession();
            ResourceDeposit deposit = session.World.Deposits[0];
            IssuedOrder order = Resolve(session, Select(Soldiers(session, Me)), PickTarget.ForStatic(StaticInfo(session, deposit.Id)), deposit.Origin.Center);
            Assert.Equal(OrderKind.Move, order.Kind);
            Assert.IsType<MoveCommand>(Assert.Single(order.Commands));
        }

        /// <summary>Vlastní nedokončená budova → stavitelé pokračují ve stavbě, ostatní dojdou.</summary>
        [Fact]
        public void OwnSite_IsContinueBuild()
        {
            GameSession session = CreateSession();
            Building main = BuildingOf(session, Me);
            var site = new PickTarget(PickKind.Building, main.Id, Me, main.ViewTile.Center, underConstruction: true);
            IssuedOrder order = Resolve(session, Select(Builders(session, Me)), site, main.ViewTile.Center);
            Assert.Equal(OrderKind.Build, order.Kind);
            Assert.IsType<ContinueBuildCommand>(Assert.Single(order.Commands));
        }

        /// <summary>Hotová vlastní budova → jednotky jen dojdou na místo kliknutí.</summary>
        [Fact]
        public void OwnCompleteBuilding_IsMove()
        {
            GameSession session = CreateSession();
            Building main = BuildingOf(session, Me);
            IssuedOrder order = Resolve(session, Select(Soldiers(session, Me)), PickTarget.ForStatic(StaticInfo(session, main.Id)), main.ViewTile.Center);
            Assert.Equal(OrderKind.Move, order.Kind);
        }

        /// <summary>
        /// Vybraná vlastní budova + pravé tlačítko = bod shromáždění: na zem, na ložisko,
        /// na objekt. Po vykonání má budova bod.
        /// </summary>
        [Fact]
        public void SelectedBuilding_SetsRallyPoint()
        {
            GameSession session = CreateSession();
            Building main = BuildingOf(session, Me);
            var selection = new Selection();
            selection.SetSingle(main.Id, SelectionKind.OwnBuilding);

            FixVec2 ground = new TileCoord(50, 60).Center;
            IssuedOrder order = Resolve(session, selection, PickTarget.None, ground);
            Assert.Equal(OrderKind.Rally, order.Kind);
            Assert.IsType<SetRallyPointCommand>(Assert.Single(order.Commands));
            session.Issue(order);
            session.RunTick();
            session.RunTick();
            Assert.True(main.HasRallyPoint);
            Assert.Equal(ground, main.RallyPoint);

            ResourceDeposit deposit = session.World.Deposits[0];
            Assert.Equal(OrderKind.Rally, Resolve(session, selection, PickTarget.ForStatic(StaticInfo(session, deposit.Id)), ground).Kind);
            Assert.Equal(OrderKind.Rally, Resolve(session, selection, PickTarget.ForUnit(Soldiers(session, Me)[0]), ground).Kind);

            // Klik na budovu samotnou bod nemění.
            Assert.Empty(Resolve(session, selection, PickTarget.ForStatic(StaticInfo(session, main.Id)), ground).Commands);
        }

        /// <summary>Bez výběru nebo s cizím výběrem se nic nepošle (cizím jednotkám rozkazy dát nejde).</summary>
        [Fact]
        public void EmptyOrForeignSelection_IssuesNothing()
        {
            GameSession session = CreateSession();
            FixVec2 ground = new TileCoord(60, 60).Center;
            Assert.Empty(Resolve(session, new Selection(), PickTarget.None, ground).Commands);

            var foreign = new Selection();
            foreign.SetSingle(Soldiers(session, Foe)[0].Id, SelectionKind.Foreign);
            Assert.Empty(Resolve(session, foreign, PickTarget.None, ground).Commands);

            var enemyBase = new Selection();
            enemyBase.SetSingle(BuildingOf(session, Foe).Id, SelectionKind.OwnBuilding);
            Assert.Empty(Resolve(session, enemyBase, PickTarget.None, ground).Commands);
        }

        /// <summary>A + levé tlačítko → útok za pohybu (5.3).</summary>
        [Fact]
        public void AttackMove_IsAttackMoveCommand()
        {
            GameSession session = CreateSession();
            IssuedOrder order = OrderResolver.AttackMove(session.World, Me, session.CommandTick, Select(Soldiers(session, Me)), new TileCoord(80, 80).Center);
            Assert.Equal(OrderKind.AttackMove, order.Kind);
            Assert.IsType<AttackMoveCommand>(Assert.Single(order.Commands));
        }

        /// <summary>
        /// Stavba kasáren: klávesa staví první budovu ze <c>can_build</c>, která není hlavní;
        /// volné místo dá <see cref="BuildCommand"/> a stavitelé po vykonání jdou stavět;
        /// obsazené místo (hlavní budova) příkaz nevytvoří a vrátí důvod.
        /// </summary>
        [Fact]
        public void Build_ValidPlaceIssues_InvalidPlaceReportsProblem()
        {
            GameSession session = CreateSession();
            List<Entity> builders = Builders(session, Me);
            Selection selection = Select(builders);
            BuildingDef? barracks = BuildTool.BarracksFor(session.World, session.Data, builders);
            Assert.NotNull(barracks);
            Assert.NotEqual(session.Data.GetRace(session.World.GetRace(Me)).MainBuilding, barracks!.Id);
            Assert.NotEqual(UnitRole.Builder, FirstProduced(session, barracks).Role);

            Building main = BuildingOf(session, Me);
            IssuedOrder blocked = OrderResolver.Build(session.World, Me, session.CommandTick, selection, barracks, main.Origin, out BuildProblem problem);
            Assert.NotEqual(BuildProblem.None, problem);
            Assert.Empty(blocked.Commands);

            TileCoord free = FindBuildSpot(session, selection, barracks, main);
            IssuedOrder order = OrderResolver.Build(session.World, Me, session.CommandTick, selection, barracks, free, out problem);
            Assert.Equal(BuildProblem.None, problem);
            Assert.IsType<BuildCommand>(Assert.Single(order.Commands));

            session.Issue(order);
            session.RunTick();
            session.RunTick();
            Assert.Contains(builders, b => b.Constructor != null && b.Constructor.BuildingTypeId == barracks.Id);
        }

        /// <summary>Kurzor nad středem budovy: u lichého rozměru prostřední dlaždice, u sudého nejbližší roh.</summary>
        [Fact]
        public void OriginUnderCursor_CentersBuilding()
        {
            Assert.Equal(new TileCoord(9, 19), BuildTool.OriginUnderCursor(10.7f, 20.2f, 3, 3));
            Assert.Equal(new TileCoord(9, 18), BuildTool.OriginUnderCursor(10.7f, 20.2f, 4, 4));
        }

        /// <summary>
        /// Bod kliknutí → fixed-point: zaokrouhlení na 1/1024 a oříznutí na mapu
        /// (klik za okraj míří na okraj, ne mimo svět).
        /// </summary>
        [Fact]
        public void GroundPoint_RoundsAndClampsToMap()
        {
            Map map = TestMaps.OpenLand;
            FixVec2 point = FixConvert.GroundPoint(10.5f, 20.25f, map);
            Assert.Equal(Fix.FromInt(10) + Fix.Half, point.X);
            Assert.Equal(Fix.FromFraction(81, 4), point.Y);

            FixVec2 outside = FixConvert.GroundPoint(-5f, 9999f, map);
            Assert.Equal(Fix.Zero, outside.X);
            Assert.True(map.IsInside(outside));
        }

        /// <summary>
        /// Replay v malém: dvě hry se stejnými příkazy z ovládání (ve stejných krocích)
        /// mají po 400 krocích stejný hash. Příkazy z ovládání jsou běžné Commandy
        /// s pevným krokem – nic jiného do simulace nevstupuje.
        /// </summary>
        [Fact]
        public void SameInputCommands_SameHash()
        {
            GameSession a = CreateSession();
            GameSession b = CreateSession();
            for (int tick = 0; tick < 400; tick++)
            {
                if (tick == 20 || tick == 150)
                {
                    foreach (GameSession session in new[] { a, b })
                    {
                        FixVec2 target = tick == 20 ? new TileCoord(70, 70).Center : new TileCoord(40, 80).Center;
                        session.Issue(OrderResolver.AttackMove(session.World, Me, session.CommandTick, Select(Soldiers(session, Me)), target));
                    }
                }

                a.RunTick();
                b.RunTick();
                Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
            }
        }

        private static IssuedOrder Resolve(GameSession session, Selection selection, PickTarget target, FixVec2 ground)
            => OrderResolver.Resolve(session.World, Me, session.CommandTick, selection, target, ground);

        private static Selection Select(List<Entity> units)
        {
            var selection = new Selection();
            selection.SetUnits(units.ConvertAll(u => u.Id));
            return selection;
        }

        private static List<Entity> Soldiers(GameSession session, int player) => Filter(session, player, builders: false);

        private static List<Entity> Builders(GameSession session, int player) => Filter(session, player, builders: true);

        private static List<Entity> Filter(GameSession session, int player, bool builders)
        {
            var result = new List<Entity>();
            foreach (Entity entity in session.World.Entities)
            {
                if (entity.OwnerId == player && (entity.UnitType?.Role == UnitRole.Builder) == builders)
                {
                    result.Add(entity);
                }
            }

            return result;
        }

        private static Building BuildingOf(GameSession session, int player)
        {
            foreach (Building building in session.World.Buildings)
            {
                if (building.OwnerId == player)
                {
                    return building;
                }
            }

            throw new InvalidOperationException("Hráč " + player + " nemá budovu.");
        }

        private static StaticObjectInfo StaticInfo(GameSession session, EntityId id)
        {
            var objects = new List<StaticObjectInfo>();
            var viewer = new ViewerPerspective(Me, ViewerPerspective.NoFog);
            StaticObjectCollector.Collect(session.World, viewer, objects);
            return objects.Find(o => o.Id == id);
        }

        private static ResourceDeposit NearestDeposit(World world, FixVec2 from)
        {
            ResourceDeposit best = world.Deposits[0];
            foreach (ResourceDeposit deposit in world.Deposits)
            {
                if (FixVec2.DistanceSquared(deposit.Origin.Center, from) < FixVec2.DistanceSquared(best.Origin.Center, from))
                {
                    best = deposit;
                }
            }

            return best;
        }

        private static UnitDef FirstProduced(GameSession session, BuildingDef building) => session.Data.GetUnit(building.Produces[0]);

        /// <summary>První místo blízko hlavní budovy, kde kontrola stavby projde.</summary>
        private static TileCoord FindBuildSpot(GameSession session, Selection selection, BuildingDef type, Building main)
        {
            for (int radius = 6; radius < 20; radius++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        var origin = new TileCoord(main.Origin.X + dx, main.Origin.Y + dy);
                        OrderResolver.Build(session.World, Me, session.CommandTick, selection, type, origin, out BuildProblem problem);
                        if (problem == BuildProblem.None)
                        {
                            return origin;
                        }
                    }
                }
            }

            throw new InvalidOperationException("Nenašlo se místo pro stavbu.");
        }
    }
}
