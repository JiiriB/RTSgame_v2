using System;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Testy oblastí dosažitelnosti (<see cref="ReachabilityRegions"/>) na malých
    /// ručně navržených mapách 128 × 128: ostrov, řeka s brodem, dotyk rohem.
    /// </summary>
    /// <remarks>
    /// Na oblastech bude stát hledání cesty (úkol 3.1): „cíl je v jiné oblasti“
    /// = jdi na nejbližší dosažitelné místo a neprohledávej celou mapu.
    /// Chybná oblast by znamenala buď jednotku, která se snaží dojít na ostrov
    /// pěšky (a zasekne se), nebo jednotku, která odmítne dosažitelný cíl.
    /// </remarks>
    public class ReachabilityRegionsTests
    {
        private const int Size = 128;

        private static readonly int Ground = TestMaps.Movement("ground");
        private static readonly int Naval = TestMaps.Movement("naval");
        private static readonly int Hybrid = TestMaps.Movement("hybrid");
        private static readonly int Air = TestMaps.Movement("air");

        /// <summary>
        /// OSTROV: moře z hluboké vody, v něm ostrov (kruh souše) a vpravo pevnina.
        /// Pozemní jednotka se z pevniny na ostrov nedostane (2 oblasti),
        /// loď pluje kolem celého ostrova (1 oblast), hybrid dojde všude (1 oblast).
        /// </summary>
        [Fact]
        public void Island_IsSeparateForGround_ButConnectedForNavalAndHybrid()
        {
            Func<int, int, bool> isIsland = (x, y) => (x - 30) * (x - 30) + (y - 30) * (y - 30) <= 10 * 10;
            Map map = Build((x, y) => isIsland(x, y) || x >= 90 ? '.' : 'W');
            var island = new TileCoord(30, 30);
            var mainland = new TileCoord(100, 100);
            var sea = new TileCoord(60, 60);

            Assert.Equal(2, map.Regions.GetRegionCount(Ground));
            Assert.False(map.Regions.AreConnected(Ground, island, mainland));
            Assert.Equal(ReachabilityRegions.NoRegion, map.Regions.GetRegion(Ground, sea));

            Assert.Equal(1, map.Regions.GetRegionCount(Naval));
            Assert.Equal(ReachabilityRegions.NoRegion, map.Regions.GetRegion(Naval, island));
            Assert.True(map.Regions.AreConnected(Naval, new TileCoord(0, 0), sea));

            Assert.Equal(1, map.Regions.GetRegionCount(Hybrid));
            Assert.True(map.Regions.AreConnected(Hybrid, island, mainland));

            // Velikost oblasti ostrova = počet dlaždic kruhu.
            int expectedIslandTiles = 0;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    expectedIslandTiles += isIsland(x, y) ? 1 : 0;
                }
            }

            Assert.Equal(expectedIslandTiles, map.Regions.GetRegionSize(Ground, map.Regions.GetRegion(Ground, island)));
        }

        /// <summary>
        /// ŘEKA S BRODEM: souš rozdělená svislou hlubokou řekou, přes kterou
        /// vede brod z mělké vody. Pozemní jednotky projdou brodem (1 oblast,
        /// samotné koryto je pro ně neprůchozí); loď pluje korytem i přes brod.
        /// </summary>
        [Fact]
        public void RiverWithFord_ConnectsBanksForGround()
        {
            Map map = Build(River(ford: '~'));

            Assert.Equal(1, map.Regions.GetRegionCount(Ground));
            Assert.True(map.Regions.AreConnected(Ground, new TileCoord(10, 10), new TileCoord(120, 120)));
            Assert.Equal(ReachabilityRegions.NoRegion, map.Regions.GetRegion(Ground, 62, 10));   // koryto
            Assert.NotEqual(ReachabilityRegions.NoRegion, map.Regions.GetRegion(Ground, 62, 52)); // brod

            Assert.Equal(1, map.Regions.GetRegionCount(Naval));
            Assert.True(map.Regions.AreConnected(Naval, new TileCoord(62, 0), new TileCoord(62, 127)));
        }

        /// <summary>
        /// Stejná řeka BEZ brodu: břehy jsou pro pozemní jednotky dvě oblasti
        /// přesně po 60 sloupcích (x 0–59 a 68–127).
        /// </summary>
        [Fact]
        public void RiverWithoutFord_SplitsGround()
        {
            Map map = Build(River(ford: 'W'));

            Assert.Equal(2, map.Regions.GetRegionCount(Ground));
            Assert.False(map.Regions.AreConnected(Ground, new TileCoord(10, 10), new TileCoord(120, 10)));
            Assert.Equal(60 * Size, map.Regions.GetRegionSize(Ground, 1));
            Assert.Equal(60 * Size, map.Regions.GetRegionSize(Ground, 2));
            Assert.Equal(8 * Size, map.Regions.GetRegionSize(Ground, ReachabilityRegions.NoRegion));
        }

        /// <summary>
        /// „Brod“ ze skal (jez): pozemní jednotky řeku nepřejdou a lodím
        /// přehradí koryto – řeka se pro ně rozpadne na severní a jižní část.
        /// Hybrid skálou také neprojde, ale hráz OBEJDE po souši – pro něj
        /// zůstává jedna oblast. (Oblasti říkají „dá se tam dostat?“, ne „kudy“.)
        /// </summary>
        [Fact]
        public void RockDam_SplitsRiverForShips()
        {
            Map map = Build(River(ford: '#'));

            Assert.Equal(2, map.Regions.GetRegionCount(Ground));
            Assert.Equal(2, map.Regions.GetRegionCount(Naval));
            Assert.False(map.Regions.AreConnected(Naval, new TileCoord(62, 0), new TileCoord(62, 127)));
            Assert.Equal(1, map.Regions.GetRegionCount(Hybrid));
            Assert.Equal(ReachabilityRegions.NoRegion, map.Regions.GetRegion(Hybrid, 62, 52));
        }

        /// <summary>
        /// Dvě dlaždice souše, které se dotýkají jen ROHEM, nejsou spojené.
        /// Hledání cesty nesmí „proklouznout“ šikmo mezi dvěma skalami,
        /// proto oblasti počítají jen se 4 sousedy (viz komentář v Compute).
        /// </summary>
        [Fact]
        public void CornerTouch_DoesNotConnect()
        {
            Map map = Build((x, y) => (x == 10 && y == 10) || (x == 11 && y == 11) ? '.' : '#');

            Assert.Equal(2, map.Regions.GetRegionCount(Ground));
            Assert.False(map.Regions.AreConnected(Ground, new TileCoord(10, 10), new TileCoord(11, 11)));
        }

        /// <summary>
        /// DETERMINISMUS: oblasti se číslují v pořadí průchodu mapou po řádcích,
        /// takže horní jezero má číslo 1 a dolní 2 – vždy, na každém počítači.
        /// Dva výpočty nad stejným textem dají totožná čísla na každé dlaždici.
        /// </summary>
        [Fact]
        public void RegionNumbers_AreDeterministic()
        {
            Func<int, int, char> lakes = (x, y) => (y < 20 || y > 100) && x > 40 && x < 80 ? 'W' : '.';
            Map first = Build(lakes);
            Map second = Build(lakes);

            Assert.Equal(1, first.Regions.GetRegion(Naval, 50, 10));
            Assert.Equal(2, first.Regions.GetRegion(Naval, 50, 110));
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Assert.Equal(first.Regions.GetRegion(Naval, x, y), second.Regions.GetRegion(Naval, x, y));
                    Assert.Equal(first.Regions.GetRegion(Ground, x, y), second.Regions.GetRegion(Ground, x, y));
                }
            }
        }

        /// <summary>
        /// Letci hledání cesty nepoužívají, proto oblasti nemají; dotaz je
        /// chyba v kódu, ne „žádná oblast“. Dotaz mimo mapu je také chyba.
        /// </summary>
        [Fact]
        public void Air_HasNoRegions_AndOutsideQueriesThrow()
        {
            Map map = Build((x, y) => '.');

            Assert.False(map.Regions.HasRegions(Air));
            Assert.True(map.Regions.HasRegions(Ground));
            Assert.Throws<InvalidOperationException>(() => map.Regions.GetRegion(Air, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.Regions.GetRegion(Ground, Size, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.Regions.GetRegionSize(Ground, 2));
        }

        /// <summary>
        /// Svislá hluboká řeka v sloupcích 60–67 přes celou výšku; v řádcích
        /// 50–55 je místo ní znak <paramref name="ford"/>.
        /// </summary>
        private static Func<int, int, char> River(char ford)
        {
            return (x, y) => x >= 60 && x <= 67 ? (y >= 50 && y <= 55 ? ford : 'W') : '.';
        }

        private static Map Build(Func<int, int, char> terrain)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size) { Terrain = terrain, Surface = null }.Build());
        }
    }
}
