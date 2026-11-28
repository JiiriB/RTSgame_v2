using System;
using System.IO;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Sdílená herní data a mapy pro testy. Data i mapa se načtou jednou
    /// (<see cref="Lazy{T}"/>) – jsou neměnné, takže je mohou bezpečně
    /// sdílet všechny testy, i ty běžící paralelně.
    /// </summary>
    public static class TestMaps
    {
        /// <summary>Strana mapy „otevřená souš“ – výchozí mapa prototypu 256 × 256.</summary>
        public const int OpenLandSize = 256;

        /// <summary>Testovací mapa pro 2 hráče (vygenerovaná nástrojem tools/MapGenerator).</summary>
        public const string TwoPlayerMapFile = "test_2p_256.map";

        /// <summary>Testovací mapa pro 8 hráčů (vygenerovaná nástrojem tools/MapGenerator).</summary>
        public const string EightPlayerMapFile = "test_8p_512.map";

        private static readonly Lazy<GameData> LazyData = new Lazy<GameData>(() => GameDataLoader.Load(RepoPaths.DataDirectory));

        private static readonly Lazy<Map> LazyOpenLand = new Lazy<Map>(
            () => Parse(new MapTextBuilder(OpenLandSize, OpenLandSize).Build()));

        /// <summary>Skutečná herní data z <c>data/</c>.</summary>
        public static GameData Data => LazyData.Value;

        /// <summary>
        /// Mapa 256 × 256 celá ze souše, bez ložisek, jeden start. Pro testy,
        /// které mapu potřebují jen jako „hřiště“ (pohyb, hash, snapshot).
        /// Bez ložisek dostanou jednotky ID od 1, jako před zavedením mapy.
        /// </summary>
        public static Map OpenLand => LazyOpenLand.Value;

        /// <summary>Načte mapu z textu skutečným loaderem.</summary>
        public static Map Parse(string text) => MapLoader.Parse(text, "test.map", Data);

        /// <summary>Plná cesta k mapě v <c>data/maps/</c>.</summary>
        public static string RepoMapPath(string fileName) => Path.Combine(RepoPaths.DataDirectory, "maps", fileName);

        /// <summary>Index způsobu pohybu podle id (selže, když neexistuje).</summary>
        public static int Movement(string id)
        {
            int index = Data.Movement.IndexOfMovement(id);
            return index >= 0 ? index : throw new ArgumentException("Neznámý způsob pohybu " + id + ".", nameof(id));
        }
    }
}
