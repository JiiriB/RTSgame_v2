using System.Collections.Generic;
using System.IO;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Načte nepovinnou sekci <c>[visual.height]</c> souboru mapy (úkol 6.5a) pro prezentaci.
    /// Chybí-li (starší mapy), je terén všude ve výšce 0.
    /// </summary>
    /// <remarks>
    /// Řádek = řada rohů, hodnoty v cm oddělené mezerou. Opakování se zkracuje
    /// zápisem <c>hodnota*počet</c> (RLE, run-length encoding): většina mapy je rovná,
    /// takže řádek „0*257“ nahradí 257 čísel a soubor zůstane malý a čitelný.
    /// </remarks>
    public static class MapHeightLoader
    {
        /// <summary>Sekce s výškovou mřížkou.</summary>
        public const string HeightSection = MapTextReader.VisualSectionPrefix + "height";

        /// <summary>Oddělovač hodnoty a počtu opakování.</summary>
        public const char RepeatChar = '*';

        /// <summary>Největší výška nebo hloubka rohu (cm) – pojistka proti překlepu.</summary>
        public const int MaxCentimetres = 5000;

        /// <summary>Načte výšku ze souboru mapy.</summary>
        /// <exception cref="FileNotFoundException">Když soubor neexistuje.</exception>
        /// <exception cref="GameDataException">Když sekce obsahuje chyby.</exception>
        public static MapHeightLayer Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Soubor mapy neexistuje: " + path, path);
            }

            return Parse(File.ReadAllText(path), Path.GetFileName(path));
        }

        /// <summary>Načte výšku z textu mapy.</summary>
        /// <exception cref="GameDataException">Když sekce obsahuje chyby.</exception>
        /// <remarks>VÝKON: závisí na velikosti mapy – jeden průchod při načtení.</remarks>
        public static MapHeightLayer Parse(string text, string source)
        {
            var errors = new DataErrorList();
            MapTextSection? header = null;
            MapTextSection? section = null;
            foreach (MapTextSection found in MapTextReader.Split(text, source, errors, name => name == MapLoader.HeaderSection || name == HeightSection))
            {
                if (found.Name == HeightSection)
                {
                    section = found;
                }
                else
                {
                    header = found;
                }
            }

            int width = 0;
            int height = 0;
            if (header == null)
            {
                errors.Add(source, "chybí sekce [" + MapLoader.HeaderSection + "].");
            }
            else
            {
                Dictionary<string, KeyValuePair<int, string>> values = MapTextReader.ReadKeyValues(header, source, errors);
                bool valid = MapTextReader.TryReadInt(values, "width", header, source, errors, out width);
                valid &= MapTextReader.TryReadInt(values, "height", header, source, errors, out height);
                if (valid && (!GameWorld.Map.IsValidSide(width) || !GameWorld.Map.IsValidSide(height)))
                {
                    errors.Add(MapTextReader.Location(source, header.HeaderLine), "[map]: neplatné rozměry.");
                }
            }

            errors.ThrowIfAny();
            var corners = new short[(width + 1) * (height + 1)];
            if (section != null)
            {
                ReadRows(section, width + 1, height + 1, corners, source, errors);
                errors.ThrowIfAny();
            }

            return new MapHeightLayer(width, height, corners);
        }

        private static void ReadRows(MapTextSection section, int columns, int rows, short[] corners, string source, DataErrorList errors)
        {
            int row = 0;
            int reported = 0;
            foreach (KeyValuePair<int, string> line in section.Lines)
            {
                string[] words = MapTextReader.SplitWords(line.Value);
                if (words.Length == 0)
                {
                    continue;
                }

                if (row < rows && reported < MapTextReader.MaxGridErrors && !TryReadRow(words, corners, row * columns, columns, out string problem))
                {
                    errors.Add(MapTextReader.Location(source, line.Key), "[" + HeightSection + "]: " + problem);
                    reported++;
                }

                row++;
            }

            if (row != rows)
            {
                errors.Add(MapTextReader.Location(source, section.HeaderLine), "[" + HeightSection + "]: mřížka má " + row + " řádků, očekáváno " + rows + " (výška mapy + 1, hodnoty jsou v rozích).");
            }
        }

        private static bool TryReadRow(string[] words, short[] corners, int offset, int columns, out string problem)
        {
            int column = 0;
            foreach (string word in words)
            {
                int separator = word.IndexOf(RepeatChar);
                int count = 1;
                if (!MapTextReader.TryParseInt(separator < 0 ? word : word.Substring(0, separator), out int value)
                    || (separator >= 0 && !MapTextReader.TryParseInt(word.Substring(separator + 1), out count))
                    || count < 1)
                {
                    problem = "neplatná hodnota \"" + word + "\" (očekáváno celé číslo v cm nebo hodnota*počet).";
                    return false;
                }

                if (value < -MaxCentimetres || value > MaxCentimetres)
                {
                    problem = "výška " + value + " cm je mimo rozsah ±" + MaxCentimetres + ".";
                    return false;
                }

                if (count > columns - column)
                {
                    problem = "řádek má víc hodnot než " + columns + " (šířka mapy + 1).";
                    return false;
                }

                System.Array.Fill(corners, (short)value, offset + column, count);
                column += count;
            }

            problem = "řádek má " + column + " hodnot, očekáváno " + columns + " (šířka mapy + 1).";
            return column == columns;
        }
    }
}
