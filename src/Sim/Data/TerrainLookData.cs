using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Výškové hodnoty vzhledu terénu z <c>data/terrain_looks.json</c> (úkol 6.5a) –
    /// data JEN pro prezentaci, v metrech (1 dlaždice = 1 m).
    /// </summary>
    /// <remarks>
    /// Stejně jako <see cref="SurfaceCatalog"/> záměrně NENÍ součástí <see cref="GameData"/>:
    /// simulace výšku nezná, takže rozdílný soubor u dvou hráčů nemůže způsobit desync.
    /// </remarks>
    public sealed class TerrainLookData
    {
        /// <summary>Soubor (relativně ke složce <c>data/</c>).</summary>
        public const string TerrainLooksFile = "terrain_looks.json";

        /// <summary>Největší povolená výška nebo hloubka v datech (m).</summary>
        private static readonly Fix MaxMetres = Fix.FromInt(20);

        /// <summary>Nejdelší svah skály – kolem každého bodu skály se prohledává okolí této velikosti.</summary>
        private static readonly Fix MaxRockSlope = Fix.FromInt(8);

        /// <summary>Největší povolený limit svahu (%).</summary>
        private const int MaxSlopeLimit = 1000;

        private TerrainLookData()
        {
        }

        /// <summary>Výška hladiny (záporná = pod úrovní souše).</summary>
        public Fix WaterLevel { get; private init; }

        /// <summary>Hloubka dna mělké vody pod souší (kladná).</summary>
        public Fix ShallowDepth { get; private init; }

        /// <summary>Hloubka dna hluboké vody pod souší (kladná).</summary>
        public Fix DeepDepth { get; private init; }

        /// <summary>O kolik se zvedne neprůchozí terén (skály).</summary>
        public Fix RockHeight { get; private init; }

        /// <summary>Nepravidelnost skal: náhodný přídavek výšky 0 až tolik.</summary>
        public Fix RockNoise { get; private init; }

        /// <summary>Na kolika dlaždicích od kraje skála vystoupá do plné výšky (větší = pozvolnější svah).</summary>
        public Fix RockSlopeTiles { get; private init; }

        /// <summary>Výška letu letců nad terénem (dostřel se dál měří ve 2D).</summary>
        public Fix FlyHeight { get; private init; }

        /// <summary>Nejstrmější svah průchozí dlaždice bez varování (%, 100 = 45°).</summary>
        public int MaxSlopePercent { get; private init; }

        /// <summary>Načte a zvaliduje soubor ze složky dat.</summary>
        /// <exception cref="DirectoryNotFoundException">Když složka neexistuje.</exception>
        /// <exception cref="GameDataException">Když soubor chybí nebo obsahuje chyby.</exception>
        public static TerrainLookData Load(string dataDirectory)
        {
            if (!Directory.Exists(dataDirectory))
            {
                throw new DirectoryNotFoundException("Složka s daty neexistuje: " + dataDirectory);
            }

            var errors = new DataErrorList();
            TerrainLookData? data = GameDataLoader.ReadFile(dataDirectory, TerrainLooksFile, errors, Parse);
            errors.ThrowIfAny();
            return data!;
        }

        private static TerrainLookData Parse(JsonObjectReader reader)
        {
            var data = new TerrainLookData
            {
                WaterLevel = reader.ReadFix("water_level", -MaxMetres, Fix.Zero),
                ShallowDepth = reader.ReadFix("shallow_depth", Fix.Zero, MaxMetres),
                DeepDepth = reader.ReadFix("deep_depth", Fix.Zero, MaxMetres),
                RockHeight = reader.ReadFix("rock_height", Fix.Zero, MaxMetres),
                RockNoise = reader.ReadFix("rock_noise", Fix.Zero, MaxMetres),
                RockSlopeTiles = reader.ReadFix("rock_slope_tiles", Fix.Half, MaxRockSlope),
                FlyHeight = reader.ReadFix("fly_height", Fix.Zero, MaxMetres),
                MaxSlopePercent = reader.ReadInt("max_slope_percent", 1, MaxSlopeLimit),
            };

            // Dno mělčiny nad hladinou = brod by vypadal jako souš a hráč by nevěděl, proč je pomalý.
            if (reader.Has("shallow_depth") && -data.ShallowDepth >= data.WaterLevel)
            {
                reader.AddError("shallow_depth", "dno mělké vody musí ležet pod hladinou (water_level).");
            }

            if (reader.Has("deep_depth") && data.DeepDepth < data.ShallowDepth)
            {
                reader.AddError("deep_depth", "hluboká voda nesmí být mělčí než mělká (shallow_depth).");
            }

            reader.EnsureNoUnknownKeys();
            return data;
        }
    }
}
