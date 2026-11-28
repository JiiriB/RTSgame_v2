using System;
using System.Globalization;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Pravidla zápisu hodnot v datových souborech: tvar identifikátorů
    /// a zápis desetinných čísel jako zlomků.
    /// </summary>
    public static class DataFormat
    {
        /// <summary>Nejdelší povolené id (ochrana proti nesmyslům v datech).</summary>
        public const int MaxIdLength = 64;

        /// <summary>
        /// Největší povolená absolutní hodnota čísla (i čitatele/jmenovatele zlomku)
        /// v datech. Po vynásobení škálou Fix (1024) je to ~10^12 – hluboko
        /// pod limitem <c>long</c>, takže převod nemůže přetéct.
        /// </summary>
        public const long MaxNumberMagnitude = 1_000_000_000;

        /// <summary>První viditelný znak ASCII („!“, kód 33) – mezera (32) už viditelná není.</summary>
        public const char FirstVisibleAscii = '!';

        /// <summary>Poslední viditelný znak ASCII („~“, kód 126) – 127 je řídicí znak DEL.</summary>
        public const char LastVisibleAscii = '~';

        /// <summary>
        /// True, pokud je text platné id: malá písmena a–z, číslice a podtržítko,
        /// začíná písmenem (snake_case, CLAUDE.md sekce 5), nejvýš <see cref="MaxIdLength"/> znaků.
        /// </summary>
        /// <remarks>
        /// Proč tak přísně: id se objevují v názvech souborů. Windows nerozlišuje
        /// velikost písmen v souborech, Linux ano – „Elves_Archer“ a „elves_archer“
        /// by se na různých systémech chovaly různě. Jen malá písmena ASCII
        /// tento problém úplně vylučují.
        /// </remarks>
        public static bool IsValidId(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxIdLength || !IsLowerAsciiLetter(text[0]))
            {
                return false;
            }

            foreach (char c in text)
            {
                if (!IsLowerAsciiLetter(c) && !(c >= '0' && c <= '9') && c != '_')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// True, pokud je text platný znak dlaždice pro textovou mapu: právě
        /// jeden viditelný znak ASCII (33–126) kromě hranatých závorek.
        /// </summary>
        /// <remarks>
        /// Proč tato omezení: mezera a řídicí znaky jsou v editoru neviditelné
        /// (a mezery na konci řádku editory rády mažou); znaky mimo ASCII mají
        /// v různých kódováních různé bajty; „[“ a „]“ označují v souboru mapy
        /// začátek sekce, takže řádek mřížky začínající „[“ by se spletl s hlavičkou.
        /// </remarks>
        public static bool IsValidMapSymbol(string text)
        {
            if (text == null || text.Length != 1)
            {
                return false;
            }

            char c = text[0];
            return c >= FirstVisibleAscii && c <= LastVisibleAscii && c != '[' && c != ']';
        }

        /// <summary>
        /// Převede zápis „čitatel/jmenovatel“ (např. „3/10“, „-1/2“) nebo celé
        /// číslo v textu („2“) na <see cref="Fix"/>. Výsledek se zaokrouhlí k nule.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: parsuje se jen celočíselně (<c>long.TryParse</c>
        /// s InvariantCulture), žádný <c>double</c> se nepoužije. InvariantCulture je
        /// nutná – v české kultuře by se jinak mohl chovat jinak znak mínus
        /// nebo oddělovače.
        /// </remarks>
        /// <returns>True při úspěchu; false pro neplatný zápis, nulový jmenovatel nebo příliš velká čísla.</returns>
        public static bool TryParseFix(string text, out Fix value)
        {
            value = Fix.Zero;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int slash = text.IndexOf('/');
            string numeratorText = slash < 0 ? text : text.Substring(0, slash);
            string denominatorText = slash < 0 ? "1" : text.Substring(slash + 1);

            if (!long.TryParse(numeratorText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long numerator)
                || !long.TryParse(denominatorText, NumberStyles.None, CultureInfo.InvariantCulture, out long denominator))
            {
                return false;
            }

            if (denominator == 0 || Math.Abs(numerator) > MaxNumberMagnitude || denominator > MaxNumberMagnitude)
            {
                return false;
            }

            value = Fix.FromFraction(numerator, denominator);
            return true;
        }

        private static bool IsLowerAsciiLetter(char c) => c >= 'a' && c <= 'z';
    }
}
