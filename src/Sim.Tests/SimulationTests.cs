using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests
{
    /// <summary>
    /// Testy kroku simulace, Commandů (MoveCommand, StopCommand) a pohybu.
    /// </summary>
    public class SimulationTests
    {
        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        /// <summary>Každý krok zvýší číslo kroku o 1.</summary>
        [Fact]
        public void Step_AdvancesTick()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            simulation.Step(NoCommands);
            simulation.Step(NoCommands);
            Assert.Equal(2, simulation.World.CurrentTick);
        }

        /// <summary>
        /// Command určený pro jiný krok je chyba síťové vrstvy / replaye,
        /// ne neplatný tah hráče – simulace ho musí odmítnout výjimkou.
        /// Tichá tolerance by v multiplayeru vedla k desyncu.
        /// </summary>
        [Fact]
        public void Step_ThrowsForCommandFromAnotherTick()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.Zero, Fix.One);

            Assert.Throws<ArgumentException>(() =>
                simulation.Step(new[] { new MoveCommand(0, 5, unit.Id, FixVec2.FromInt(3, 0)) }));
        }

        /// <summary>
        /// Jednotka jde rychlostí 1 dlaždice/krok k cíli 10 dlaždic daleko.
        /// Ověřuje:
        /// 1) nedorazí dřív než za 10 kroků – nikdy nepřekročí svou rychlost;
        /// 2) dorazí nejpozději v 11. kroku a stojí PŘESNĚ v cíli
        ///    (přichycení k cíli, žádné kmitání kolem něj).
        ///
        /// Proč 11 a ne přesně 10: směr (0,6; 0,8) se ve fixed-pointu zaokrouhlí
        /// k nule (614/1024 a 819/1024), takže každý krok je o zlomek procenta
        /// kratší. Zaokrouhlení k nule je záměr – jednotka tak nikdy nejde
        /// rychleji, než smí, a ztratí nanejvýš jeden krok.
        /// </summary>
        [Fact]
        public void MoveCommand_UnitReachesTargetExactlyAndNeverTooFast()
        {
            const int IdealTicks = 10;
            const int MaxTicks = IdealTicks + 1;

            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.FromInt(0, 0), Fix.One);
            FixVec2 target = FixVec2.FromInt(6, 8); // vzdálenost přesně 10

            simulation.Step(new[] { new MoveCommand(0, 0, unit.Id, target) });
            int ticks = 1;
            while (unit.HasMoveTarget && ticks < MaxTicks)
            {
                simulation.Step(NoCommands);
                ticks++;
            }

            Assert.False(unit.HasMoveTarget, $"Jednotka nedorazila ani za {MaxTicks} kroků.");
            Assert.InRange(ticks, IdealTicks, MaxTicks);
            Assert.Equal(target, unit.Position);
        }

        /// <summary>
        /// Šikmý pohyb s „nekulatými“ souřadnicemi taky skončí přesně v cíli
        /// (zaokrouhlovací chyby se nesčítají do nekonečna).
        /// </summary>
        [Fact]
        public void MoveCommand_DiagonalWithFractionsEndsExactlyAtTarget()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.FromInt(1, 1), Fix.FromFraction(3, 10));
            var target = new FixVec2(Fix.FromRaw(54_321), Fix.FromRaw(12_345));

            simulation.Step(new[] { new MoveCommand(0, 0, unit.Id, target) });
            for (int i = 0; i < 1000 && unit.HasMoveTarget; i++)
            {
                simulation.Step(NoCommands);
            }

            Assert.Equal(target, unit.Position);
        }

        /// <summary>
        /// Příkaz cizí jednotce, neexistující jednotce nebo na cíl mimo svět
        /// se zahodí a nic nezmění. Chrání proti upraveným klientům i chybám UI.
        /// </summary>
        [Fact]
        public void InvalidCommands_AreRejectedWithoutChangingState()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.FromInt(5, 5), Fix.One);

            simulation.Step(new Command[]
            {
                new MoveCommand(1, 0, unit.Id, FixVec2.FromInt(9, 9)),                         // cizí hráč
                new MoveCommand(0, 0, new EntityId(42), FixVec2.FromInt(9, 9)),                // neexistuje
                new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(-1, 5)),                        // mimo svět
                new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(TestMaps.OpenLandSize, 5)),           // pravý okraj už k mapě nepatří
                new StopCommand(1, 0, unit.Id),                                                // cizí hráč
            });

            Assert.Equal(5, simulation.LastRejectedCommandCount);
            Assert.False(unit.HasMoveTarget);
            Assert.Equal(FixVec2.FromInt(5, 5), unit.Position);
        }

        /// <summary>StopCommand zastaví jednotku na místě.</summary>
        [Fact]
        public void StopCommand_StopsMovingUnit()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.Zero, Fix.One);

            simulation.Step(new[] { new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(100, 0)) });
            simulation.Step(new[] { new StopCommand(0, 1, unit.Id) });
            FixVec2 stoppedAt = unit.Position;
            simulation.Step(NoCommands);

            Assert.False(unit.HasMoveTarget);
            Assert.Equal(0, unit.MoveOrderId);
            Assert.Equal(stoppedAt, unit.Position);

            // Za jeden krok ušla nejvýš svou rychlost (1 dlaždici) – ne přesně
            // podél osy X: míří na střed další dlaždice cesty (1,5; 0,5).
            Assert.NotEqual(FixVec2.Zero, stoppedAt);
            Assert.True(stoppedAt.LengthSquared() <= Fix.One);
        }

        /// <summary>
        /// Příkazy JEDNOHO hráče ve stejném kroku se vykonají v pořadí, v jakém
        /// je vydal – poslední vyhrává. Řazení podle hráče je stabilní.
        /// </summary>
        [Fact]
        public void CommandsOfOnePlayer_KeepTheirOrder()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(0, FixVec2.Zero, Fix.One);

            simulation.Step(new Command[]
            {
                new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(10, 0)),
                new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(0, 10)),
            });

            Assert.Equal(FixVec2.FromInt(0, 10), unit.MoveTarget);
        }
    }
}
