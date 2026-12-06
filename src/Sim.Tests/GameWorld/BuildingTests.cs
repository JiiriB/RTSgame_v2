using System;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Hotová budova ve světě (úkol 4.2 – sklad pro těžbu): blokuje dlaždice,
    /// vidí do okolí, je ve znalosti týmů podle stejných pravidel jako ložiska
    /// a je součástí hashe i snapshotu.
    /// </summary>
    public class BuildingTests
    {
        /// <summary>
        /// Budova zablokuje své dlaždice a tým vlastníka ji zná hned; nepřítel,
        /// který místo nevidí, o ní neví – pozná ji, až místo uvidí
        /// (CLAUDE.md: „nepřátelskou budovu pozná až v dohledu“).
        /// </summary>
        [Fact]
        public void Building_BlocksTiles_OwnerKnowsIt_EnemyOnlyWhenSeen()
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(30, 30));

            Assert.True(world.Obstacles.IsBlocked(30, 30));
            Assert.True(world.Obstacles.IsBlocked(33, 33));
            Assert.False(world.Obstacles.IsBlocked(34, 33));

            KnownObject? own = world.Fog.GetKnowledge(world.TeamOf(0)).Find(main.Id);
            Assert.NotNull(own);
            Assert.Equal(KnownObjectKind.Building, own!.Kind);
            Assert.Equal(0, own.OwnerId);
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(1)).Find(main.Id));

            // Nepřátelský stavitel přijde do dohledu → nepřítel budovu pozná.
            world.Builder(40, 31, owner: 1);
            simulation.Run(1);
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(main.Id));
        }

        /// <summary>Budova vidí do okolí (dohled z dat) – tým vlastníka vidí dlaždice kolem ní.</summary>
        [Fact]
        public void Building_HasSight()
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map());
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(60, 60));

            Assert.Equal(TileVisibility.Visible, world.Fog.GetVisibility(world.TeamOf(0), new TileCoord(64, 62)));
            Assert.Equal(TileVisibility.Unexplored, world.Fog.GetVisibility(world.TeamOf(0), new TileCoord(100, 100)));
            Assert.Equal(TileVisibility.Unexplored, world.Fog.GetVisibility(world.TeamOf(1), new TileCoord(64, 62)));
        }

        /// <summary>Budova se nesmí překrývat s ložiskem ani zakrýt jednotku; neplatný hráč je chyba.</summary>
        [Fact]
        public void InvalidPlacement_IsRejected()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 31 31");
            World world = EconomyWorld.Create(map).World;
            world.Builder(50, 50);

            Assert.Throws<ArgumentException>(() => world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(30, 30)));
            Assert.Throws<ArgumentException>(() => world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(49, 49)));
            Assert.Throws<ArgumentException>(() => world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(126, 10)));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateBuilding(9, EconomyWorld.ElfMain, new TileCoord(70, 70)));
        }

        /// <summary>
        /// Pohyb se budově vyhne: tým ji zná, takže cesta vede kolem
        /// a jednotka skončí na druhé straně (budova je dynamická překážka jako ložisko).
        /// </summary>
        [Fact]
        public void Units_WalkAroundBuilding()
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map());
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(40, 38));
            Entity unit = world.Builder(36, 40);

            simulation.Order(tick => new MoveCommand(0, tick, unit.Id, new TileCoord(48, 40).Center));
            simulation.RunUntil(() => !unit.HasMoveTarget, 400, "jednotka dojde kolem budovy");
            Assert.Equal(new TileCoord(48, 40), TileCoord.FromPosition(unit.Position));
        }

        /// <summary>
        /// Hash i snapshot obsahují budovy a budovy ve znalosti týmů: jiná
        /// budova = jiný hash, po načtení stejný hash a stejné pokračování.
        /// </summary>
        [Fact]
        public void Building_IsInHashAndSnapshot()
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map());
            World world = simulation.World;
            ulong before = world.ComputeHash();
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(30, 30));
            Assert.NotEqual(before, world.ComputeHash());

            World loaded = RoundTrip(world);
            Assert.Equal(world.ComputeHash(), loaded.ComputeHash());
            Building copy = Assert.Single(loaded.Buildings);
            Assert.Equal(EconomyWorld.ElfMain.Id, copy.Type.Id);
            Assert.True(loaded.Obstacles.IsBlocked(31, 31));
            Assert.NotNull(loaded.Fog.GetKnowledge(loaded.TeamOf(0)).Find(copy.Id));

            var original = new Simulation(world);
            var restored = new Simulation(loaded);
            original.Run(20);
            restored.Run(20);
            Assert.Equal(original.World.ComputeHash(), restored.World.ComputeHash());
        }

        /// <summary>Uloží a hned načte svět (snapshot v paměti).</summary>
        internal static World RoundTrip(World world)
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
    }
}
