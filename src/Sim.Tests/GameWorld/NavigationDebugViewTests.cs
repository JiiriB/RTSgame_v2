using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Rts.Sim.Systems.Pathfinding;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Testy ladicího pohledu na data pohybu (<see cref="NavigationDebugView"/>, úkol 6.1)
    /// a vzhledu ložisek v datech. Ladicí panel prezentace musí stav JEN ČÍST.
    /// </summary>
    public class NavigationDebugViewTests
    {
        /// <summary>Počet jednotek skupiny – dost na společný flow field.</summary>
        private const int CrowdSize = 12;

        /// <summary>
        /// Velká skupina má flow field; pohled ho vrátí, jednotky po příchodu ukážou
        /// své cílové místo – a dotazy nezmění hash stavu ani výsledek dalších kroků
        /// (porovnání s druhou simulací, které se nikdo neptá).
        /// </summary>
        [Fact]
        public void DebugQueries_ReturnData_AndDoNotChangeState()
        {
            Simulation viewed = CreateCrowdSimulation(out List<EntityId> ids);
            Simulation pure = CreateCrowdSimulation(out _);
            var target = new TileCoord(60, 30).Center;
            viewed.Step(new List<Command> { new MoveCommand(0, 0, ids, target) });
            pure.Step(new List<Command> { new MoveCommand(0, 0, ids, target) });

            bool sawField = false;
            bool sawSlot = false;
            for (int tick = 0; tick < 400; tick++)
            {
                World world = viewed.World;
                foreach (MoveGroup group in world.MoveGroups)
                {
                    sawField |= world.NavigationDebug.TryGetFlowField(group.Id, out FlowField? _);
                }

                foreach (Entity entity in world.Entities)
                {
                    sawSlot |= world.NavigationDebug.TryGetSlotPosition(entity, out FixVec2 _);
                }

                Assert.Equal(pure.World.ComputeHash(), world.ComputeHash());
                viewed.Step(new List<Command>());
                pure.Step(new List<Command>());
            }

            Assert.True(sawField, "Skupina 12 jednotek měla mít flow field.");
            Assert.True(sawSlot, "Jednotky u cíle měly mít cílová místa.");
        }

        /// <summary>
        /// Ladicí pohled počítá cílová místa bit po bitu stejně jako simulace:
        /// jdoucí jednotka, které simulace přidělila místo, má na něm cíl pohybu
        /// (<c>Entity.AssignSlot</c> nastaví <see cref="Entity.MoveTarget"/> na místo).
        /// Pohled místo spočítá znovu mimo cache simulace – musí vyjít přesně stejně,
        /// jinak by ladicí panel ukazoval místa, kam jednotky nejdou.
        /// </summary>
        [Fact]
        public void SlotPosition_EqualsSimulationsSlot()
        {
            Simulation simulation = CreateCrowdSimulation(out List<EntityId> ids);
            simulation.Step(new List<Command> { new MoveCommand(0, 0, ids, new TileCoord(60, 30).Center) });
            int checkedSlots = 0;
            for (int tick = 0; tick < 600; tick++)
            {
                foreach (Entity entity in simulation.World.Entities)
                {
                    if (entity.HasMoveTarget && simulation.World.NavigationDebug.TryGetSlotPosition(entity, out FixVec2 slot))
                    {
                        Assert.Equal(entity.MoveTarget, slot);
                        checkedSlots++;
                    }
                }

                simulation.Step(new List<Command>());
            }

            Assert.True(checkedSlots > CrowdSize, "Jednotky nedostaly cílová místa (" + checkedSlots + " kontrol).");
        }

        /// <summary>
        /// Ložiska mají v datech zástupný vzhled (<c>visual</c>, jako jednotky a budovy) –
        /// prezentace podle něj kreslí strom jako zelený válec atd.
        /// </summary>
        [Fact]
        public void DepositTypes_HaveVisuals()
        {
            foreach (DepositTypeDef type in TestMaps.Data.DepositTypes)
            {
                Assert.Contains(type.Visual.Shape, VisualDef.AllowedShapes);
                Assert.Matches("^#[0-9A-Fa-f]{6}$", type.Visual.Color);
            }
        }

        /// <summary>Neplatný tvar ve vzhledu ložiska se ohlásí už při startu (validace dat).</summary>
        [Fact]
        public void InvalidDepositVisual_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(GameDataLoader.DepositsFile, root => root["deposit_types"]![0]!["visual"]!["shape"] = "pyramid");
            data.AssertError(GameDataLoader.DepositsFile, "shape", "pyramid");
        }

        private static Simulation CreateCrowdSimulation(out List<EntityId> ids)
        {
            var simulation = new Simulation(7, TestMaps.OpenLand);
            ids = new List<EntityId>();
            for (int i = 0; i < CrowdSize; i++)
            {
                var tile = new TileCoord(20 + (i % 4), 20 + (i / 4));
                ids.Add(simulation.World.CreateTestUnit(0, tile.Center, Fix.FromFraction(3, 10)).Id);
            }

            return simulation;
        }
    }
}
