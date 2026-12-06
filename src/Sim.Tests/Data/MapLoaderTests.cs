using System;
using System.IO;
using System.Linq;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy načítání herní vrstvy mapy z textu (<see cref="MapLoader"/>):
    /// formát, validace velikosti (128–1024) a srozumitelné chyby.
    /// </summary>
    /// <remarks>
    /// Mapy budou psát lidé i generátory. Chyba, která projde načítáním,
    /// se projeví až ve hře (jednotka v kameni, ložisko mimo mapu) – proto
    /// každá chyba musí skončit hláškou „soubor:řádek: co je špatně“.
    /// </remarks>
    public class MapLoaderTests
    {
        /// <summary>Nejmenší povolená strana – výchozí rozměr testovacích map.</summary>
        private const int Small = Map.MinSideTiles;

        /// <summary>
        /// Platná nečtvercová mapa se načte se vším: název, rozměry, starty,
        /// ložiska a terén na správných souřadnicích (první řádek mřížky = Y 0).
        /// </summary>
        [Fact]
        public void ValidMap_IsLoadedCompletely()
        {
            var builder = new MapTextBuilder(Small, 200)
            {
                Name = "Zkušební údolí",
                Terrain = (x, y) => x == 5 && y == 7 ? '#' : (y == 199 ? 'W' : '.'),
            };
            builder.Starts.Add("1 120 190");
            builder.Deposits.Add("tree 10 20");
            builder.Deposits.Add("gold_mine_large 125 0");

            Map map = TestMaps.Parse(builder.Build());

            Assert.Equal("Zkušební údolí", map.Name);
            Assert.Equal(Small, map.Width);
            Assert.Equal(200, map.Height);
            Assert.Equal(2, map.PlayerCount);
            Assert.Equal(new TileCoord(1, 1), map.StartPositions[0]);
            Assert.Equal(new TileCoord(120, 190), map.StartPositions[1]);
            Assert.Equal(2, map.Deposits.Count);
            Assert.Equal("wood", map.Deposits[0].ResourceId);
            Assert.Equal(new TileCoord(10, 20), map.Deposits[0].Origin);
            Assert.Equal(TestMaps.Data.GetDepositType("tree").Amount, map.Deposits[0].Amount);
            Assert.Equal(3, map.Deposits[1].Type.Width);
            Assert.Equal(new TileCoord(125, 0), map.Deposits[1].Origin);
            Assert.Equal("blocked", map.GetTerrainType(5, 7).Id);
            Assert.Equal("land", map.GetTerrainType(7, 5).Id);   // prohozené souřadnice = jiná dlaždice
            Assert.Equal("deep_water", map.GetTerrainType(0, 199).Id);
        }

        /// <summary>
        /// Hranice povolené velikosti (CLAUDE.md, sekce 4): 128 a 1024 projdou,
        /// 127 a 1025 ne – a to pro šířku i výšku zvlášť (mapa nemusí být čtvercová).
        /// </summary>
        [Theory]
        [InlineData(128, 128)]
        [InlineData(1024, 128)]
        [InlineData(128, 1024)]
        [InlineData(1024, 1024)]
        public void SizeWithinRange_IsAccepted(int width, int height)
        {
            Map map = TestMaps.Parse(new MapTextBuilder(width, height) { Surface = null }.Build());
            Assert.Equal(width, map.Width);
            Assert.Equal(height, map.Height);
        }

        /// <summary>Velikost mimo rozsah se odmítne se jménem rozměru a povoleným rozsahem.</summary>
        [Theory]
        [InlineData(127, 128, "šířka mapy 127")]
        [InlineData(1025, 128, "šířka mapy 1025")]
        [InlineData(128, 127, "výška mapy 127")]
        [InlineData(128, 1025, "výška mapy 1025")]
        [InlineData(0, 128, "šířka mapy 0")]
        public void SizeOutOfRange_IsRejected(int width, int height, string expected)
        {
            // Mřížka má jen 1 řádek – na velikosti mřížky nezáleží, hlavička
            // se validuje dřív a zbytek se pak už nečte (žádná lavina chyb).
            string text = "[map]\nname = X\nwidth = " + width + "\nheight = " + height + "\nplayers = 1\n"
                + "[starts]\n0 1 1\n[deposits]\n[terrain]\n.\n";
            GameDataException error = AssertMapError(text, expected, "128 až 1024");
            Assert.Single(error.Errors);
        }

        /// <summary>Řádek mřížky se špatnou délkou se ohlásí i s číslem řádku v souboru.</summary>
        [Fact]
        public void WrongRowLength_IsReportedWithLineNumber()
        {
            const int badRow = 10;
            var builder = new MapTextBuilder(Small, Small);
            string text = builder.Build();
            string[] lines = text.Split('\n');
            int terrainHeader = Array.IndexOf(lines, "[terrain]");
            lines[terrainHeader + 1 + badRow] += ".";

            AssertMapError(string.Join("\n", lines), "test.map:" + (terrainHeader + 2 + badRow) + ":", "129 znaků", "očekáváno 128");
        }

        /// <summary>Chybějící řádek mřížky = špatná výška.</summary>
        [Fact]
        public void WrongRowCount_IsRejected()
        {
            string text = new MapTextBuilder(Small, Small) { Surface = null }.Build();
            text = text.Substring(0, text.LastIndexOf('\n', text.Length - 2) + 1);   // smaž poslední řádek
            AssertMapError(text, "[terrain]", "127 řádků", "očekáváno 128");
        }

        /// <summary>Neznámý znak terénu se ohlásí se souřadnicemi dlaždice.</summary>
        [Fact]
        public void UnknownTerrainSymbol_IsReportedWithTile()
        {
            var builder = new MapTextBuilder(Small, Small) { Terrain = (x, y) => x == 3 && y == 4 ? '?' : '.' };
            AssertMapError(builder.Build(), "neznámý znak terénu \"?\"", "[3, 4]");
        }

        /// <summary>
        /// Celá mapa z neznámých znaků nevyrobí 16 384 hlášek, ale nejvýš
        /// <see cref="MapLoader.MaxReportedGridErrors"/> – skutečná příčina se neztratí.
        /// </summary>
        [Fact]
        public void ManyGridErrors_AreCapped()
        {
            var builder = new MapTextBuilder(Small, Small) { Terrain = (x, y) => '?' };
            GameDataException error = Assert.Throws<GameDataException>(() => TestMaps.Parse(builder.Build()));
            Assert.Equal(MapLoader.MaxReportedGridErrors, error.Errors.Count);
        }

        /// <summary>Chybějící povinná sekce se ohlásí jménem.</summary>
        [Fact]
        public void MissingSection_IsRejected()
        {
            string text = new MapTextBuilder(Small, Small).Build().Replace("[deposits]\n", string.Empty, StringComparison.Ordinal);
            AssertMapError(text, "chybí povinná sekce [deposits]");
        }

        /// <summary>
        /// Překlep v názvu sekce ([terain]) je chyba – jinak by se tiše ignorovala
        /// a hláška by mluvila jen o „chybějícím terénu“.
        /// </summary>
        [Fact]
        public void UnknownSection_IsRejected()
        {
            string text = new MapTextBuilder(Small, Small).Build() + "\n[terain]\n";
            AssertMapError(text, "neznámá sekce [terain]", "visual.");
        }

        /// <summary>Sekce uvedená dvakrát je chyba (která by „vyhrála“?).</summary>
        [Fact]
        public void DuplicateSection_IsRejected()
        {
            string text = new MapTextBuilder(Small, Small).Build() + "\n[deposits]\nwood 1 1 10\n";
            AssertMapError(text, "sekce [deposits] je v souboru dvakrát");
        }

        /// <summary>Neznámý klíč v hlavičce (překlep) a nečíselná hodnota se ohlásí.</summary>
        [Fact]
        public void HeaderTypos_AreRejected()
        {
            string text = new MapTextBuilder(Small, Small).Build();
            AssertMapError(text.Replace("players = 1", "playres = 1", StringComparison.Ordinal), "neznámý klíč \"playres\"");
            AssertMapError(text.Replace("width = 128", "width = sto", StringComparison.Ordinal), "\"width\" musí být celé číslo");
            AssertMapError(text.Replace("players = 1", "players = 9", StringComparison.Ordinal), "počet hráčů 9");
        }

        /// <summary>
        /// Startovní pozice: každý hráč právě jednou, uvnitř mapy, jen existující hráči.
        /// </summary>
        [Fact]
        public void InvalidStarts_AreRejected()
        {
            var missing = new MapTextBuilder(Small, Small);
            missing.Starts.Add("2 5 5");      // players = 2, ale chybí hráč 1 a hráč 2 neexistuje
            AssertMapError(missing.Build(), "hráč 2 neexistuje");
            AssertMapError(missing.Build(), "chybí startovní pozice hráče 1");

            var duplicate = new MapTextBuilder(Small, Small);
            duplicate.Starts.Add("0 5 5");
            AssertMapError(duplicate.Build(), "hráč 0 má startovní pozici dvakrát");

            var outside = new MapTextBuilder(Small, Small);
            outside.Starts[0] = "0 128 5";
            AssertMapError(outside.Build(), "[starts]: pozice [128, 5] je mimo mapu");
        }

        /// <summary>
        /// Ložiska: známý typ z <c>deposits.json</c>, celé uvnitř mapy (i vícedlaždicové),
        /// řádek „typ x y“ nebo „typ x y zásoba“ (zásoba kladná, celé číslo).
        /// </summary>
        [Theory]
        [InlineData("gold 5 5", "neznámý typ ložiska \"gold\"")]
        [InlineData("wood 5 5", "neznámý typ ložiska \"wood\"")]
        [InlineData("tree -1 5", "přesahuje mapu")]
        [InlineData("tree 5 128", "přesahuje mapu")]
        [InlineData("gold_mine_large 126 5", "přesahuje mapu")]
        [InlineData("tree 5", "očekáváno \"typ x y\"")]
        [InlineData("tree 5 5 100 7", "očekáváno \"typ x y\"")]
        [InlineData("tree 5 5 lots", "očekáváno \"typ x y\"")]
        [InlineData("tree 5 5 0", "zásoba 0 je mimo rozsah")]
        [InlineData("tree 5 1.5", "očekáváno \"typ x y\"")]
        public void InvalidDeposit_IsRejected(string line, string expected)
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Deposits.Add(line);
            AssertMapError(builder.Build(), "[deposits]", expected);
        }

        /// <summary>
        /// Překrývající se ložiska jsou chyba – i když se jen dotknou jednou
        /// dlaždicí (lom 3 × 3 na [5, 5] zabírá i [7, 7]).
        /// </summary>
        [Fact]
        public void OverlappingDeposits_AreRejected()
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Deposits.Add("stone_quarry_large 5 5");
            builder.Deposits.Add("tree 7 7");
            AssertMapError(builder.Build(), "se překrývá s jiným ložiskem na [7, 7]");
        }

        /// <summary>
        /// Ložisko nesmí zakrýt startovní dlaždici hráče – blokuje pohyb,
        /// hráč by začínal „ve skále“.
        /// </summary>
        [Fact]
        public void DepositOnStart_IsRejected()
        {
            var builder = new MapTextBuilder(Small, Small);
            builder.Deposits.Add("gold_mine_large 0 0");
            AssertMapError(builder.Build(), "zakrývá startovní dlaždici [1, 1]");
        }

        /// <summary>Před první sekcí smí být jen komentáře a prázdné řádky.</summary>
        [Fact]
        public void TextOutsideSection_IsRejected()
        {
            AssertMapError("width = 128\n" + new MapTextBuilder(Small, Small).Build(), "test.map:1:", "text mimo sekci");
        }

        /// <summary>
        /// Soubor uložený na Windows (konce řádků CRLF) dá přesně stejnou mapu
        /// jako s LF – git na Windows při checkoutu konce řádků převádí.
        /// </summary>
        [Fact]
        public void WindowsLineEndings_GiveSameMap()
        {
            var builder = new MapTextBuilder(Small, Small) { Terrain = (x, y) => (x + y) % 7 == 0 ? '~' : '.' };
            builder.Deposits.Add("berry_bush 9 9");
            string unix = builder.Build();
            string windows = unix.Replace("\n", "\r\n", StringComparison.Ordinal);

            Assert.Equal(TestMaps.Parse(unix).Fingerprint, TestMaps.Parse(windows).Fingerprint);
        }

        /// <summary>
        /// Simulace sekce <c>[visual.*]</c> vůbec nečte: ani nesmysl v nich,
        /// ani úplně nová grafická sekce načtení nerozbije.
        /// Důležité: grafiku mohou upravovat grafici bez rizika, že rozbijí hru.
        /// </summary>
        [Fact]
        public void VisualSections_AreIgnoredBySimulation()
        {
            var builder = new MapTextBuilder(Small, Small) { Surface = (x, y) => '?' };   // neznámý povrch
            string text = builder.Build() + "\n[visual.decorations]\nstrom 10 10 cokoli\n[visual.height]\nkrátký řádek\n";

            Map map = TestMaps.Parse(text);
            Assert.Equal(Small, map.Width);
        }

        /// <summary>
        /// Hranice mapy je polootevřená: 0 ≤ X &lt; šířka. Bod X = šířka by ležel
        /// na neexistující dlaždici – proto už k mapě nepatří.
        /// </summary>
        [Fact]
        public void IsInside_IsHalfOpen()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Small, 150).Build());
            Fix almostEdge = Fix.FromInt(Small) - Fix.Epsilon;

            Assert.True(map.IsInside(FixVec2.Zero));
            Assert.True(map.IsInside(new FixVec2(almostEdge, Fix.FromInt(149))));
            Assert.False(map.IsInside(new FixVec2(Fix.FromInt(Small), Fix.Zero)));
            Assert.False(map.IsInside(new FixVec2(Fix.Zero, Fix.FromInt(150))));
            Assert.False(map.IsInside(new FixVec2(-Fix.Epsilon, Fix.Zero)));
            Assert.True(map.IsInside(127, 149));
            Assert.False(map.IsInside(-1, 0));
            Assert.Equal(new TileCoord(-1, 0), TileCoord.FromPosition(new FixVec2(-Fix.Epsilon, Fix.Zero)));
        }

        /// <summary>Neexistující soubor mapy je jasná chyba.</summary>
        [Fact]
        public void MissingFile_Throws()
        {
            Assert.Throws<FileNotFoundException>(() => MapLoader.Load(Path.Combine(Path.GetTempPath(), "neexistuje-rts.map"), TestMaps.Data));
        }

        /// <summary>
        /// Očekává chybu načtení a ověří, že aspoň jedna hláška obsahuje
        /// VŠECHNY zadané úryvky.
        /// </summary>
        private static GameDataException AssertMapError(string text, params string[] fragments)
        {
            GameDataException error = Assert.Throws<GameDataException>(() => TestMaps.Parse(text));
            bool found = error.Errors.Any(e => fragments.All(f => e.Contains(f, StringComparison.Ordinal)));
            Assert.True(found, "Očekávaná chyba [" + string.Join(" + ", fragments) + "] nenalezena v:\n" + error.Message);
            return error;
        }
    }
}
