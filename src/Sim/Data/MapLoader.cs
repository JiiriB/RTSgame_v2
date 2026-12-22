using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Načte HERNÍ vrstvu mapy z textového souboru (<c>data/maps/*.map</c>)
    /// a zvaliduje ji. Při chybě vyhodí <see cref="GameDataException"/>
    /// se seznamem chyb (soubor:řádek: popis).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Sekce, které čte: <c>[map]</c> (název, rozměry, počet hráčů),
    /// <c>[starts]</c>, <c>[deposits]</c>, <c>[terrain]</c>.
    /// Každou sekci <c>[visual.*]</c> (grafická vrstva) PŘESKOČÍ bez čtení –
    /// ani nekontroluje, jestli je platná (CLAUDE.md, sekce 4: simulace grafickou
    /// vrstvu nenačítá vůbec). Grafiku načítá prezentace přes <see cref="MapSurfaceLoader"/>.
    /// </para>
    /// <para>
    /// Načítání není součástí simulačního kroku – soubory a výjimky jsou tu v pořádku.
    /// </para>
    /// </remarks>
    public static class MapLoader
    {
        /// <summary>Přípona souborů map.</summary>
        public const string MapExtension = ".map";

        /// <summary>Sekce s hlavičkou mapy.</summary>
        public const string HeaderSection = "map";

        /// <summary>Sekce se startovními pozicemi hráčů.</summary>
        public const string StartsSection = "starts";

        /// <summary>Sekce s ložisky surovin.</summary>
        public const string DepositsSection = "deposits";

        /// <summary>Sekce s mřížkou terénu.</summary>
        public const string TerrainSection = "terrain";

        /// <summary>
        /// Nejvýš tolik chyb se ohlásí z jedné mřížky (rozbitá mapa 1024 × 1024
        /// by jinak vyrobila milion stejných hlášek a skutečná příčina by se ztratila).
        /// </summary>
        public const int MaxReportedGridErrors = MapTextReader.MaxGridErrors;

        /// <summary>
        /// Verze formátu souboru mapy. 1 = bez klíče <c>version</c> (starší mapy, čtou se
        /// beze změny); 2 = nepovinná výšková mřížka <c>[visual.height]</c> (úkol 6.5a).
        /// </summary>
        public const int FormatVersion = 2;

        /// <summary>Nepovinný klíč verze formátu v sekci [map].</summary>
        public const string VersionKey = "version";

        /// <summary>Klíče povolené v sekci [map].</summary>
        private static readonly string[] HeaderKeys = { VersionKey, "name", "width", "height", "players" };

        /// <summary>Sekce, které herní vrstva zná (ostatní mimo <c>visual.*</c> jsou chyba – překlep).</summary>
        private static readonly string[] GameSections = { HeaderSection, StartsSection, DepositsSection, TerrainSection };

        /// <summary>Počet slov na řádku [starts]: hráč x y.</summary>
        private const int StartWords = 3;

        /// <summary>Počet slov na řádku [deposits]: typ x y.</summary>
        private const int DepositWords = 3;

        /// <summary>Počet slov na řádku [deposits] s přepsanou zásobou: typ x y zásoba.</summary>
        private const int DepositWordsWithAmount = 4;

        /// <summary>
        /// Načte mapu ze souboru. V chybových hláškách je jen název souboru.
        /// </summary>
        /// <exception cref="FileNotFoundException">Když soubor neexistuje.</exception>
        /// <exception cref="GameDataException">Když mapa obsahuje chyby.</exception>
        public static Map Load(string path, GameData data)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Soubor mapy neexistuje: " + path, path);
            }

            return Parse(File.ReadAllText(path), Path.GetFileName(path), data);
        }

        /// <summary>
        /// Načte mapu z textu (testy, generátory, editor map).
        /// </summary>
        /// <param name="text">Obsah souboru mapy.</param>
        /// <param name="source">Název pro chybové hlášky.</param>
        /// <param name="data">Herní data (typy terénu, suroviny).</param>
        /// <exception cref="GameDataException">Když mapa obsahuje chyby.</exception>
        public static Map Parse(string text, string source, GameData data)
        {
            var errors = new DataErrorList();

            // Sekce visual.* se zahodí už při dělení – simulace z nich nedrží ani řádek.
            List<MapTextSection> sections = MapTextReader.Split(
                text,
                source,
                errors,
                name => !name.StartsWith(MapTextReader.VisualSectionPrefix, StringComparison.Ordinal));

            foreach (MapTextSection section in sections)
            {
                if (Array.IndexOf(GameSections, section.Name) < 0)
                {
                    errors.Add(MapTextReader.Location(source, section.HeaderLine), "neznámá sekce [" + section.Name + "] (grafické sekce musí začínat \"visual.\").");
                }
            }

            MapTextSection? header = Find(sections, HeaderSection, source, errors);
            MapTextSection? starts = Find(sections, StartsSection, source, errors);
            MapTextSection? deposits = Find(sections, DepositsSection, source, errors);
            MapTextSection? terrain = Find(sections, TerrainSection, source, errors);

            // Bez platné hlavičky (rozměry) nemá smysl číst zbytek – každý řádek
            // terénu by hlásil „špatná šířka“.
            if (header == null || !TryReadHeader(header, source, errors, out string name, out int width, out int height, out int players))
            {
                errors.ThrowIfAny();
                throw new InvalidOperationException("Chybná hlavička bez chyby – chyba v kódu.");
            }

            byte[]? terrainData = terrain == null ? null : ReadTerrain(terrain, width, height, data.Movement, source, errors);
            List<TileCoord> startPositions = starts == null ? new List<TileCoord>() : ReadStarts(starts, width, height, players, source, errors);
            List<MapDeposit> depositList = deposits == null ? new List<MapDeposit>() : ReadDeposits(deposits, width, height, startPositions, terrainData, data, source, errors);

            errors.ThrowIfAny();
            return new Map(name, width, height, terrainData!, startPositions, depositList, data.Movement, data.DepositTypes, data.Buildings, data.Units, data.StartFairness, data.Combat);
        }

        /// <summary>Najde povinnou sekci; když chybí, zapíše chybu.</summary>
        private static MapTextSection? Find(List<MapTextSection> sections, string name, string source, DataErrorList errors)
        {
            foreach (MapTextSection section in sections)
            {
                if (section.Name == name)
                {
                    return section;
                }
            }

            errors.Add(source, "chybí povinná sekce [" + name + "].");
            return null;
        }

        /// <summary>
        /// Přečte [map]: název, rozměry (validace 128 až 1024 na stranu) a počet hráčů.
        /// </summary>
        private static bool TryReadHeader(
            MapTextSection header,
            string source,
            DataErrorList errors,
            out string name,
            out int width,
            out int height,
            out int players)
        {
            int before = errors.Count;
            Dictionary<string, KeyValuePair<int, string>> values = MapTextReader.ReadKeyValues(header, source, errors);

            // Kontrola neznámých klíčů (překlep „widht“) – pořadí hlášek podle řádků v souboru.
            foreach (KeyValuePair<int, string> line in header.Lines)
            {
                int separator = line.Value.IndexOf('=');
                if (separator > 0 && !MapTextReader.IsBlankOrComment(line.Value))
                {
                    string key = line.Value.Substring(0, separator).Trim();
                    if (Array.IndexOf(HeaderKeys, key) < 0)
                    {
                        errors.Add(MapTextReader.Location(source, line.Key), "[map]: neznámý klíč \"" + key + "\" (povoleno: " + string.Join(", ", HeaderKeys) + ").");
                    }
                }
            }

            if (values.TryGetValue(VersionKey, out KeyValuePair<int, string> version)
                && (!MapTextReader.TryParseInt(version.Value, out int formatVersion) || formatVersion < 1 || formatVersion > FormatVersion))
            {
                errors.Add(MapTextReader.Location(source, version.Key), "[map]: nepodporovaná verze formátu \"" + version.Value + "\" (hra umí 1 až " + FormatVersion + ").");
            }

            name = values.TryGetValue("name", out KeyValuePair<int, string> nameEntry) ? nameEntry.Value : string.Empty;
            if (name.Length == 0)
            {
                errors.Add(MapTextReader.Location(source, header.HeaderLine), "[map]: chybí název mapy (name = …).");
            }

            bool hasWidth = MapTextReader.TryReadInt(values, "width", header, source, errors, out width);
            bool hasHeight = MapTextReader.TryReadInt(values, "height", header, source, errors, out height);
            bool hasPlayers = MapTextReader.TryReadInt(values, "players", header, source, errors, out players);

            if (hasWidth && !Map.IsValidSide(width))
            {
                errors.Add(MapTextReader.Location(source, values["width"].Key), SizeError("šířka", width));
            }

            if (hasHeight && !Map.IsValidSide(height))
            {
                errors.Add(MapTextReader.Location(source, values["height"].Key), SizeError("výška", height));
            }

            if (hasPlayers && (players < 1 || players > Map.MaxPlayers))
            {
                errors.Add(MapTextReader.Location(source, values["players"].Key), "počet hráčů " + players + " je mimo rozsah 1 až " + Map.MaxPlayers + ".");
            }

            return errors.Count == before;
        }

        private static string SizeError(string what, int value)
        {
            return what + " mapy " + value + " je mimo povolený rozsah " + Map.MinSideTiles + " až " + Map.MaxSideTiles + " dlaždic.";
        }

        /// <summary>
        /// Přečte mřížku terénu a převede znaky na indexy typů terénu.
        /// </summary>
        /// <remarks>
        /// VÝKON: závisí na velikosti mapy – projde každou dlaždici jednou
        /// (1024 × 1024 ≈ 1 milion znaků). Běží jen při načtení mapy.
        /// </remarks>
        private static byte[]? ReadTerrain(MapTextSection section, int width, int height, MovementRules movement, string source, DataErrorList errors)
        {
            List<KeyValuePair<int, string>>? rows = MapTextReader.ReadGrid(section, width, height, source, errors);
            if (rows == null)
            {
                return null;
            }

            var terrain = new byte[width * height];
            int reported = 0;
            for (int y = 0; y < height; y++)
            {
                string row = rows[y].Value;
                for (int x = 0; x < width; x++)
                {
                    if (movement.TryGetTerrainBySymbol(row[x], out int terrainIndex))
                    {
                        terrain[y * width + x] = (byte)terrainIndex;
                    }
                    else if (reported < MapTextReader.MaxGridErrors)
                    {
                        errors.Add(
                            MapTextReader.Location(source, rows[y].Key),
                            "[terrain]: neznámý znak terénu \"" + row[x] + "\" na dlaždici [" + x + ", " + y + "] (znaky jsou v " + GameDataLoader.MovementFile + ").");
                        reported++;
                    }
                }
            }

            return terrain;
        }

        /// <summary>
        /// Přečte [starts]: řádky „hráč x y“. Každý hráč 0 … players−1 právě jednou.
        /// </summary>
        private static List<TileCoord> ReadStarts(MapTextSection section, int width, int height, int players, string source, DataErrorList errors)
        {
            var byPlayer = new TileCoord?[Math.Max(players, 0)];
            foreach (KeyValuePair<int, string> line in section.Lines)
            {
                string[] words = MapTextReader.SplitWords(line.Value);
                if (words.Length == 0)
                {
                    continue;
                }

                string location = MapTextReader.Location(source, line.Key);
                if (words.Length != StartWords
                    || !MapTextReader.TryParseInt(words[0], out int player)
                    || !MapTextReader.TryParseInt(words[1], out int x)
                    || !MapTextReader.TryParseInt(words[2], out int y))
                {
                    errors.Add(location, "[starts]: očekáváno \"hráč x y\" (tři celá čísla).");
                    continue;
                }

                if (player < 0 || player >= players)
                {
                    errors.Add(location, "[starts]: hráč " + player + " neexistuje (hráči 0 až " + (players - 1) + ").");
                }
                else if (byPlayer[player] != null)
                {
                    errors.Add(location, "[starts]: hráč " + player + " má startovní pozici dvakrát.");
                }
                else if (x < 0 || y < 0 || x >= width || y >= height)
                {
                    errors.Add(location, "[starts]: pozice [" + x + ", " + y + "] je mimo mapu.");
                }
                else
                {
                    byPlayer[player] = new TileCoord(x, y);
                }
            }

            var result = new List<TileCoord>(byPlayer.Length);
            for (int player = 0; player < byPlayer.Length; player++)
            {
                if (byPlayer[player] is TileCoord start)
                {
                    result.Add(start);
                }
                else
                {
                    errors.Add(MapTextReader.Location(source, section.HeaderLine), "[starts]: chybí startovní pozice hráče " + player + ".");
                }
            }

            return result;
        }

        /// <summary>
        /// Přečte [deposits]: řádky „typ x y“ nebo „typ x y zásoba“ (x y = levý
        /// horní roh, zásoba přepíše výchozí zásobu typu). Typ musí existovat
        /// v <c>deposits.json</c>, celé ložisko musí ležet na mapě a na povoleném
        /// terénu (<c>allowed_terrain</c>), ložiska se nesmí překrývat a nesmí
        /// zakrýt startovní dlaždici hráče.
        /// </summary>
        private static List<MapDeposit> ReadDeposits(MapTextSection section, int width, int height, List<TileCoord> starts, byte[]? terrain, GameData data, string source, DataErrorList errors)
        {
            var result = new List<MapDeposit>();

            // HashSet jen pro test „už tu něco je?“ – neiteruje se přes něj.
            var occupied = new HashSet<TileCoord>();
            var startTiles = new HashSet<TileCoord>(starts);
            var typesById = new Dictionary<string, DepositTypeDef>(StringComparer.Ordinal);
            foreach (DepositTypeDef type in data.DepositTypes)
            {
                typesById[type.Id] = type;
            }

            foreach (KeyValuePair<int, string> line in section.Lines)
            {
                string[] words = MapTextReader.SplitWords(line.Value);
                if (words.Length == 0)
                {
                    continue;
                }

                string location = MapTextReader.Location(source, line.Key);
                int amount = 0;
                if ((words.Length != DepositWords && words.Length != DepositWordsWithAmount)
                    || !MapTextReader.TryParseInt(words[1], out int x)
                    || !MapTextReader.TryParseInt(words[2], out int y)
                    || (words.Length == DepositWordsWithAmount && !MapTextReader.TryParseInt(words[3], out amount)))
                {
                    errors.Add(location, "[deposits]: očekáváno \"typ x y\" nebo \"typ x y zásoba\".");
                    continue;
                }

                if (words.Length == DepositWordsWithAmount && (amount < 1 || amount > DataLimits.MaxResourceAmount))
                {
                    errors.Add(location, "[deposits]: zásoba " + amount + " je mimo rozsah 1 až " + DataLimits.MaxResourceAmount + ".");
                    continue;
                }

                var origin = new TileCoord(x, y);
                if (!typesById.TryGetValue(words[0], out DepositTypeDef? type))
                {
                    errors.Add(location, "[deposits]: neznámý typ ložiska \"" + words[0] + "\" (viz " + GameDataLoader.DepositsFile + ").");
                }
                else if (x < 0 || y < 0 || x + type.Width > width || y + type.Height > height)
                {
                    errors.Add(location, "[deposits]: ložisko " + type.Id + " na " + origin + " přesahuje mapu.");
                }
                else if (TryFindConflict(origin, type, occupied, startTiles, out string conflict))
                {
                    errors.Add(location, "[deposits]: ložisko " + type.Id + " na " + origin + " " + conflict + ".");
                }
                else if (terrain != null && TryFindForbiddenTerrain(origin, type, terrain, width, data.Movement, out string terrainProblem))
                {
                    errors.Add(location, "[deposits]: ložisko " + type.Id + " na " + origin + " " + terrainProblem + ".");
                }
                else
                {
                    for (int dy = 0; dy < type.Height; dy++)
                    {
                        for (int dx = 0; dx < type.Width; dx++)
                        {
                            occupied.Add(new TileCoord(x + dx, y + dy));
                        }
                    }

                    result.Add(words.Length == DepositWordsWithAmount ? new MapDeposit(type, origin, amount) : new MapDeposit(type, origin));
                }
            }

            return result;
        }

        /// <summary>
        /// Leží některá dlaždice ložiska na terénu, který typ nepovoluje
        /// (strom ve vodě, perly na souši…)? Ohlásí první takovou dlaždici.
        /// </summary>
        private static bool TryFindForbiddenTerrain(TileCoord origin, DepositTypeDef type, byte[] terrain, int width, MovementRules movement, out string problem)
        {
            for (int dy = 0; dy < type.Height; dy++)
            {
                for (int dx = 0; dx < type.Width; dx++)
                {
                    int x = origin.X + dx;
                    int y = origin.Y + dy;
                    string terrainId = movement.TerrainTypes[terrain[(y * width) + x]].Id;
                    if (!type.AllowsTerrain(terrainId))
                    {
                        problem = "leží na nepovoleném terénu \"" + terrainId + "\" na [" + x + ", " + y + "] (povoleno: "
                            + string.Join(", ", type.AllowedTerrain) + ")";
                        return true;
                    }
                }
            }

            problem = string.Empty;
            return false;
        }

        /// <summary>Zabírá ložisko dlaždici jiného ložiska nebo startovní dlaždici?</summary>
        private static bool TryFindConflict(TileCoord origin, DepositTypeDef type, HashSet<TileCoord> occupied, HashSet<TileCoord> starts, out string conflict)
        {
            for (int dy = 0; dy < type.Height; dy++)
            {
                for (int dx = 0; dx < type.Width; dx++)
                {
                    var tile = new TileCoord(origin.X + dx, origin.Y + dy);
                    if (occupied.Contains(tile))
                    {
                        conflict = "se překrývá s jiným ložiskem na " + tile;
                        return true;
                    }

                    if (starts.Contains(tile))
                    {
                        conflict = "zakrývá startovní dlaždici " + tile;
                        return true;
                    }
                }
            }

            conflict = string.Empty;
            return false;
        }
    }
}
