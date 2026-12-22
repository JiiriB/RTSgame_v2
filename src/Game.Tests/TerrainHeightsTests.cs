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
    /// Výška terénu v prezentaci (úkol 6.5a): interpolace, dno vody a břeh, skály, paprsek
    /// myši, kde stojí jednotky – a hlavně že výška nemění simulaci.
    /// </summary>
    public class TerrainHeightsTests
    {
        private const float Tolerance = 0.002f;
        private const int Side = Map.MinSideTiles;

        /// <summary>
        /// Výška v rozích odpovídá mapě a mezi nimi se plynule mění: střed hrany je průměr
        /// jejích rohů, střed dlaždice průměr všech čtyř.
        /// </summary>
        [Fact]
        public void HeightAt_InterpolatesCorners()
        {
            TerrainHeights heights = Create((x, y) => '.', (x, y) => x == 10 && y == 20 ? 100 : 0);
            Near(1f, heights.HeightAt(10, 20));
            Near(0.5f, heights.HeightAt(10.5f, 20));
            Near(0.25f, heights.HeightAt(10.5f, 20.5f));
            Near(0.75f, heights.HeightAt(10.25f, 20));
            Near(0f, heights.HeightAt(11, 21));

            // Mimo mapu výška nejbližšího okraje (paprsek smí vyletět z mapy).
            Near(0f, heights.HeightAt(-50, Side + 50));
        }

        /// <summary>
        /// Voda: souš je suchá a rovná až po hranu, dno klesá do vodní dlaždice, uprostřed
        /// mělčiny je −0,5 a uprostřed hluboké −2; mezi nimi plynulý přechod.
        /// </summary>
        [Fact]
        public void Water_BottomFollowsGameLayer()
        {
            // Sloupce: souš do 19, mělká 20–21, hluboká od 22.
            TerrainHeights heights = Create((x, y) => x < 20 ? '.' : x < 22 ? '~' : 'W');
            Near(0f, heights.HeightAt(19.5f, 50.5f));
            Near(0f, heights.HeightAt(20f, 50.5f));
            Near(-0.25f, heights.HeightAt(20.25f, 50.5f));
            Near(-0.5f, heights.HeightAt(20.5f, 50.5f));
            Near(-1.25f, heights.HeightAt(22f, 50.5f));
            Near(-2f, heights.HeightAt(23.5f, 50.5f));

            // Viditelný povrch hluboké vody je hladina, ne dno; souš hladinu nemá.
            Near(heights.WaterLevel, heights.SurfaceAt(23.5f, 50.5f));
            Near(0f, heights.SurfaceAt(19.5f, 50.5f));
        }

        /// <summary>I jediná vodní dlaždice má dno pod hladinou – jinak by brod nebyl vidět.</summary>
        [Fact]
        public void SingleWaterTile_IsVisible()
        {
            TerrainHeights heights = Create((x, y) => x == 40 && y == 40 ? '~' : '.');
            Near(-0.5f, heights.HeightAt(40.5f, 40.5f));
            Near(0f, heights.HeightAt(40f, 40f));
        }

        /// <summary>
        /// Skály uprostřed dosáhnou aspoň základní výšky, nejsou rovné (šum), ale při každém
        /// vytvoření vyjdou stejně; sousední průchozí dlaždice zůstane rovná.
        /// </summary>
        [Fact]
        public void Rocks_AreRaisedWithStableNoise()
        {
            Func<int, int, char> terrain = (x, y) => x >= 30 && x < 40 && y >= 30 && y < 40 ? '#' : '.';
            TerrainHeights a = Create(terrain);
            TerrainHeights b = Create(terrain);
            Assert.True(a.Points.SequenceEqual(b.Points));
            Assert.InRange(a.HeightAt(35.5f, 35.5f), 2f, 3f);
            Assert.NotEqual(a.HeightAt(35.5f, 35.5f), a.HeightAt(36.5f, 35.5f));
            Near(0f, a.HeightAt(29.5f, 35.5f));
            Near(0f, a.HeightAt(30f, 35.5f));
        }

        /// <summary>
        /// Vzhled skal (rozhodnuto 12/2026): pozvolný svah od kraje a hladký povrch bez hrotů –
        /// sousední body sítě se neliší o víc než pata svahu. Úzká zeď je přesto dobře vidět.
        /// </summary>
        [Fact]
        public void Rocks_AreSmoothWithGentleFoot()
        {
            TerrainHeights heights = Create((x, y) => (x >= 30 && x < 50 && y >= 30 && y < 50) || (x == 70 && y > 30 && y < 50) ? '#' : '.');
            float foot = heights.HeightAt(30.5f, 40.5f);
            Assert.InRange(foot, 0.3f, 0.65f);
            for (float x = 29f; x < 50.5f; x += 0.5f)
            {
                Assert.InRange(MathF.Abs(heights.HeightAt(x + 0.5f, 40.5f) - heights.HeightAt(x, 40.5f)), 0f, 0.65f);
            }

            for (float x = 34f; x < 45.5f; x += 0.5f)
            {
                Assert.InRange(MathF.Abs(heights.HeightAt(x + 0.5f, 40.5f) - heights.HeightAt(x, 40.5f)), 0f, 0.25f);
            }

            Assert.InRange(heights.HeightAt(70.5f, 40.5f), 0.3f, 0.65f);
        }

        /// <summary>
        /// Paprsek šikmé kamery se zastaví o kopec dřív, než by protnul rovinu – klik na
        /// svah jinak trefí zem ZA kopcem.
        /// </summary>
        [Fact]
        public void Raycast_HitsHillBeforePlane()
        {
            // Plošina 4 m mezi y = 40 a 60.
            TerrainHeights heights = Create((x, y) => '.', (x, y) => y >= 40 && y <= 60 ? 400 : 0);
            Assert.True(heights.TryRaycast(50, 20, 70, 0, -1, -1, out float x, out float y, out float z));
            Near(50f, x);
            Near(4f, y);
            Near(54f, z);

            // Totéž na rovině: bod y = 0 leží o 4 dlaždice dál.
            TerrainHeights flat = Create((tx, ty) => '.');
            Assert.True(flat.TryRaycast(50, 20, 70, 0, -1, -1, out _, out _, out z));
            Near(50f, z);
            Assert.False(flat.TryRaycast(50, 20, 70, 0, 0.1f, -1, out _, out _, out _));
        }

        /// <summary>Paprsek na vodě skončí na hladině (tam hráč kliká), ne na dně.</summary>
        [Fact]
        public void Raycast_StopsAtWaterSurface()
        {
            TerrainHeights heights = Create((x, y) => 'W');
            Assert.True(heights.TryRaycast(50, 20, 70, 0, -1, -1, out _, out float y, out float z));
            Near(heights.WaterLevel, y);
            Near(50f + heights.WaterLevel, z);
        }

        /// <summary>
        /// Chodec se brodí po dně mělčiny, hybrid se brodí stejně hluboko v mělké i hluboké vodě
        /// (rozhodnuto 12/2026), loď je na hladině, letec drží výšku nad povrchem.
        /// </summary>
        [Theory]
        [InlineData('~')]
        [InlineData('W')]
        public void Units_StandByMovementType(char water)
        {
            TerrainHeights heights = Create((x, y) => water);
            float Base(string movement) => heights.UnitBase(TestMaps.Movement(movement), 50.5f, 50.5f);
            if (water == '~')
            {
                Near(-0.5f, Base("ground"));
            }

            Near(heights.WaterLevel, Base("naval"));
            Near(-0.5f, Base("hybrid"));
            Near(heights.WaterLevel + heights.FlyHeight, Base("air"));
        }

        /// <summary>Budova stojí na průměru plochy; nejnižší bod říká, kam až dotáhnout stěny.</summary>
        [Fact]
        public void Footprint_AverageAndLowest()
        {
            TerrainHeights heights = Create((x, y) => '.', (x, y) => x * 10);
            (float average, float lowest) = heights.Footprint(20, 20, 4, 4);
            Near(2.2f, average);
            Near(2f, lowest);
        }

        /// <summary>Kamera se zvedá s kopcem a nikdy neklesne pod odstup od terénu pod sebou.</summary>
        [Fact]
        public void CameraY_KeepsClearance()
        {
            Near(13f, CameraMath.CameraY(10, 3, 0, 4));
            Near(16f, CameraMath.CameraY(10, 0, 12, 4));
        }

        /// <summary>
        /// HLAVNÍ TEST: zápas na mapě s výškou a na stejné mapě bez ní má v KAŽDÉM kroku
        /// stejný hash – včetně těžby, pohybu a souboje ukázkového zápasu.
        /// </summary>
        [Fact]
        public void HeightDoesNotChangeHash()
        {
            string directory = Path.Combine(Path.GetTempPath(), "rts-height-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string file in Directory.GetFiles(RepoPaths.DataDirectory, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(directory, Path.GetRelativePath(RepoPaths.DataDirectory, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }

                string mapPath = Path.Combine(directory, "maps", TestMaps.TwoPlayerMapFile);
                string text = File.ReadAllText(mapPath);
                int from = text.IndexOf("[visual.height]", StringComparison.Ordinal);
                int to = text.IndexOf("[visual.surface]", StringComparison.Ordinal);
                Assert.True(from > 0 && to > from);
                File.WriteAllText(mapPath, text.Remove(from, to - from));

                var hilly = new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 7, 0);
                var flat = new GameSession(directory, TestMaps.TwoPlayerMapFile, 7, 0);
                Assert.True(hilly.Heights.HillAt(68, 34) > 2f);
                Assert.Equal(0f, flat.Heights.HillAt(68, 34));
                for (int tick = 0; tick < 1000; tick++)
                {
                    hilly.RunTick();
                    flat.RunTick();
                    Assert.Equal(flat.World.ComputeHash(), hilly.World.ComputeHash());
                }
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static TerrainHeights Create(Func<int, int, char> terrain, Func<int, int, int>? corners = null)
        {
            string text = new MapTextBuilder(Side, Side) { Terrain = terrain, CornerHeight = corners }.Build();
            return new TerrainHeights(TestMaps.Parse(text), MapHeightLoader.Parse(text, "test.map"), TerrainLookData.Load(RepoPaths.DataDirectory));
        }

        private static void Near(float expected, float actual) => Assert.InRange(actual, expected - Tolerance, expected + Tolerance);
    }
}
