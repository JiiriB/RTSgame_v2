using System;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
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
            var world = new World(1, TestMaps.OpenLand);
            for (int i = 0; i < 5; i++)
            {
                world.CreateTestUnit(0, FixVec2.Zero, Fix.One);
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
            var world = new World(1, TestMaps.OpenLand);
            Entity created = world.CreateTestUnit(3, FixVec2.FromInt(1, 2), Fix.One);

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
            var world = new World(1, TestMaps.OpenLand);
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateTestUnit(0, FixVec2.Zero, -Fix.One));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateTestUnit(0, FixVec2.FromInt(-1, 0), Fix.One));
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
                var world = new World(1, TestMaps.OpenLand);
                world.CreateTestUnit(owner, position, speed);
                return world.ComputeHash();
            }

            ulong baseline = Hash(0, FixVec2.FromInt(5, 5), Fix.One);
            Assert.Equal(baseline, Hash(0, FixVec2.FromInt(5, 5), Fix.One));
            Assert.NotEqual(baseline, Hash(1, FixVec2.FromInt(5, 5), Fix.One));
            Assert.NotEqual(baseline, Hash(0, new FixVec2(Fix.FromInt(5), Fix.FromInt(5) + Fix.Epsilon), Fix.One));
            Assert.NotEqual(baseline, Hash(0, FixVec2.FromInt(5, 5), Fix.Half));
            Assert.NotEqual(baseline, new World(1, TestMaps.OpenLand).ComputeHash());
        }

        /// <summary>
        /// Snapshot zachová všechna data entity včetně cíle pohybu
        /// a jeho načtení dá stejný hash. (Plná kontrola „pokračuje stejně“
        /// je v <see cref="DeterminismTests"/>.)
        /// </summary>
        [Fact]
        public void Snapshot_RoundTripPreservesHashAndData()
        {
            var simulation = new Simulation(5, TestMaps.OpenLand);
            Entity unit = simulation.World.CreateTestUnit(2, FixVec2.FromInt(3, 4), Fix.Half);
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
            Assert.Equal(new EntityId(2), loaded.CreateTestUnit(0, FixVec2.Zero, Fix.One).Id);
        }

        /// <summary>Cizí data se jako snapshot nenačtou – chyba se ohlásí hned.</summary>
        [Fact]
        public void ReadSnapshot_RejectsGarbage()
        {
            using var reader = new BinaryReader(new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
            Assert.Throws<InvalidDataException>(() => World.ReadSnapshot(reader, TestMaps.OpenLand));
        }

        /// <summary>
        /// Svět na mapě převezme ložiska v pořadí ze souboru mapy. Dostanou ID
        /// 1, 2… dřív než jednotky (společná řada ID) – stejná mapa = stejná ID.
        /// </summary>
        [Fact]
        public void World_CreatesDepositsFromMap_BeforeUnits()
        {
            Map map = MapWithDeposits("stone_quarry_large 10 12", "berry_bush 3 4");
            var world = new World(1, map);

            Assert.Equal(2, world.Deposits.Count);
            Assert.Equal(new EntityId(1), world.Deposits[0].Id);
            Assert.Equal("stone", world.Deposits[0].ResourceId);
            Assert.Equal(new TileCoord(10, 12), world.Deposits[0].Origin);
            Assert.Equal(TestMaps.Data.GetDepositType("stone_quarry_large").Amount, world.Deposits[0].Amount);
            Assert.False(world.Deposits[0].IsDepleted);
            Assert.True(world.TryGetDeposit(new EntityId(2), out ResourceDeposit? food));
            Assert.Equal("food", food!.ResourceId);

            Entity unit = world.CreateTestUnit(0, FixVec2.FromInt(5, 5), Fix.One);
            Assert.Equal(new EntityId(3), unit.Id);
            Assert.False(world.TryGetDeposit(unit.Id, out _));
            Assert.False(world.TryGetEntity(new EntityId(1), out _));
        }

        /// <summary>
        /// Ložiska jsou dynamický stav, a proto jsou v hashi: jiný typ, poloha
        /// nebo ložisko navíc = jiný hash. (Statický terén v hashi není –
        /// viz <see cref="Data.MapSurfaceLayerTests"/>.)
        /// </summary>
        [Fact]
        public void ComputeHash_IncludesDeposits()
        {
            ulong baseline = new World(1, MapWithDeposits("stone_quarry_large 10 12")).ComputeHash();
            Assert.Equal(baseline, new World(1, MapWithDeposits("stone_quarry_large 10 12")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, MapWithDeposits("iron_mine_large 10 12")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, MapWithDeposits("stone_quarry_large 12 10")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, TestMaps.OpenLand).ComputeHash());

            var withExtra = new World(1, MapWithDeposits("stone_quarry_large 10 12"));
            withExtra.CreateDeposit(TestMaps.Data.GetDepositType("tree"), new TileCoord(30, 30));
            Assert.NotEqual(baseline, withExtra.ComputeHash());
        }

        /// <summary>Snapshot uloží a obnoví i ložiska; hash se nezmění.</summary>
        [Fact]
        public void Snapshot_PreservesDeposits()
        {
            Map map = MapWithDeposits("stone_quarry_large 10 12", "gold_mine_large 100 3");
            var world = new World(9, map);
            world.CreateTestUnit(1, FixVec2.FromInt(20, 20), Fix.Half);

            World loaded = RoundTrip(world, map);

            Assert.Equal(world.ComputeHash(), loaded.ComputeHash());
            Assert.Equal(2, loaded.Deposits.Count);
            Assert.Equal("wealth", loaded.Deposits[1].ResourceId);
            Assert.Equal(new TileCoord(100, 3), loaded.Deposits[1].Origin);
            Assert.Equal(3, loaded.Deposits[1].Height);
            Assert.True(loaded.TryGetDeposit(new EntityId(2), out _));
        }

        /// <summary>
        /// Snapshot je svázaný s mapou (otisk herní vrstvy): načíst ho s jinou
        /// mapou nejde – jednotky by se ocitly ve skalách nebo mimo mapu.
        /// </summary>
        [Fact]
        public void ReadSnapshot_RejectsDifferentMap()
        {
            var world = new World(1, TestMaps.OpenLand);
            Map other = TestMaps.Parse(new MapTextBuilder(TestMaps.OpenLandSize, TestMaps.OpenLandSize) { Terrain = (x, y) => y == 0 ? '#' : '.' }.Build());

            InvalidDataException error = Assert.Throws<InvalidDataException>(() => RoundTrip(world, other));
            Assert.Contains("jiné mapě", error.Message, StringComparison.Ordinal);
        }

        /// <summary>
        /// Hranice světa = rozměry mapy (i nečtvercové): jednotku nejde vytvořit
        /// mimo mapu a příkaz k přesunu mimo mapu je neplatný.
        /// </summary>
        [Fact]
        public void WorldBounds_FollowMapSize()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, 300).Build());
            var world = new World(1, map);

            Assert.True(world.IsInsideWorld(FixVec2.FromInt(127, 299)));
            Assert.False(world.IsInsideWorld(FixVec2.FromInt(128, 10)));
            Assert.False(world.IsInsideWorld(FixVec2.FromInt(10, 300)));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateTestUnit(0, FixVec2.FromInt(200, 10), Fix.One));

            Entity unit = world.CreateTestUnit(0, FixVec2.FromInt(10, 250), Fix.One);
            Assert.True(new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(100, 290)).IsValid(world));
            Assert.False(new MoveCommand(0, 0, unit.Id, FixVec2.FromInt(150, 290)).IsValid(world));
        }

        /// <summary>
        /// Týmy (úkol 3.4): bez nastavení hraje každý hráč sám za sebe; s nastavením
        /// 2v2 jsou spojenci jen hráči stejného týmu. Hráč je vždy spojencem sám sobě.
        /// </summary>
        [Fact]
        public void Teams_DefaultEveryoneAlone_ConfiguredTwoVsTwo()
        {
            var alone = new World(1, TestMaps.OpenLand);
            Assert.True(alone.AreAllies(3, 3));
            Assert.False(alone.AreAllies(0, 1));

            var twoVsTwo = new World(1, TestMaps.OpenLand, new[] { 0, 0, 1, 1 });
            Assert.True(twoVsTwo.AreAllies(0, 1));
            Assert.True(twoVsTwo.AreAllies(2, 3));
            Assert.False(twoVsTwo.AreAllies(1, 2));
            Assert.Equal(4, twoVsTwo.TeamOf(4)); // neuvedený hráč = vlastní tým
        }

        /// <summary>
        /// Neplatné týmy a vlastníci se odmítnou hned: tým i vlastník musí být
        /// 0 až 7 (nejvýš 8 hráčů). Jinak by tabulka týmů neměla pro hráče záznam.
        /// </summary>
        [Fact]
        public void Teams_RejectInvalidValues()
        {
            Assert.Throws<ArgumentException>(() => new World(1, TestMaps.OpenLand, new[] { 0, Map.MaxPlayers }));
            Assert.Throws<ArgumentException>(() => new World(1, TestMaps.OpenLand, new[] { -1 }));
            Assert.Throws<ArgumentException>(() => new World(1, TestMaps.OpenLand, new int[Map.MaxPlayers + 1]));

            var world = new World(1, TestMaps.OpenLand);
            Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateTestUnit(Map.MaxPlayers, FixVec2.FromInt(5, 5), Fix.One));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.TeamOf(-1));
        }

        /// <summary>
        /// Týmy jsou součást stavu: jiné rozdělení = jiný hash (kontrola desyncu
        /// pozná klienty s jiným nastavením zápasu) a snapshot je zachová.
        /// </summary>
        [Fact]
        public void Teams_AreInHashAndSnapshot()
        {
            var twoVsTwo = new World(1, TestMaps.OpenLand, new[] { 0, 0, 1, 1 });
            Assert.NotEqual(new World(1, TestMaps.OpenLand).ComputeHash(), twoVsTwo.ComputeHash());

            World loaded = RoundTrip(twoVsTwo);
            Assert.Equal(twoVsTwo.ComputeHash(), loaded.ComputeHash());
            Assert.True(loaded.AreAllies(0, 1));
            Assert.False(loaded.AreAllies(1, 2));
        }

        /// <summary>Mapa 256 × 256 ze souše se zadanými ložisky.</summary>
        private static Map MapWithDeposits(params string[] deposits)
        {
            var builder = new MapTextBuilder(TestMaps.OpenLandSize, TestMaps.OpenLandSize);
            builder.Deposits.AddRange(deposits);
            return TestMaps.Parse(builder.Build());
        }

        private static World RoundTrip(World world) => RoundTrip(world, TestMaps.OpenLand);

        private static World RoundTrip(World world, Map map)
        {
            var stream = new MemoryStream();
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
