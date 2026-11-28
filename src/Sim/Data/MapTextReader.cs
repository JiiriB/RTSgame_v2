using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Čtení textového formátu mapy na úrovni SEKCÍ – společné pro herní
    /// vrstvu (<see cref="MapLoader"/>, simulace) i grafickou vrstvu
    /// (<see cref="MapSurfaceLoader"/>, prezentace).
    /// </summary>
    /// <remarks>
    /// <para>Formát (podrobně v <c>data/maps/README.md</c>):</para>
    /// <code>
    /// # komentář
    /// [map]
    /// width = 256
    /// [terrain]
    /// ....##~~WW
    /// </code>
    /// <para>
    /// Sekce typu „klíč = hodnota“ a seznamy smí obsahovat komentáře (#)
    /// a prázdné řádky. Mřížkové sekce (terén, povrch) komentáře mít NESMÍ –
    /// „#“ je tam znak dlaždice (skála); prázdné řádky se ignorují.
    /// </para>
    /// <para>
    /// Čtečka umí sekce rovnou ZAHODIT (parametr <c>keepSection</c>): simulace tak
    /// grafickou vrstvu ani neuloží do paměti, natož aby ji vykládala.
    /// </para>
    /// </remarks>
    internal static class MapTextReader
    {
        /// <summary>
        /// Prefix sekcí grafické vrstvy. Simulace každou takovou sekci přeskočí
        /// bez čtení – nová grafická data (dekorace, výška) tak nikdy nevyžadují
        /// změnu simulace a nemohou způsobit desync.
        /// </summary>
        public const string VisualSectionPrefix = "visual.";

        /// <summary>Znak začínající komentář v sekcích typu klíč = hodnota a seznam.</summary>
        public const char CommentChar = '#';

        /// <summary>
        /// Nejvýš tolik chyb se ohlásí z jedné mřížky. Rozbitá mřížka
        /// 1024 × 1024 by jinak vyrobila milion stejných hlášek.
        /// </summary>
        public const int MaxGridErrors = 20;

        /// <summary>
        /// Rozdělí text na sekce. Sekce, pro které <paramref name="keepSection"/>
        /// vrátí false, se přeskočí (jejich řádky se neuloží).
        /// </summary>
        /// <param name="text">Celý obsah souboru.</param>
        /// <param name="source">Název souboru pro chybové hlášky.</param>
        /// <param name="errors">Sem se zapisují chyby.</param>
        /// <param name="keepSection">Které sekce si ponechat.</param>
        /// <returns>Ponechané sekce v pořadí ze souboru (bez duplicit).</returns>
        public static List<MapTextSection> Split(string text, string source, DataErrorList errors, Func<string, bool> keepSection)
        {
            var sections = new List<MapTextSection>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            MapTextSection? current = null;
            bool skipping = false;

            // Konce řádků: \n i \r\n (soubor uložený na Windows). Samotné \r
            // na konci řádku odstraní TrimEnd v ParseHeader / u obsahu.
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                string line = lines[i].TrimEnd();

                if (TryParseHeader(line, out string name))
                {
                    if (!IsValidSectionName(name))
                    {
                        errors.Add(Location(source, lineNumber), "neplatný název sekce \"[" + name + "]\".");
                    }

                    if (!seen.Add(name))
                    {
                        errors.Add(Location(source, lineNumber), "sekce [" + name + "] je v souboru dvakrát.");
                        current = null;
                        skipping = true;
                        continue;
                    }

                    skipping = !keepSection(name);
                    current = skipping ? null : new MapTextSection(name, lineNumber);
                    if (current != null)
                    {
                        sections.Add(current);
                    }

                    continue;
                }

                if (skipping)
                {
                    continue;
                }

                if (current == null)
                {
                    // Před první sekcí smí být jen komentáře a prázdné řádky.
                    if (!IsBlankOrComment(line))
                    {
                        errors.Add(Location(source, lineNumber), "text mimo sekci – soubor musí začínat hlavičkou, např. [map].");
                    }

                    continue;
                }

                current.Lines.Add(new KeyValuePair<int, string>(lineNumber, line));
            }

            return sections;
        }

        /// <summary>
        /// Přečte sekci „klíč = hodnota“. Duplicitní klíč a řádek bez „=“ jsou chyby.
        /// </summary>
        /// <returns>
        /// Slovník klíč → (číslo řádku, hodnota). Slovník slouží jen k vyhledání,
        /// nikdy se přes něj neiteruje.
        /// </returns>
        public static Dictionary<string, KeyValuePair<int, string>> ReadKeyValues(MapTextSection section, string source, DataErrorList errors)
        {
            var values = new Dictionary<string, KeyValuePair<int, string>>(StringComparer.Ordinal);
            foreach (KeyValuePair<int, string> line in section.Lines)
            {
                if (IsBlankOrComment(line.Value))
                {
                    continue;
                }

                int separator = line.Value.IndexOf('=');
                if (separator < 0)
                {
                    errors.Add(Location(source, line.Key), "očekáván zápis \"klíč = hodnota\".");
                    continue;
                }

                string key = line.Value.Substring(0, separator).Trim();
                string value = line.Value.Substring(separator + 1).Trim();
                if (values.ContainsKey(key))
                {
                    errors.Add(Location(source, line.Key), "klíč \"" + key + "\" je uveden dvakrát.");
                    continue;
                }

                values.Add(key, new KeyValuePair<int, string>(line.Key, value));
            }

            return values;
        }

        /// <summary>
        /// Přečte povinné celé číslo z klíčů sekce (viz <see cref="ReadKeyValues"/>).
        /// Rozsah se nekontroluje – to dělá volající s vlastní hláškou.
        /// </summary>
        /// <returns>True a číslo, pokud klíč existuje a je to celé číslo.</returns>
        public static bool TryReadInt(
            Dictionary<string, KeyValuePair<int, string>> values,
            string key,
            MapTextSection section,
            string source,
            DataErrorList errors,
            out int number)
        {
            number = 0;
            if (!values.TryGetValue(key, out KeyValuePair<int, string> entry))
            {
                errors.Add(Location(source, section.HeaderLine), "[" + section.Name + "]: chybí povinný klíč \"" + key + "\".");
                return false;
            }

            if (!TryParseInt(entry.Value, out number))
            {
                errors.Add(Location(source, entry.Key), "\"" + key + "\" musí být celé číslo, nalezeno \"" + entry.Value + "\".");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Přečte mřížku: přesně <paramref name="height"/> neprázdných řádků
        /// po <paramref name="width"/> znacích. Prázdné řádky se přeskočí.
        /// </summary>
        /// <returns>Řádky mřížky (s čísly řádků), nebo null, když nesedí rozměry.</returns>
        public static List<KeyValuePair<int, string>>? ReadGrid(MapTextSection section, int width, int height, string source, DataErrorList errors)
        {
            var rows = new List<KeyValuePair<int, string>>(height);
            int reported = 0;
            foreach (KeyValuePair<int, string> line in section.Lines)
            {
                if (line.Value.Length == 0)
                {
                    continue;
                }

                if (line.Value.Length != width && reported < MaxGridErrors)
                {
                    errors.Add(Location(source, line.Key), "[" + section.Name + "]: řádek má " + line.Value.Length + " znaků, očekáváno " + width + " (šířka mapy).");
                    reported++;
                }

                rows.Add(line);
            }

            if (rows.Count != height)
            {
                errors.Add(Location(source, section.HeaderLine), "[" + section.Name + "]: mřížka má " + rows.Count + " řádků, očekáváno " + height + " (výška mapy).");
                return null;
            }

            return reported == 0 ? rows : null;
        }

        /// <summary>
        /// Rozdělí řádek seznamu na slova (oddělená mezerami / tabulátory).
        /// Pro komentář nebo prázdný řádek vrátí prázdné pole.
        /// </summary>
        public static string[] SplitWords(string line)
        {
            if (IsBlankOrComment(line))
            {
                return Array.Empty<string>();
            }

            return line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// Převede text na celé číslo – jen číslice a případné mínus.
        /// DETERMINISMUS / kultura: InvariantCulture, aby nezáleželo na jazyce systému.
        /// </summary>
        public static bool TryParseInt(string text, out int number)
        {
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
        }

        /// <summary>Umístění pro chybovou hlášku: „soubor:řádek“.</summary>
        public static string Location(string source, int line) => source + ":" + line;

        /// <summary>True pro prázdný řádek nebo komentář.</summary>
        public static bool IsBlankOrComment(string line)
        {
            string trimmed = line.TrimStart();
            return trimmed.Length == 0 || trimmed[0] == CommentChar;
        }

        /// <summary>Hlavička sekce = celý řádek ve tvaru „[název]“.</summary>
        private static bool TryParseHeader(string line, out string name)
        {
            if (line.Length >= 2 && line[0] == '[' && line[line.Length - 1] == ']')
            {
                name = line.Substring(1, line.Length - 2).Trim();
                return true;
            }

            name = string.Empty;
            return false;
        }

        /// <summary>Název sekce: id (snake_case), případně s prefixem „visual.“.</summary>
        private static bool IsValidSectionName(string name)
        {
            string id = name.StartsWith(VisualSectionPrefix, StringComparison.Ordinal)
                ? name.Substring(VisualSectionPrefix.Length)
                : name;
            return DataFormat.IsValidId(id);
        }
    }
}
