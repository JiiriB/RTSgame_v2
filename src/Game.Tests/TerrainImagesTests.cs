using System;
using System.IO;
using Rts.Game.Logic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy obrazových dat terénu: indexová splatmapa z grafické vrstvy,
    /// voda a skály z herní vrstvy a mlha války.
    /// </summary>
    public class TerrainImagesTests
    {
        private static readonly Lazy<Map> TwoPlayerMap = new Lazy<Map>(
            () => MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), TestMaps.Data));

        private static MapSurfaceLayer LoadSurfaces()
            => MapSurfaceLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), SurfaceCatalog.Load(RepoPaths.DataDirectory));

        /// <summary>
        /// Pixel [x, y] splatmapy = povrch dlaždice [x, y] (řádky shora dolů). Prohozené
        /// osy nebo převrácené řádky by terén vykreslily zrcadlově k herní vrstvě –
        /// voda by se kreslila jinde, než kudy jednotky opravdu nemohou.
        /// </summary>
        [Fact]
        public void SurfaceIndices_MatchLayerRowMajor()
        {
            Map map = TwoPlayerMap.Value;
            MapSurfaceLayer layer = LoadSurfaces();
            byte[] data = TerrainImages.BuildSurfaceIndices(layer, map);

            Assert.Equal(map.Width * map.Height, data.Length);
            foreach ((int x, int y) in new[] { (0, 0), (17, 3), (200, 150), (map.Width - 1, map.Height - 1) })
            {
                Assert.Equal(layer.GetSurface(x, y), data[(y * map.Width) + x]);
            }
        }

        /// <summary>Voda a skály se kreslí podle HERNÍ vrstvy – každá dlaždice odpovídá svému typu terénu.</summary>
        [Fact]
        public void TerrainLook_FollowsGameplayLayer()
        {
            Map map = TwoPlayerMap.Value;
            byte[] data = TerrainImages.BuildTerrainLook(map);
            int shallow = 0;
            int deep = 0;
            int blocked = 0;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    int i = ((y * map.Width) + x) * 2;
                    string id = map.GetTerrainType(x, y).Id;
                    byte expectedWater = id == "shallow_water" ? TerrainImages.WaterShallow : id == "deep_water" ? TerrainImages.WaterDeep : TerrainImages.WaterNone;
                    Assert.Equal(expectedWater, data[i]);
                    Assert.Equal(id == "blocked", data[i + 1] == TerrainImages.BlockedMark);
                    shallow += data[i] == TerrainImages.WaterShallow ? 1 : 0;
                    deep += data[i] == TerrainImages.WaterDeep ? 1 : 0;
                    blocked += data[i + 1] == TerrainImages.BlockedMark ? 1 : 0;
                }
            }

            // Mapa „Brody“ má řeku, jezero i skály – test by jinak nic neověřil.
            Assert.True(shallow > 0 && deep > 0 && blocked > 0);
        }

        /// <summary>Grafická vrstva jiného rozměru než mapa je chyba (ne tichý posun obrazu).</summary>
        [Fact]
        public void SurfaceIndices_RejectsMismatchedLayer()
        {
            MapSurfaceLayer layer = LoadSurfaces();
            Assert.Throws<ArgumentException>(() => TerrainImages.BuildSurfaceIndices(layer, TestMaps.Parse(new MapTextBuilder(128, 128).Build())));
        }

        /// <summary>
        /// Mlha: na startu vidí tým okolí svých jednotek, zbytek mapy je neprozkoumaný;
        /// „bez mlhy“ je vše viditelné.
        /// </summary>
        [Fact]
        public void Fog_ShowsVisibleAroundStart_UnexploredElsewhere()
        {
            var session = new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 1, 0);
            session.RunTick();
            Map map = session.Map;
            var fog = new byte[map.Width * map.Height];
            TerrainImages.FillFog(session.World, 0, fog);

            TileCoord start = map.StartPositions[0];
            TileCoord enemy = map.StartPositions[1];
            Assert.Equal(TerrainImages.FogVisible, fog[(start.Y * map.Width) + start.X]);
            Assert.Equal(TerrainImages.FogUnexplored, fog[(enemy.Y * map.Width) + enemy.X]);

            TerrainImages.FillFog(session.World, ViewerPerspective.NoFog, fog);
            Assert.All(fog, b => Assert.Equal(TerrainImages.FogVisible, b));
            Assert.True(File.Exists(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile)));
        }

        /// <summary>Barvy z dat „#RRGGBB“ se převádějí správně, neplatný zápis dá náhradní barvu.</summary>
        [Fact]
        public void RgbColor_ParsesHex()
        {
            RgbColor color = RgbColor.FromHex("#FF8000", PlayerPalette.Neutral);
            Assert.Equal(1f, color.R);
            Assert.InRange(color.G, 0.50f, 0.51f);
            Assert.Equal(0f, color.B);
            Assert.Equal(PlayerPalette.Neutral.R, RgbColor.FromHex("zelená", PlayerPalette.Neutral).R);
        }

        /// <summary>Klouzavé okno statistik kroku: průměr a maximum jen z posledních 100 kroků.</summary>
        [Fact]
        public void StepStats_SlidingWindow()
        {
            var stats = new StepStats();
            stats.Add(50);
            for (int i = 0; i < StepStats.WindowSize; i++)
            {
                stats.Add(2);
            }

            Assert.Equal(2, stats.Max);
            Assert.Equal(2, stats.Average);
        }
    }
}
