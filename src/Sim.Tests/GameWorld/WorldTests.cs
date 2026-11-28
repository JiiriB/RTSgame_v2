using System;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Testy stavu světa: vytváření entit, hash a snapshot.
    /// </summary>
    public class WorldTests
    {
        /// <summary>
        /// ID se přidělují vzestupně od 1 a seznam entit je seřazený podle ID.
        /// Na tom stojí pravidlo „entity se zpracovávají podle EntityId vzestupně“.
        /// </summary>
        [Fact]
        public void CreateEntity_AssignsAscendingIdsInOrder()
        {
            var world = new World(1);
            for (int i = 0; i < 5; i++)
            {
                world.CreateEntity(0, FixVec2.Zero, Fix.One);
            }

            for (int i = 0; i < world.Entities.Count; i++)
            {
                Assert.Equal(new EntityId(i + 1), world.Entities[i].Id);
            }
        }

        /// <summary>Vyhledání podle ID najde existující entitu a nenajde neexistující.</summary>
        [Fact]
        public void TryGetEntity_FindsOnlyExisting()
        {
            var world = new World(1);
            Entity created = world.CreateEntity(3, FixVec2.FromInt(1, 2), Fix.One);

            Assert.True(world.TryGetEntity(created.Id, out Entity? found));
            Assert.Same(created, found);
            Assert.False(world.TryGetEntity(new EntityId(99), out _));
            Assert.False(world.TryGetEntity(EntityId.None, out _));
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() => world.GetEntity(new EntityId(99)));
        }

        /// <summary>Neplatné vstupy (záporná rychlost, pozice mimo svět) zastaví vytvoření hned.</summary>
        [Fact]
        public void CreateEntity_RejectsInvalidInput()
        {
            var world = new World(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateEntity(0, FixVec2.Zero, -Fix.One));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateEntity(0, FixVec2.FromInt(-1, 0), Fix.One));
            Assert.Empty(world.Entities);
        }

        /// <summary>
        /// Hash reaguje na změnu každého druhu dat: přidání entity i odlišná
        /// pozice / vlastník / rychlost. Pole, které by v hashi chybělo,
        /// by umožnilo neodhalený desync.
        /// </summary>
        [Fact]
        public void ComputeHash_ReactsToEachEntityField()
        {
            ulong Hash(int owner, FixVec2 position, Fix speed)
            {
                var world = new World(1);
                world.CreateEntity(owner, position, speed);
                return world.ComputeHash();
            }

            ulong baseline = Hash(0, FixVec2.FromInt(5, 5), Fix.One);
            Assert.Equal(baseline, Hash(0, FixVec2.FromInt(5, 5), Fix.One));
            Assert.NotEqual(baseline, Hash(1, FixVec2.FromInt(5, 5), Fix.One));
            Assert.NotEqual(baseline, Hash(0, new FixVec2(Fix.FromInt(5), Fix.FromInt(5) + Fix.Epsilon), Fix.One));
            Assert.NotEqual(baseline, Hash(0, FixVec2.FromInt(5, 5), Fix.Half));
            Assert.NotEqual(baseline, new World(1).ComputeHash());
        }

        /// <summary>
        /// Snapshot zachová všechna data entity včetně cíle pohybu
        /// a jeho načtení dá stejný hash. (Plná kontrola „pokračuje stejně“
        /// je v <see cref="DeterminismTests"/>.)
        /// </summary>
        [Fact]
        public void Snapshot_RoundTripPreservesHashAndData()
        {
            var simulation = new Simulation(5);
            Entity unit = simulation.World.CreateEntity(2, FixVec2.FromInt(3, 4), Fix.Half);
            simulation.Step(new[] { new MoveCommand(2, 0, unit.Id, FixVec2.FromInt(50, 60)) });

            World loaded = RoundTrip(simulation.World);

            Assert.Equal(simulation.World.ComputeHash(), loaded.ComputeHash());
            Entity copy = loaded.GetEntity(unit.Id);
            Assert.Equal(unit.Position, copy.Position);
            Assert.True(copy.HasMoveTarget);
            Assert.Equal(FixVec2.FromInt(50, 60), copy.MoveTarget);
            Assert.Equal(simulation.World.Random.State, loaded.Random.State);
            Assert.Equal(1, loaded.CurrentTick);

            // Po načtení se musí přidělovat další ID, ne znovu ta stará.
            Assert.Equal(new EntityId(2), loaded.CreateEntity(0, FixVec2.Zero, Fix.One).Id);
        }

        /// <summary>Cizí data se jako snapshot nenačtou – chyba se ohlásí hned.</summary>
        [Fact]
        public void ReadSnapshot_RejectsGarbage()
        {
            using var reader = new BinaryReader(new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
            Assert.Throws<InvalidDataException>(() => World.ReadSnapshot(reader));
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
            return World.ReadSnapshot(reader);
        }
    }
}
