using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy SKUTEČNÝCH testovacích map v <c>data/maps/</c> (generuje je
    /// <c>tools/MapGenerator</c>): rozměry, hratelnost a ložiska.
    /// </summary>
    /// <remarks>
    /// Mapy jsou vstupem pro testy pohybu, těžby a výkonu v dalších úkolech.
    /// Kdyby se nějaký hráč nedostal ke svým surovinám, ty testy by selhávaly
    /// z důvodu, který s nimi nesouvisí – proto se hratelnost hlídá tady.
    /// </remarks>
    public class TestMapContentTests
    {
        /// <summary>Do této vzdálenosti (v dlaždicích) od startu musí být každá surovina.</summary>
        private const int BaseRadius = 30;

        /// <summary>Mapa pro 2 hráče: 256 × 256, 2 starty.</summary>
        [Fact]
        public void TwoPlayerMap_Is256WithTwoPlayers()
        {
            Map map = Load(TestMaps.TwoPlayerMapFile);
            Assert.Equal(256, map.Width);
            Assert.Equal(256, map.Height);
            Assert.Equal(2, map.PlayerCount);
        }

        /// <summary>Mapa pro 8 hráčů: 512 × 512, 8 startů.</summary>
        [Fact]
        public void EightPlayerMap_Is512WithEightPlayers()
        {
            Map map = Load(TestMaps.EightPlayerMapFile);
            Assert.Equal(512, map.Width);
            Assert.Equal(512, map.Height);
            Assert.Equal(8, map.PlayerCount);
        }

        /// <summary>
        /// Mapa obsahuje ložiska všech surovin z <c>resources.json</c> (zadání: všech 6).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void Map_HasDepositsOfAllResources(string file)
        {
            Map map = Load(file);
            Assert.Equal(6, TestMaps.Data.Resources.Count);
            foreach (ResourceDef resource in TestMaps.Data.Resources)
            {
                Assert.Contains(map.Deposits, deposit => deposit.ResourceId == resource.Id);
            }
        }

        /// <summary>
        /// Každý hráč startuje na souši a všichni jsou ve STEJNÉ pozemní oblasti
        /// – pozemní armády se k sobě dostanou (jinak by se nedalo vyhrát).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void AllStarts_AreOnLand_AndMutuallyReachable(string file)
        {
            Map map = Load(file);
            int ground = TestMaps.Movement("ground");
            foreach (TileCoord start in map.StartPositions)
            {
                Assert.Equal("land", map.GetTerrainType(start.X, start.Y).Id);
                Assert.True(map.Regions.AreConnected(ground, map.StartPositions[0], start), "Start " + start + " je odříznutý.");
            }
        }

        /// <summary>
        /// Každý hráč má do <see cref="BaseRadius"/> dlaždic od startu ložisko
        /// KAŽDÉ suroviny, na které dojde pěšky (stejná pozemní oblast).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void EachStart_HasAllResourcesNearbyAndReachable(string file)
        {
            Map map = Load(file);
            int ground = TestMaps.Movement("ground");
            foreach (TileCoord start in map.StartPositions)
            {
                foreach (ResourceDef resource in TestMaps.Data.Resources)
                {
                    bool found = false;
                    foreach (MapDeposit deposit in map.Deposits)
                    {
                        int dx = deposit.Origin.X - start.X;
                        int dy = deposit.Origin.Y - start.Y;
                        found |= deposit.ResourceId == resource.Id
                            && dx * dx + dy * dy <= BaseRadius * BaseRadius
                            && map.Regions.AreConnected(ground, start, deposit.Origin);
                    }

                    Assert.True(found, "Hráč na " + start + " nemá poblíž dosažitelné " + resource.Id + ".");
                }
            }
        }

        /// <summary>
        /// Ostrov: na obou mapách jsou ložiska, na která pozemní jednotka nedojde,
        /// ale hybridní ano – mapy tak pokrývají i scénář „nedosažitelný cíl“ (úkol 3.1).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void Island_HasDepositsOnlyHybridCanReach(string file)
        {
            Map map = Load(file);
            int ground = TestMaps.Movement("ground");
            int hybrid = TestMaps.Movement("hybrid");
            TileCoord start = map.StartPositions[0];

            var islandDeposits = new List<MapDeposit>();
            foreach (MapDeposit deposit in map.Deposits)
            {
                if (!map.Regions.AreConnected(ground, start, deposit.Origin))
                {
                    islandDeposits.Add(deposit);
                }
            }

            Assert.NotEmpty(islandDeposits);
            foreach (MapDeposit deposit in islandDeposits)
            {
                Assert.True(map.Regions.AreConnected(hybrid, start, deposit.Origin));
            }
        }

        /// <summary>
        /// Mapa pro 2 hráče je bodově souměrná podle středu (terén, starty
        /// i ložiska) – oba hráči mají přesně stejné podmínky.
        /// </summary>
        [Fact]
        public void TwoPlayerMap_IsPointSymmetric()
        {
            Map map = Load(TestMaps.TwoPlayerMapFile);
            int last = map.Width - 1;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    Assert.Equal(map.GetTerrain(x, y), map.GetTerrain(last - x, last - y));
                }
            }

            Assert.Equal(new TileCoord(last - map.StartPositions[0].X, last - map.StartPositions[0].Y), map.StartPositions[1]);
            // Otočený obdélník w × h s rohem (x, y) má roh (last − x − w + 1, last − y − h + 1).
            foreach (MapDeposit deposit in map.Deposits)
            {
                var mirror = new TileCoord(last - deposit.Origin.X - deposit.Type.Width + 1, last - deposit.Origin.Y - deposit.Type.Height + 1);
                Assert.Contains(map.Deposits, d => d.Origin == mirror && d.Type == deposit.Type);
            }
        }

        /// <summary>
        /// Grafická vrstva testovacích map je platná a má stejné rozměry
        /// jako herní (načítá ji prezentace, ne simulace).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void SurfaceLayer_IsValidAndMatchesSize(string file)
        {
            Map map = Load(file);
            MapSurfaceLayer surface = MapSurfaceLoader.Load(TestMaps.RepoMapPath(file), SurfaceCatalog.Load(RepoPaths.DataDirectory));
            Assert.Equal(map.Width, surface.Width);
            Assert.Equal(map.Height, surface.Height);
        }

        private static Map Load(string file) => MapLoader.Load(TestMaps.RepoMapPath(file), TestMaps.Data);
    }
}
