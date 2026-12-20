using System.Collections.Generic;
using Rts.Game.Logic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy interpolace pozic mezi kroky: jednotka se kreslí plynule mezi
    /// předposlední a poslední pozicí, nová jednotka se neobjeví „odnikud“
    /// a zaniklá se zapomene.
    /// </summary>
    public class PositionInterpolatorTests
    {
        private const float Tolerance = 1e-4f;

        /// <summary>Prázdná mapa 256 × 256 (souš bez ložisek).</summary>
        private static World CreateWorld() => new World(1, TestMaps.OpenLand);

        /// <summary>
        /// Jednotka, která se za krok posunula o 1 dlaždici, je při alfě 0,5 přesně
        /// v polovině – a při alfě 0 na předposlední pozici (obraz je krok pozadu).
        /// </summary>
        [Fact]
        public void Interpolates_BetweenLastTwoTicks()
        {
            World world = CreateWorld();
            Entity unit = world.CreateEntity(0, FixVec2.FromInt(10, 10), Fix.One, 0, Fix.Half);
            var interpolator = new PositionInterpolator();
            interpolator.Capture(world.Entities);

            Move(unit, FixVec2.FromInt(11, 10));
            interpolator.Capture(world.Entities);

            Assert.True(interpolator.TryGet(unit.Id, 0.5f, out float x, out float y));
            Assert.InRange(x, 10.5f - Tolerance, 10.5f + Tolerance);
            Assert.InRange(y, 10f - Tolerance, 10f + Tolerance);

            interpolator.TryGet(unit.Id, 0f, out x, out _);
            Assert.InRange(x, 10f - Tolerance, 10f + Tolerance);
        }

        /// <summary>Nová jednotka má obě pozice stejné – neklouže z počátku mapy.</summary>
        [Fact]
        public void NewUnit_DoesNotSlideFromOrigin()
        {
            World world = CreateWorld();
            var interpolator = new PositionInterpolator();
            interpolator.Capture(world.Entities);
            Entity unit = world.CreateEntity(0, FixVec2.FromInt(50, 60), Fix.One, 0, Fix.Half);
            interpolator.Capture(world.Entities);

            Assert.True(interpolator.TryGet(unit.Id, 0f, out float x, out float y));
            Assert.Equal(50f, x);
            Assert.Equal(60f, y);
        }

        /// <summary>Skok delší než <see cref="PositionInterpolator.TeleportDistanceTiles"/> se neinterpoluje.</summary>
        [Fact]
        public void Teleport_IsNotInterpolated()
        {
            World world = CreateWorld();
            Entity unit = world.CreateEntity(0, FixVec2.FromInt(10, 10), Fix.One, 0, Fix.Half);
            var interpolator = new PositionInterpolator();
            interpolator.Capture(world.Entities);
            Move(unit, FixVec2.FromInt(40, 10));
            interpolator.Capture(world.Entities);

            interpolator.TryGet(unit.Id, 0f, out float x, out _);
            Assert.Equal(40f, x);
        }

        /// <summary>Zaniklá jednotka (není v seznamu) se zapomene – paměť neroste.</summary>
        [Fact]
        public void RemovedUnit_IsForgotten()
        {
            World world = CreateWorld();
            Entity unit = world.CreateEntity(0, FixVec2.FromInt(10, 10), Fix.One, 0, Fix.Half);
            var interpolator = new PositionInterpolator();
            interpolator.Capture(world.Entities);
            interpolator.Capture(new List<Entity>());

            Assert.False(interpolator.TryGet(unit.Id, 0.5f, out _, out _));
            Assert.Equal(0, interpolator.Count);
        }

        /// <summary>
        /// Posune jednotku jako krok simulace. Pozice má interní setter (mění ji jen
        /// simulace), test si proto pomůže reflexí – prezentační kód tohle nikdy nedělá.
        /// </summary>
        private static void Move(Entity unit, FixVec2 position)
        {
            typeof(Entity).GetProperty(nameof(Entity.Position))!.SetValue(unit, position);
        }
    }
}
