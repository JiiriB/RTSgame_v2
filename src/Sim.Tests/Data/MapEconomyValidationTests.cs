using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Validace mapy pro ekonomiku (úkol 4.1): ložisko na nepovoleném terénu
    /// je CHYBA, nerovné starty a úzké průchody kvůli trvalým ložiskům jsou
    /// VAROVÁNÍ. Plus testy map z generátoru.
    /// </summary>
    public class MapEconomyValidationTests
    {
        /// <summary>Strana malé testovací mapy.</summary>
        private const int Small = 128;

        /// <summary>Řádek mělké vody na testovací mapě.</summary>
        private const int ShallowRow = 40;

        /// <summary>Řádek hluboké vody na testovací mapě.</summary>
        private const int DeepRow = 42;

        /// <summary>
        /// Ložisko na terénu, který jeho typ nepovoluje, je chyba načtení:
        /// strom ve vodě, perly na souši, ryby na souši (CLAUDE.md, „Ložiska surovin“).
        /// </summary>
        [Theory]
        [InlineData("tree 10 40", "\"shallow_water\"")]
        [InlineData("tree 10 42", "\"deep_water\"")]
        [InlineData("pearls 10 20", "\"land\"")]
        [InlineData("pearls 10 42", "\"deep_water\"")]
        [InlineData("fish 10 20", "\"land\"")]
        [InlineData("gold_mine_large 10 39", "\"shallow_water\"")]
        public void DepositOnForbiddenTerrain_IsRejected(string line, string terrain)
        {
            MapTextBuilder builder = WaterMap();
            builder.Deposits.Add(line);
            GameDataException exception = Assert.Throws<GameDataException>(() => TestMaps.Parse(builder.Build()));
            Assert.Contains(exception.Errors, e => e.Contains("[deposits]", StringComparison.Ordinal)
                && e.Contains("nepovoleném terénu " + terrain, StringComparison.Ordinal));
        }

        /// <summary>Ložiska na povoleném terénu projdou: perly v mělké vodě, ryby v mělké i hluboké, strom na souši.</summary>
        [Fact]
        public void DepositsOnAllowedTerrain_AreAccepted()
        {
            MapTextBuilder builder = WaterMap();
            builder.Deposits.Add("pearls 10 " + ShallowRow);
            builder.Deposits.Add("fish 12 " + ShallowRow);
            builder.Deposits.Add("fish 14 " + DeepRow);
            builder.Deposits.Add("tree 16 20");
            Map map = TestMaps.Parse(builder.Build());
            Assert.Equal(4, map.Deposits.Count);
        }

        /// <summary>
        /// Mapa smí zásobu ložiska přepsat čtvrtým číslem řádku
        /// (CLAUDE.md: „zásoba podle typu (mapa ji může přepsat)“).
        /// </summary>
        [Fact]
        public void MapCanOverrideDepositAmount()
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Deposits.Add("tree 10 10");
            builder.Deposits.Add("tree 12 10 37");
            Map map = TestMaps.Parse(builder.Build());
            Assert.Equal(TestMaps.Data.GetDepositType("tree").Amount, map.Deposits[0].Amount);
            Assert.Equal(37, map.Deposits[1].Amount);
        }

        /// <summary>
        /// Férovost: dva starty se stejnou startovní sadou ve stejné vzdálenosti
        /// = žádné varování; jeden start bez zlatého dolu = varování o bohatství.
        /// Mapa se v obou případech načte (je to varování, ne chyba).
        /// </summary>
        [Fact]
        public void UnequalStartSets_GiveFairnessWarning()
        {
            Map fair = TestMaps.Parse(TwoStartMap(withSecondGoldMine: true).Build());
            Assert.Empty(fair.FairnessWarnings);
            Assert.Empty(fair.Warnings);

            Map unfair = TestMaps.Parse(TwoStartMap(withSecondGoldMine: false).Build());
            MapWarning warning = Assert.Single(unfair.FairnessWarnings);
            Assert.Contains("\"wealth\"", warning.Message, StringComparison.Ordinal);
            Assert.Equal(unfair.StartPositions[1], warning.Tile);
            Assert.Contains(warning, unfair.Warnings);
        }

        /// <summary>
        /// Tolerance: rozdíl do povoleného procenta varování nedá, větší ano.
        /// Hranice se počítá celočíselně (rozdíl · 100 &gt; tolerance · maximum).
        /// </summary>
        [Fact]
        public void FairnessTolerance_IsRespected()
        {
            StartFairnessRule rule = TestMaps.Data.StartFairness;
            int full = TestMaps.Data.GetDepositType("tree").Amount * 10;
            int withinTolerance = full - (full * rule.TolerancePercent / 100);

            Map within = TestMaps.Parse(TreesAtBothStarts(full, withinTolerance).Build());
            Assert.Empty(within.FairnessWarnings);

            Map beyond = TestMaps.Parse(TreesAtBothStarts(full, withinTolerance - 1).Build());
            Assert.Single(beyond.FairnessWarnings);
        }

        /// <summary>
        /// Pravidlo C a ložiska: řada stromů, která zúží průchod pod 2 dlaždice,
        /// varování NEDÁ (stromy zmizí, les smí tvořit úzký průchod). Ložisko 3×3
        /// na stejném místě varování dá – zůstane i po vytěžení.
        /// </summary>
        [Fact]
        public void PassageRule_CountsOnlyPermanentDeposits()
        {
            Map open = TestMaps.Parse(CorridorMap().Build());
            Assert.Empty(open.PassageWarnings);

            MapTextBuilder trees = CorridorMap();
            trees.Deposits.Add("tree 60 62");
            trees.Deposits.Add("tree 60 63");
            trees.Deposits.Add("tree 60 64");
            Assert.Empty(TestMaps.Parse(trees.Build()).PassageWarnings);

            MapTextBuilder mine = CorridorMap();
            mine.Deposits.Add("gold_mine_large 60 62");
            Assert.NotEmpty(TestMaps.Parse(mine.Build()).PassageWarnings);
        }

        /// <summary>
        /// Ložisko 3×3, které průchod jen zúží na povolené 2 dlaždice, varování nedá.
        /// </summary>
        [Fact]
        public void PermanentDepositLeavingTwoTiles_IsFine()
        {
            MapTextBuilder mine = CorridorMap();
            mine.Deposits.Add("gold_mine_large 60 61");
            Assert.Empty(TestMaps.Parse(mine.Build()).PassageWarnings);
        }

        /// <summary>
        /// Generátor: obě testovací mapy se načtou bez chyb a BEZ JEDINÉHO
        /// varování (férovost i pravidlo C).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void GeneratedMaps_HaveNoWarnings(string file)
        {
            Map map = Load(file);
            Assert.Empty(map.FairnessWarnings);
            Assert.Empty(map.Warnings);
        }

        /// <summary>
        /// Generátor: u každého startu leží stejná startovní sada (CLAUDE.md,
        /// „Mapa a férovost“): 1 velký zlatý důl, les, 1 velký kamenolom,
        /// 1 velký železný důl, 4–6 krystalů, 4–6 keřů – a nic dalšího v okruhu férovosti.
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void GeneratedMaps_HaveStartSetAtEveryStart(string file)
        {
            Map map = Load(file);
            int radius = TestMaps.Data.StartFairness.RadiusTiles;
            var sets = new List<string>();
            foreach (TileCoord start in map.StartPositions)
            {
                Dictionary<string, int> counts = map.Deposits
                    .Where(d => IsWithin(d, start, radius))
                    .GroupBy(d => d.Type.Id)
                    .ToDictionary(g => g.Key, g => g.Count());

                Assert.Equal(1, counts.GetValueOrDefault("gold_mine_large"));
                Assert.Equal(1, counts.GetValueOrDefault("stone_quarry_large"));
                Assert.Equal(1, counts.GetValueOrDefault("iron_mine_large"));
                Assert.InRange(counts.GetValueOrDefault("dragonglass_crystal"), 4, 6);
                Assert.InRange(counts.GetValueOrDefault("berry_bush"), 4, 6);
                Assert.True(counts.GetValueOrDefault("tree") > 0, "U startu " + start + " chybí les.");

                // Stejná sada u všech startů (počty po typech).
                sets.Add(string.Join(",", counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Key + "=" + c.Value)));
            }

            Assert.Single(sets.Distinct());
        }

        /// <summary>
        /// Generátor: perly leží jen v mělké vodě a žádné ryby nejsou mimo dosah
        /// stavitele – každé má sousední dlaždici, na kterou dojde pozemní jednotka
        /// od startu (souš nebo mělká voda bez jiného ložiska).
        /// </summary>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void GeneratedMaps_WaterDepositsAreReachable(string file)
        {
            Map map = Load(file);
            int ground = TestMaps.Movement("ground");
            var depositTiles = new HashSet<TileCoord>();
            foreach (MapDeposit deposit in map.Deposits)
            {
                for (int dy = 0; dy < deposit.Type.Height; dy++)
                {
                    for (int dx = 0; dx < deposit.Type.Width; dx++)
                    {
                        depositTiles.Add(new TileCoord(deposit.Origin.X + dx, deposit.Origin.Y + dy));
                    }
                }
            }

            List<MapDeposit> water = map.Deposits.Where(d => d.Type.Id == "pearls" || d.Type.Id == "fish").ToList();
            Assert.Contains(water, d => d.Type.Id == "pearls");
            Assert.Contains(water, d => d.Type.Id == "fish");
            foreach (MapDeposit deposit in water)
            {
                if (deposit.Type.Id == "pearls")
                {
                    Assert.Equal("shallow_water", map.GetTerrainType(deposit.Origin.X, deposit.Origin.Y).Id);
                }

                bool reachable = false;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var neighbour = new TileCoord(deposit.Origin.X + dx, deposit.Origin.Y + dy);
                        reachable |= (dx != 0 || dy != 0)
                            && map.IsInside(neighbour)
                            && map.IsPassable(ground, neighbour.X, neighbour.Y)
                            && !depositTiles.Contains(neighbour)
                            && map.Regions.AreConnected(ground, map.StartPositions[0], neighbour);
                    }
                }

                Assert.True(reachable, deposit.Type.Id + " na " + deposit.Origin + " stavitel nedosáhne.");
            }
        }

        /// <summary>
        /// Generátor: krystaly mimo základny leží na klíčových místech stejně
        /// daleko od startů – každý start „vidí“ stejný seznam vzdáleností
        /// ke krystalům mimo základny.
        /// </summary>
        /// <remarks>
        /// Tolerance 1,5 dlaždice: start i krystal leží na celé dlaždici, takže
        /// se oproti přesně souměrné poloze posunou každý nejvýš o ½·√2 ≈ 0,71
        /// dlaždice – dohromady ≈ 1,42.
        /// </remarks>
        [Theory]
        [InlineData(TestMaps.TwoPlayerMapFile)]
        [InlineData(TestMaps.EightPlayerMapFile)]
        public void GeneratedMaps_KeyCrystalsAreEquidistant(string file)
        {
            const double ToleranceTiles = 1.5;
            Map map = Load(file);
            int radius = TestMaps.Data.StartFairness.RadiusTiles;
            List<MapDeposit> keyCrystals = map.Deposits
                .Where(d => d.Type.Id == "dragonglass_crystal" && map.StartPositions.All(s => !IsWithin(d, s, radius)))
                .ToList();
            Assert.NotEmpty(keyCrystals);

            List<double[]> distances = map.StartPositions
                .Select(s => keyCrystals.Select(c => Distance(c, s)).OrderBy(d => d).ToArray())
                .ToList();
            foreach (double[] other in distances)
            {
                for (int i = 0; i < other.Length; i++)
                {
                    Assert.InRange(other[i], distances[0][i] - ToleranceTiles, distances[0][i] + ToleranceTiles);
                }
            }
        }

        /// <summary>Mapa 128 × 128: souš, řádek mělké vody (y 40, 41) a hluboké vody (y 42, 43).</summary>
        private static MapTextBuilder WaterMap()
        {
            return new MapTextBuilder(Small, Small)
            {
                Terrain = (x, y) => y == ShallowRow || y == ShallowRow + 1 ? '~' : (y == DeepRow || y == DeepRow + 1 ? 'W' : '.'),
            };
        }

        /// <summary>
        /// Dva starty souměrně podle středu mapy, u každého keře; zlatý důl u prvního
        /// a podle <paramref name="withSecondGoldMine"/> i u druhého (ve stejné vzdálenosti).
        /// </summary>
        private static MapTextBuilder TwoStartMap(bool withSecondGoldMine)
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Starts.Clear();
            builder.Starts.Add("0 20 20");
            builder.Starts.Add("1 107 107");
            builder.Deposits.Add("gold_mine_large 28 19");
            builder.Deposits.Add("berry_bush 15 15");
            builder.Deposits.Add("berry_bush 112 112");
            if (withSecondGoldMine)
            {
                // Zrcadlo 3×3 s rohem (x, y): (127 − x − 2, 127 − y − 2).
                builder.Deposits.Add("gold_mine_large 97 106");
            }

            return builder;
        }

        /// <summary>Starty jako u <see cref="TwoStartMap"/>; kolem prvního stromy se zásobou <paramref name="first"/> celkem, kolem druhého <paramref name="second"/>.</summary>
        private static MapTextBuilder TreesAtBothStarts(int first, int second)
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Starts.Clear();
            builder.Starts.Add("0 20 20");
            builder.Starts.Add("1 107 107");
            builder.Deposits.Add("tree 25 20 " + first);
            builder.Deposits.Add("tree 102 107 " + second);
            return builder;
        }

        /// <summary>
        /// Chodba široká 5 dlaždic (řádky 61–65) mezi skalními stěnami na řádcích
        /// 60 a 66, od x = 40 do x = 90. Na koncích otevřená souš.
        /// </summary>
        private static MapTextBuilder CorridorMap()
        {
            return new MapTextBuilder(Small, Small)
            {
                Terrain = (x, y) => (y == 60 || y == 66) && x >= 40 && x <= 90 ? '#' : '.',
            };
        }

        /// <summary>Leží STŘED ložiska v okruhu kolem středu startovní dlaždice? (stejně jako kontrola férovosti)</summary>
        private static bool IsWithin(MapDeposit deposit, TileCoord start, int radius)
        {
            TileCoord center = deposit.DoubledCenter;
            long dx = center.X - ((2L * start.X) + 1);
            long dy = center.Y - ((2L * start.Y) + 1);
            return (dx * dx) + (dy * dy) <= 4L * radius * radius;
        }

        /// <summary>Vzdálenost středu ložiska od středu startu v dlaždicích (jen pro test – ne simulace).</summary>
        private static double Distance(MapDeposit deposit, TileCoord start)
        {
            TileCoord center = deposit.DoubledCenter;
            double dx = (center.X - ((2.0 * start.X) + 1)) / 2;
            double dy = (center.Y - ((2.0 * start.Y) + 1)) / 2;
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        private static Map Load(string file) => MapLoader.Load(TestMaps.RepoMapPath(file), TestMaps.Data);
    }
}
