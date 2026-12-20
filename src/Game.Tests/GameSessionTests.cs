using System.Collections.Generic;
using Rts.Game.Logic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy běžící hry na straně prezentace (<see cref="GameSession"/>): načtení
    /// skutečných dat a mapy, ukázkový zápas a hlavně pravidlo „prezentace stav
    /// jen čte“ (CLAUDE.md, sekce 2).
    /// </summary>
    public class GameSessionTests
    {
        /// <summary>Seed ukázkového zápasu v testech.</summary>
        private const ulong Seed = 42;

        /// <summary>Počet kroků testu determinismu (definice hotového úkolu: 1 000+).</summary>
        private const int DeterminismTicks = 1_100;

        private static GameSession CreateSession() => new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, Seed, 0);

        /// <summary>
        /// KLÍČOVÝ TEST ÚKOLU 6.1: prezentace stav jen čte. Relace A po každém kroku
        /// dělá všechno, co dělá zobrazení – interpolaci, mlhu pro oba týmy, seznam
        /// budov a ložisek, ladicí pohled (flow fieldy, cílová místa). Relace B jen
        /// provádí kroky. Hash stavu musí být po 1 100 krocích v každém kroku stejný.
        /// Kdyby čtení něco měnilo (cache, líně počítaná data, náhoda), rozešly by se
        /// – a v multiplayeru by hráč se zapnutým ladicím panelem způsobil desync.
        /// </summary>
        [Fact]
        public void Presentation_OnlyReadsState_HashMatchesPureSimulation()
        {
            GameSession viewed = CreateSession();
            GameSession pure = CreateSession();
            var objects = new List<StaticObjectInfo>();
            var fog = new byte[viewed.Map.Width * viewed.Map.Height];

            for (int tick = 0; tick < DeterminismTicks; tick++)
            {
                viewed.RunTick();
                pure.RunTick();

                ReadLikePresentation(viewed, objects, fog);
                Assert.Equal(pure.World.ComputeHash(), viewed.World.ComputeHash());
            }
        }

        /// <summary>
        /// Ukázkový zápas opravdu „žije“: stavitelé těží (suroviny hráčů rostou) a armády
        /// se pohnou. Jinak by kreslení nebylo na čem ověřit.
        /// </summary>
        [Fact]
        public void DemoScenario_BuildersGather_ArmiesMove()
        {
            GameSession session = CreateSession();
            int[] startWealth = { session.World.GetResources(0).Get("wealth"), session.World.GetResources(1).Get("wealth") };
            var startPositions = new Dictionary<int, FixVec2>();
            foreach (Entity entity in session.World.Entities)
            {
                startPositions[entity.Id.Value] = entity.Position;
            }

            for (int tick = 0; tick < 900; tick++)
            {
                session.RunTick();
            }

            Assert.True(session.World.GetResources(0).Get("wealth") > startWealth[0], "Hráč 0 nic nevytěžil.");
            Assert.True(session.World.GetResources(1).Get("wealth") > startWealth[1], "Hráč 1 nic nevytěžil.");
            int moved = 0;
            foreach (Entity entity in session.World.Entities)
            {
                if (startPositions.TryGetValue(entity.Id.Value, out FixVec2 start) && start != entity.Position)
                {
                    moved++;
                }
            }

            Assert.True(moved > 10, "Jednotky se nehýbou (pohnulo se " + moved + ").");
            Assert.Equal(2, session.World.Buildings.Count);
        }

        /// <summary>
        /// Relace provádí kroky podle reálného času: 1 s = 10 kroků; hash pro ladicí
        /// panel je z posledního kontrolního kroku (každý 10.).
        /// </summary>
        [Fact]
        public void Update_RunsTicksByRealTime_AndRecordsHash()
        {
            GameSession session = CreateSession();
            int ticks = 0;
            for (int frame = 0; frame < 61; frame++)
            {
                ticks += session.Update(1.0 / 60.0);
            }

            Assert.Equal(10, ticks);
            Assert.Equal(10, session.World.CurrentTick);
            Assert.Equal(10, session.LastHashTick);
            Assert.Equal(session.World.ComputeHash(), session.LastHash);
            Assert.Equal(10, session.Stats.Count);
        }

        /// <summary>
        /// Mlha z pohledu hráče 0 na startu: nepřátelské jednotky a budova soupeře
        /// (na druhém konci mapy) nejsou vidět, vlastní ano; bez mlhy je vidět vše.
        /// Prezentace nesmí hráči prozradit víc, než ví jeho tým.
        /// </summary>
        [Fact]
        public void Viewer_HidesEnemyInFog_ShowsOwn()
        {
            GameSession session = CreateSession();
            session.RunTick();
            World world = session.World;
            ViewerPerspective viewer = session.Viewer;

            int ownVisible = 0;
            int enemyVisible = 0;
            foreach (Entity entity in world.Entities)
            {
                if (viewer.IsUnitVisible(world, entity))
                {
                    if (entity.OwnerId == 0)
                    {
                        ownVisible++;
                    }
                    else
                    {
                        enemyVisible++;
                    }
                }
            }

            Assert.True(ownVisible > 0);
            Assert.Equal(0, enemyVisible);

            var objects = new List<StaticObjectInfo>();
            StaticObjectCollector.Collect(world, viewer, objects);
            Assert.Equal(1, CountBuildings(objects));
            Assert.Contains(objects, o => o.Kind == KnownObjectKind.Building && o.OwnerId == 0);

            viewer.FogTeam = ViewerPerspective.NoFog;
            StaticObjectCollector.Collect(world, viewer, objects);
            Assert.Equal(2, CountBuildings(objects));
            foreach (Entity entity in world.Entities)
            {
                Assert.True(viewer.IsUnitVisible(world, entity));
            }
        }

        /// <summary>Hotová budova se hlásí se 100 % a stavem „hotová“.</summary>
        [Fact]
        public void Collector_ReportsCompleteBuilding()
        {
            GameSession session = CreateSession();
            var objects = new List<StaticObjectInfo>();
            StaticObjectCollector.Collect(session.World, session.Viewer, objects);
            StaticObjectInfo own = objects.Find(o => o.Kind == KnownObjectKind.Building && o.OwnerId == 0);
            Assert.Equal(BuildingState.Complete, own.State);
            Assert.Equal(100, own.ProgressPercent);
        }

        /// <summary>Dělá se stavem totéž co zobrazení a ladicí panel (jen čtení).</summary>
        private static void ReadLikePresentation(GameSession session, List<StaticObjectInfo> objects, byte[] fog)
        {
            World world = session.World;
            foreach (Entity entity in world.Entities)
            {
                session.Interpolator.TryGet(entity.Id, 0.5f, out _, out _);
                session.Viewer.IsUnitVisible(world, entity);
                world.NavigationDebug.TryGetSlotPosition(entity, out _);
            }

            foreach (MoveGroup group in world.MoveGroups)
            {
                world.NavigationDebug.TryGetFlowField(group.Id, out _);
            }

            for (int team = ViewerPerspective.NoFog; team < 2; team++)
            {
                session.Viewer.FogTeam = team;
                TerrainImages.FillFog(world, team, fog);
                StaticObjectCollector.Collect(world, session.Viewer, objects);
            }

            session.Viewer.FogTeam = 0;
        }

        private static int CountBuildings(List<StaticObjectInfo> objects)
            => objects.FindAll(o => o.Kind == KnownObjectKind.Building).Count;
    }
}
