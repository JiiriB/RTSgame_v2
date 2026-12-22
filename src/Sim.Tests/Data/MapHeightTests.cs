using System;
using System.Linq;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Výšková mřížka mapy (úkol 6.5a): formát, verze souboru, starší mapy bez výšky,
    /// varování u strmých svahů a validace <c>terrain_looks.json</c>.
    /// </summary>
    public class MapHeightTests
    {
        private const int Small = Map.MinSideTiles;
        private const int Limit = 40;

        /// <summary>Hodnota patří rohu (x, y); mřížka má o sloupec a řádek víc než dlaždic.</summary>
        [Fact]
        public void Heights_AreReadPerCorner()
        {
            var builder = new MapTextBuilder(Small, 140) { CornerHeight = (x, y) => x == Small && y == 140 ? 25 : (x == 3 && y == 9 ? -7 : 0) };
            MapHeightLayer layer = MapHeightLoader.Parse(builder.Build(), "test.map");
            Assert.Equal(-7, layer.GetCorner(3, 9));
            Assert.Equal(0, layer.GetCorner(9, 3));
            Assert.Equal(25, layer.GetCorner(Small, 140));
            Assert.Throws<ArgumentOutOfRangeException>(() => layer.GetCorner(Small + 1, 0));
        }

        /// <summary>Zkrácený zápis „hodnota*počet“ znamená totéž co vypsané hodnoty.</summary>
        [Fact]
        public void RepeatedValues_AreExpanded()
        {
            string text = new MapTextBuilder(Small, Small).Build()
                + "\n[visual.height]\n# komentář\n10 20*2 0*" + (Small - 2) + "\n"
                + string.Concat(Enumerable.Repeat("0*" + (Small + 1) + "\n", Small));
            MapHeightLayer layer = MapHeightLoader.Parse(text, "test.map");
            Assert.Equal(new[] { 10, 20, 20, 0 }, Enumerable.Range(0, 4).Select(x => layer.GetCorner(x, 0)));
        }

        /// <summary>Starší mapa (bez verze a bez výšky) se načte a je celá ve výšce 0.</summary>
        [Fact]
        public void OldMapWithoutHeight_IsFlat()
        {
            string text = new MapTextBuilder(Small, Small).Build();
            Assert.DoesNotContain("version", text);
            Assert.NotNull(TestMaps.Parse(text));
            MapHeightLayer layer = MapHeightLoader.Parse(text, "old.map");
            Assert.Equal(0, layer.GetCorner(Small, Small));
        }

        /// <summary>Verze formátu: známé projdou, novější než hra se odmítne se srozumitelnou chybou.</summary>
        [Theory]
        [InlineData("1", true)]
        [InlineData("2", true)]
        [InlineData("3", false)]
        [InlineData("nová", false)]
        public void FormatVersion_IsChecked(string version, bool valid)
        {
            string text = new MapTextBuilder(Small, Small).Build().Replace("[map]\n", "[map]\nversion = " + version + "\n", StringComparison.Ordinal);
            if (valid)
            {
                Assert.NotNull(TestMaps.Parse(text));
            }
            else
            {
                Assert.Contains("verze formátu", Assert.Throws<GameDataException>(() => TestMaps.Parse(text)).Message);
            }
        }

        /// <summary>Chyby mřížky: málo řádků, krátký a dlouhý řádek, nečíslo, výška mimo rozsah.</summary>
        [Theory]
        [InlineData("0*129", 1, "řádků")]
        [InlineData("0*128", 129, "128 hodnot")]
        [InlineData("0*130", 129, "víc hodnot")]
        [InlineData("0*2000000000 0*2000000000", 129, "víc hodnot")]
        [InlineData("x*129", 129, "neplatná hodnota")]
        [InlineData("0*0", 129, "neplatná hodnota")]
        [InlineData("99999*129", 129, "mimo rozsah")]
        public void InvalidGrid_IsReported(string row, int rows, string fragment)
        {
            string text = new MapTextBuilder(Small, Small).Build() + "\n[visual.height]\n" + string.Concat(Enumerable.Repeat(row + "\n", rows));
            Assert.Contains(fragment, Assert.Throws<GameDataException>(() => MapHeightLoader.Parse(text, "test.map")).Message);
        }

        /// <summary>Svah přes limit na průchozí dlaždici = varování; přesně na limitu a na skále ne.</summary>
        [Theory]
        [InlineData('.', Limit, 0)]
        [InlineData('.', Limit + 1, 4)]
        [InlineData('#', 500, 0)]
        public void SteepSlope_WarnsOnlyOnWalkableTiles(char terrain, int cornerHeight, int expected)
        {
            // Jeden zvednutý roh sdílejí 4 dlaždice.
            var builder = new MapTextBuilder(Small, Small)
            {
                Terrain = (x, y) => x >= 58 && x <= 62 && y >= 58 && y <= 62 ? terrain : '.',
                CornerHeight = (x, y) => x == 60 && y == 60 ? cornerHeight : 0,
            };
            string text = builder.Build();
            Assert.Equal(expected, MapSlopeCheck.Check(TestMaps.Parse(text), MapHeightLoader.Parse(text, "t"), Limit).Count);
        }

        /// <summary>
        /// Náhorní plošina s jezerem je sama rovná, ale hladina zůstává u 0 – na břehu by byl
        /// sráz, proto se hlásí. Mnoho varování se zkrátí na seznam se souhrnem.
        /// </summary>
        [Fact]
        public void RaisedShore_WarnsAndIsSummarized()
        {
            var builder = new MapTextBuilder(Small, Small) { Terrain = (x, y) => x > 50 && x < 60 && y > 50 && y < 60 ? '~' : '.', CornerHeight = (x, y) => 300 };
            string text = builder.Build();
            var warnings = MapSlopeCheck.Check(TestMaps.Parse(text), MapHeightLoader.Parse(text, "t"), Limit);
            Assert.Equal(MapSlopeCheck.MaxReported + 1, warnings.Count);
            Assert.Contains("81", warnings[^1].Message);
        }

        /// <summary>Obě testovací mapy mají kopce a projdou bez jediného varování.</summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void RepoMaps_HaveHillsWithoutWarnings(string file)
        {
            Map map = MapLoader.Load(TestMaps.RepoMapPath(file), TestMaps.Data);
            MapHeightLayer heights = MapHeightLoader.Load(TestMaps.RepoMapPath(file));
            int highest = 0;
            for (int y = 0; y <= map.Height; y++)
            {
                for (int x = 0; x <= map.Width; x++)
                {
                    highest = Math.Max(highest, heights.GetCorner(x, y));
                }
            }

            Assert.InRange(highest, 200, 500);
            Assert.Empty(map.Warnings);
            Assert.Empty(MapSlopeCheck.Check(map, heights, TerrainLookData.Load(RepoPaths.DataDirectory).MaxSlopePercent));
        }

        /// <summary>Data vzhledu: mělčina nad hladinou, mělčí „hluboká“ voda a překlep se odmítnou.</summary>
        [Theory]
        [InlineData("shallow_depth", "1/10", "pod hladinou")]
        [InlineData("deep_depth", "1/4", "mělčí")]
        [InlineData("rock_heigth", "1", "neznámé pole")]
        public void InvalidLookData_IsRejected(string key, string value, string fragment)
        {
            using var data = new DataFixture();
            data.Edit(TerrainLookData.TerrainLooksFile, root => root[key] = value);
            Assert.Contains(fragment, Assert.Throws<GameDataException>(() => TerrainLookData.Load(data.RootPath)).Message);
        }
    }
}
