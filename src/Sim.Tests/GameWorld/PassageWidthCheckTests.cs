using System;
using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Testy pravidla C – šířka průchodů (CLAUDE.md, sekce Pohyb): validace
    /// mapy ohlásí pozemní průchod užší než MinPassageWidth (2) jako varování
    /// s pozicí místa.
    /// </summary>
    /// <remarks>
    /// Proč na tom záleží: v průchodu širokém 1 dlaždici se dvě skupiny
    /// neminou a musí couvat (pravidlo B) – na mapě pro více hráčů by to bylo
    /// stálé ucpávání. Varování dá autorovi mapy vědět, kde přesně je problém.
    /// </remarks>
    public class PassageWidthCheckTests
    {
        private const int Size = 128;

        /// <summary>Stěna mezi dvěma otevřenými oblastmi: sloupce WallFrom až WallTo.</summary>
        private const int WallFrom = 50;

        private const int WallTo = 70;

        /// <summary>První řádek chodby skrz stěnu.</summary>
        private const int CorridorTop = 60;

        /// <summary>
        /// Chodba široká 1 dlaždici skrz stěnu → právě jedno varování, na pozici
        /// uprostřed chodby, se souřadnicemi ve zprávě.
        /// </summary>
        [Fact]
        public void CorridorOneTileWide_IsReportedWithPosition()
        {
            Map map = WallWithCorridor(1);

            MapWarning warning = Assert.Single(map.Warnings);
            Assert.Equal(new TileCoord((WallFrom + WallTo) / 2, CorridorTop), warning.Tile);
            Assert.Contains("[" + WallFrom + "; " + CorridorTop + "]", warning.Message, StringComparison.Ordinal);
            Assert.Contains("ground", warning.Message, StringComparison.Ordinal);
        }

        /// <summary>Chodba široká 2 a víc dlaždic pravidlo splňuje – žádné varování.</summary>
        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(10)]
        public void CorridorTwoOrMoreTilesWide_IsFine(int corridorWidth)
        {
            Assert.Empty(WallWithCorridor(corridorWidth).Warnings);
        }

        /// <summary>
        /// Minimální šířka se bere z dat: s požadavkem 3 dlaždice je chodba
        /// široká 2 úzká, chodba široká 3 ne.
        /// </summary>
        [Fact]
        public void WidthComesFromParameter()
        {
            int ground = TestMaps.Movement("ground");
            Assert.Single(PassageWidthCheck.Find(WallWithCorridor(2), ground, 3));
            Assert.Empty(PassageWidthCheck.Find(WallWithCorridor(3), ground, 3));
        }

        /// <summary>
        /// ŠIKMÝ průchod mezi skalami: pás průchozích dlaždic po úhlopříčce
        /// spojuje dva rohy mapy. Pás ze 2 dlaždic na řádek („schody“, kolmá
        /// šířka ~1,4) je úzký – jednoduchá kontrola „skála vlevo i vpravo“
        /// by ho nenašla. Pás ze 3 dlaždic na řádek (kolmá šířka ~2,1) projde.
        /// </summary>
        [Fact]
        public void DiagonalPassageBetweenRocks_IsCheckedByPerpendicularWidth()
        {
            Map narrow = DiagonalBand(lowOffset: 0, highOffset: 1);
            MapWarning warning = Assert.Single(narrow.Warnings);
            Assert.InRange(warning.Tile.X, 30, 90);
            Assert.InRange(warning.Tile.Y - warning.Tile.X, 0, 1);

            Assert.Empty(DiagonalBand(lowOffset: -1, highOffset: 1).Warnings);
        }

        /// <summary>
        /// Slepý výklenek (úzký zářez do skály, vstup jen z jedné strany) není
        /// průchod – nikam nevede a jednotky se v něm nepotkají v protisměru.
        /// </summary>
        [Fact]
        public void DeadEndNotch_IsNotAPassage()
        {
            Map map = Build((x, y) => x >= WallFrom && x <= WallTo && !(y == CorridorTop && x <= WallFrom + 8) ? '#' : '.');
            Assert.Empty(map.Warnings);
        }

        /// <summary>
        /// Mělký brod (mělká voda je pro pozemní jednotky průchozí, jen pomalejší)
        /// se počítá do šířky průchodu; úzký most přes hlubokou vodu ne.
        /// </summary>
        [Fact]
        public void ShallowWaterCountsAsPassable_DeepWaterDoesNot()
        {
            Map ford = Build((x, y) => x >= WallFrom && x <= WallTo ? (y >= CorridorTop && y < CorridorTop + 3 ? '~' : 'W') : '.');
            Assert.Empty(ford.Warnings);

            Map bridge = Build((x, y) => x >= WallFrom && x <= WallTo ? (y == CorridorTop ? '.' : 'W') : '.');
            Assert.Single(bridge.Warnings);
        }

        /// <summary>
        /// Obě testovací mapy z generátoru pravidlo C splňují (zadání úkolu 3.5).
        /// Generátor to kontroluje i sám a při varování skončí chybou.
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void GeneratedTestMaps_HaveNoWarnings(string file)
        {
            Map map = MapLoader.Load(TestMaps.RepoMapPath(file), TestMaps.Data);
            Assert.Empty(map.Warnings);
        }

        /// <summary>Mapa: otevřená vlevo a vpravo, mezi tím skalní stěna s chodbou dané šířky.</summary>
        private static Map WallWithCorridor(int corridorWidth)
        {
            return Build((x, y) => x >= WallFrom && x <= WallTo && (y < CorridorTop || y >= CorridorTop + corridorWidth) ? '#' : '.');
        }

        /// <summary>
        /// Mapa ze skály: otevřený čtverec v levém horním a pravém dolním rohu
        /// a mezi nimi pás po úhlopříčce, kde y − x leží v [low; high].
        /// </summary>
        private static Map DiagonalBand(int lowOffset, int highOffset)
        {
            return Build((x, y) =>
            {
                bool corner = (x < 20 && y < 20) || (x >= Size - 20 && y >= Size - 20);
                int offset = y - x;
                return corner || (offset >= lowOffset && offset <= highOffset) ? '.' : '#';
            });
        }

        private static Map Build(Func<int, int, char> terrain)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size) { Terrain = terrain, Surface = null }.Build());
        }
    }
}
